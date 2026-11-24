using System.Collections.Generic;
using System.Linq;
using MapTool.Core;
using MapTool.Editor;
using UnityEditor;
using UnityEngine;
using static Demo.Editor.VillageDemoConfig;
using Object = UnityEngine.Object;

namespace Demo.Editor
{
    /// <summary>
    /// 1단계: 원본 프리팹을 감싼 래퍼 프리팹(피벗 = 점유 영역 바닥 중심)과 맵툴 정의 에셋을 만든다.
    /// 원본 패키지 임포트 보정(팔레트 텍스처 연결)도 여기서 한다.
    /// </summary>
    internal static class VillageDefinitionBuilder
    {
        private const string IdPrefix = "village.";

        private const string Building = "건물";
        private const string Tree = "나무";
        private const string Terrain = "지형";
        private const string Path = "길";
        private const string Flower = "꽃";
        private const string Prop = "소품";

        private enum Footprint
        {
            /// <summary>렌더러 경계 전체. 가운데를 피벗으로 옮긴다.</summary>
            Bounds,
            /// <summary>나무: 줄기 자리만 차지한다. 캔버스(잎)는 서로 겹쳐도 된다.</summary>
            Trunk,
        }

        private sealed class Kind
        {
            public string Prefix;
            public string Category;
            public Footprint Footprint;
        }

        // 위에서부터 먼저 맞는 것을 쓴다. "Pine Tree_"가 "Tree_"보다 앞이어야 한다(둘 다 나무라 결과는 같지만 의도를 드러낸다).
        private static readonly Kind[] Kinds =
        {
            new() { Prefix = "House_", Category = Building, Footprint = Footprint.Bounds },
            new() { Prefix = "Pine Tree_", Category = Tree, Footprint = Footprint.Trunk },
            new() { Prefix = "Tree_", Category = Tree, Footprint = Footprint.Trunk },
            new() { Prefix = "Cliff_", Category = Terrain, Footprint = Footprint.Bounds },
            new() { Prefix = "Rock_", Category = Terrain, Footprint = Footprint.Bounds },
            new() { Prefix = "Path", Category = Path, Footprint = Footprint.Bounds },
            new() { Prefix = "Flower", Category = Flower, Footprint = Footprint.Bounds },
            new() { Prefix = "", Category = Prop, Footprint = Footprint.Bounds },
        };

        /// <summary>장면 통째 프리팹과 배경 전용(그리드보다 큼)은 정의로 만들지 않는다.</summary>
        private static readonly string[] Excluded = { "Showcase", "Village", "Mountain_" };

        private const int TrunkCells = 2;

        internal static string IdOf(string prefabName) => IdPrefix + prefabName.ToLowerInvariant().Replace(' ', '_');

        /// <summary>
        /// 패키지의 Color.mat 은 URP 변환 과정에서 팔레트 텍스처 연결이 빠진 채 들어온다(전부 흰색으로 보임).
        /// 비어 있을 때만 Gradient.png 를 꽂는다 — 이미 연결돼 있으면 아무것도 하지 않는다.
        /// </summary>
        internal static void FixPaletteMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SourceRoot + "/Materials/Color.mat");
            var gradient = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceRoot + "/Textures/Gradient.png");
            if (material == null || gradient == null || !material.HasProperty("_BaseMap")) return;
            if (material.GetTexture("_BaseMap") != null) return;

            material.SetTexture("_BaseMap", gradient);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", gradient);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            Debug.Log("[VillageDemo] Color.mat 에 팔레트 텍스처(Gradient.png)를 연결했습니다.");
        }

        private sealed class Pending
        {
            public string Name;
            public Kind Kind;
            public Vector3Int Size;
            public string WrapperPath;
            public string DefinitionPath;
        }

        /// <summary>
        /// 정의 에셋이 없는 원본 프리팹마다 정의를 만든다. 새로 만든 정의 개수를 돌려준다.
        /// 래퍼 프리팹은 없을 때만 만든다. 이미 있으면(손으로 고쳤을 수 있다) 덮어쓰지 않고 그대로 정의에 연결한다.
        /// 래퍼를 다시 만들려면 래퍼와 정의를 둘 다 지우고 실행한다.
        /// </summary>
        internal static int GenerateDefinitions()
        {
            EnsureFolder(Root + "/Prefabs");
            EnsureFolder(Root + "/Definitions");

            var pending = new List<Pending>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { SourceRoot + "/Prefabs" }))
            {
                string sourcePath = AssetDatabase.GUIDToAssetPath(guid);
                string name = System.IO.Path.GetFileNameWithoutExtension(sourcePath);
                if (Excluded.Any(name.StartsWith)) continue;

                string definitionPath = $"{Root}/Definitions/{name}.asset";
                if (AssetDatabase.LoadAssetAtPath<MapObjectDefinition>(definitionPath) != null) continue;

                pending.Add(new Pending
                {
                    Name = name,
                    Kind = Kinds.First(k => name.StartsWith(k.Prefix)),
                    WrapperPath = $"{Root}/Prefabs/{name}.prefab",
                    DefinitionPath = definitionPath,
                });
            }
            if (pending.Count == 0) return 0;

            // 1) 래퍼 저장. 임포트를 묶어 한 번에 처리한다(프리팹마다 임포트가 돌지 않게).
            //    묶는 동안 저장한 프리팹은 아직 불러올 수 없으므로 정의 연결은 끝난 뒤에 한다.
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var p in pending)
                {
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceRoot}/Prefabs/{p.Name}.prefab");
                    bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(p.WrapperPath) != null;
                    p.Size = BuildWrapper(source, p.Name, p.Kind.Footprint, exists ? null : p.WrapperPath);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            // 2) 정의 생성. 임포트가 끝난 래퍼를 경로로 다시 잡아 연결한다.
            int created = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var p in pending)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p.WrapperPath);
                    if (prefab == null)
                    {
                        Debug.LogError($"[VillageDemo] 래퍼 프리팹을 불러오지 못해 정의를 건너뜁니다: {p.WrapperPath}");
                        continue;
                    }
                    var definition = ScriptableObject.CreateInstance<MapObjectDefinition>();
                    definition.Configure(IdOf(p.Name), p.Size, prefab, p.Kind.Category);
                    AssetDatabase.CreateAsset(definition, p.DefinitionPath);
                    created++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.SaveAssets();
            return created;
        }

        private static bool IsPath(string prefabName) => prefabName.StartsWith("Path");

        /// <summary>
        /// 원본을 자식(중첩 프리팹)으로 두고 점유 영역 바닥 중심이 원점에 오게 옮긴 래퍼를 만들어 점유 크기를 잰다.
        /// <paramref name="savePath"/>가 null 이면 크기만 재고 저장하지 않는다(이미 있는 래퍼를 지키기 위해).
        /// 원본 높이(y)는 그대로 둔다. 바위·절벽처럼 땅에 묻힌 부분은 원본 의도대로 묻힌다.
        /// 길은 <see cref="VillageDemoConfig.PathLift"/>만큼 띄운다(새로 만들 때만 적용된다).
        /// </summary>
        private static Vector3Int BuildWrapper(GameObject source, string name, Footprint footprint, string savePath)
        {
            var wrapper = new GameObject(name);
            try
            {
                var inner = (GameObject)PrefabUtility.InstantiatePrefab(source, wrapper.transform);
                var bounds = MeasureBounds(inner);

                Vector3Int size;
                int height = Mathf.Clamp(Mathf.CeilToInt(bounds.max.y - 0.05f), 1, MapSize.y);
                if (footprint == Footprint.Trunk)
                {
                    // 줄기가 원본 피벗에 있다. 2x2 셀의 가운데(셀 모서리)가 원점이므로 그대로 둔다.
                    size = new Vector3Int(TrunkCells, height, TrunkCells);
                }
                else
                {
                    // 반올림: 셀보다 살짝 큰 소품(울타리 3.2m 등)이 한 칸 더 먹지 않게 한다.
                    size = new Vector3Int(
                        Mathf.Max(1, Mathf.RoundToInt(bounds.size.x)),
                        height,
                        Mathf.Max(1, Mathf.RoundToInt(bounds.size.z)));
                    inner.transform.localPosition = new Vector3(-bounds.center.x, IsPath(name) ? PathLift : 0f, -bounds.center.z);
                }

                if (savePath != null) PrefabUtility.SaveAsPrefabAsset(wrapper, savePath);
                return size;
            }
            finally
            {
                Object.DestroyImmediate(wrapper);
            }
        }

        private static Bounds MeasureBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            return bounds;
        }
    }
}
