using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Audio;
using Audio.Wwise.Editor;
using MapTool.Core;
using MapTool.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace Demo.Editor
{
    /// <summary>
    /// Low Poly Fantasy Village 에셋으로 통합 데모용 마을 맵을 만든다.
    /// 1) 원본 프리팹을 감싼 래퍼 프리팹(피벗 = 점유 영역 바닥 중심)과 맵툴 정의 에셋
    /// 2) 존 오디오 프로필(마을 / 숲 / 절벽 메아리)
    /// 3) 맵 에셋(배치 + 존) — 맵툴 커맨드로만 채운다
    /// 4) 데모 씬(바닥, 배경 산, 맵 루트)
    /// 이미 있는 에셋은 건너뛴다. 아티스트가 고친 맵·씬을 덮어쓰지 않으며, 다시 만들려면 해당 에셋을 지우고 실행한다.
    /// 라이선스 에셋이라 결과물은 LocalContent(깃 제외)에 둔다.
    /// </summary>
    internal static class VillageDemoGenerator
    {
        public const string SourceRoot = "Assets/OccaSoftware/Low Poly Fantasy Village";
        public const string Root = "Assets/LocalContent/Village";
        public const string MapName = "VillageMap";
        public const string ScenePath = Root + "/Demo/VillageDemo.unity";

        private const string IdPrefix = "village.";
        private static readonly Vector3Int MapSize = new(64, 16, 64);

        /// <summary>패키지 바닥(ground) 메시가 쓰는 팔레트 칸. 같은 머티리얼로 같은 풀색을 낸다.</summary>
        private static readonly Vector2 GrassUv = new(0.92f, 0.84f);
        /// <summary>흙길 색(팔레트 #C6A484). 회색 길 돌이 그 위에서 포장석으로 읽힌다.</summary>
        private static readonly Vector2 DirtUv = new(0.69f, 0.56f);

        /// <summary>길(셀 단위). 남북 길 x 29~34, 동서 길 z 25~30. 맵 배치와 흙길 바닥이 같은 값을 쓴다.</summary>
        private static readonly RectInt RoadNorthSouth = new(29, 0, 5, 50);
        private static readonly RectInt RoadEastWest = new(4, 25, 55, 5);

        /// <summary>
        /// 길 돌 윗면이 원본에서 정확히 y=0이라 바닥과 같은 높이로 깜빡이고, 흙길 바닥을 깔면 묻힌다.
        /// 래퍼 안에서 이만큼 띄워 흙길(y=<see cref="RoadBedHeight"/>) 위로 올라오게 한다.
        /// </summary>
        private const float PathLift = 0.04f;
        private const float RoadBedHeight = 0.015f;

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

        [MenuItem("Tools/Demo/마을 데모 맵 생성", priority = 10)]
        private static void GenerateMenu()
        {
            if (!AssetDatabase.IsValidFolder(SourceRoot))
            {
                EditorUtility.DisplayDialog("마을 데모 맵 생성",
                    $"원본 에셋이 없습니다.\n{SourceRoot}\n\nLow Poly Fantasy Village 패키지를 먼저 임포트하세요.", "확인");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            try
            {
                FixPaletteMaterial();

                EditorUtility.DisplayProgressBar("마을 데모 맵 생성", "오브젝트 정의", 0.1f);
                int definitions = GenerateDefinitions();

                EditorUtility.DisplayProgressBar("마을 데모 맵 생성", "오디오 프로필", 0.4f);
                var profiles = GenerateProfiles();

                EditorUtility.DisplayProgressBar("마을 데모 맵 생성", "맵 배치", 0.6f);
                var map = GenerateMap(profiles, out string mapReport);

                EditorUtility.DisplayProgressBar("마을 데모 맵 생성", "데모 씬", 0.85f);
                string mapPath = AssetDatabase.GetAssetPath(map);
                string scenePath = GenerateScene(mapPath, out bool sceneCreated);

                EditorSceneManager.OpenScene(scenePath);
                // 씬 전환이 미사용 에셋을 내리므로 경로로 다시 잡는다.
                map = AssetDatabase.LoadAssetAtPath<MapAsset>(mapPath);
                MapToolWindow.Open(map);
                Selection.activeObject = map;

                Debug.Log($"[VillageDemo] 완료 — 새 정의 {definitions}개, {mapReport}, 씬 {(sceneCreated ? "새로 만듦" : "기존 유지")}: {scenePath}");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ───────────── 0. 임포트 보정 ─────────────

        /// <summary>
        /// 패키지의 Color.mat 은 URP 변환 과정에서 팔레트 텍스처 연결이 빠진 채 들어온다(전부 흰색으로 보임).
        /// 비어 있을 때만 Gradient.png 를 꽂는다 — 이미 연결돼 있으면 아무것도 하지 않는다.
        /// </summary>
        private static void FixPaletteMaterial()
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

        // ───────────── 1. 래퍼 프리팹 + 정의 ─────────────

        internal static string IdOf(string prefabName) => IdPrefix + prefabName.ToLowerInvariant().Replace(' ', '_');

        private static int GenerateDefinitions()
        {
            EnsureFolder(Root + "/Prefabs");
            EnsureFolder(Root + "/Definitions");

            int created = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { SourceRoot + "/Prefabs" }))
            {
                string sourcePath = AssetDatabase.GUIDToAssetPath(guid);
                string name = System.IO.Path.GetFileNameWithoutExtension(sourcePath);
                if (Excluded.Any(name.StartsWith)) continue;

                string definitionPath = $"{Root}/Definitions/{name}.asset";
                if (AssetDatabase.LoadAssetAtPath<MapObjectDefinition>(definitionPath) != null) continue;

                var kind = Kinds.First(k => name.StartsWith(k.Prefix));
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
                var prefab = BuildWrapper(source, name, kind.Footprint, out var size);

                var definition = ScriptableObject.CreateInstance<MapObjectDefinition>();
                definition.Configure(IdOf(name), size, prefab, kind.Category);
                AssetDatabase.CreateAsset(definition, definitionPath);
                created++;
            }
            AssetDatabase.SaveAssets();
            EnsurePathLift();
            return created;
        }

        private static bool IsPath(string prefabName) => prefabName.StartsWith("Path");

        /// <summary>이미 만든 길 래퍼도 <see cref="PathLift"/>만큼 띄운다. 맞춰져 있으면 건드리지 않는다.</summary>
        private static int EnsurePathLift()
        {
            int changed = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Root + "/Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsPath(System.IO.Path.GetFileNameWithoutExtension(path))) continue;

                var contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (contents.transform.childCount == 0) continue;
                    var inner = contents.transform.GetChild(0);
                    if (Mathf.Approximately(inner.localPosition.y, PathLift)) continue;
                    var p = inner.localPosition;
                    inner.localPosition = new Vector3(p.x, PathLift, p.z);
                    PrefabUtility.SaveAsPrefabAsset(contents, path);
                    changed++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }
            return changed;
        }

        /// <summary>
        /// 원본을 자식(중첩 프리팹)으로 두고 점유 영역 바닥 중심이 원점에 오게 옮긴 래퍼를 만든다.
        /// 원본 높이(y)는 그대로 둔다. 바위·절벽처럼 땅에 묻힌 부분은 원본 의도대로 묻힌다.
        /// </summary>
        private static GameObject BuildWrapper(GameObject source, string name, Footprint footprint, out Vector3Int size)
        {
            var wrapper = new GameObject(name);
            try
            {
                var inner = (GameObject)PrefabUtility.InstantiatePrefab(source, wrapper.transform);
                var bounds = MeasureBounds(inner);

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

                return PrefabUtility.SaveAsPrefabAsset(wrapper, $"{Root}/Prefabs/{name}.prefab");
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

        // ───────────── 2. 오디오 프로필 ─────────────

        private sealed class Profiles
        {
            public string Village;
            public string Forest;
            public string CliffEcho;
        }

        /// <summary>이름은 Wwise 프로젝트 이름 자리표시. Wwise 통합 시 실제 이벤트·버스·뱅크로 바꾼다.</summary>
        private static Profiles GenerateProfiles()
        {
            EnsureFolder(Root + "/Audio");
            return new Profiles
            {
                Village = EnsureProfile("AZP_Village", "Play_Amb_Village", "", 0f, "Amb_Village"),
                Forest = EnsureProfile("AZP_Forest", "Play_Amb_Forest", "Reverb_Forest", 0.6f, "Amb_Forest"),
                // 리버브만: 숲 앰비언스는 이어지고 메아리만 더해진다(설계 문서의 '숲 + 동굴 입구' 예).
                CliffEcho = EnsureProfile("AZP_CliffEcho", "", "Reverb_Cliff", 1f),
            };
        }

        private static string EnsureProfile(string name, string ambience, string reverb, float send, params string[] banks)
        {
            string path = $"{Root}/Audio/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<AudioZoneProfile>(path) == null)
            {
                var profile = ScriptableObject.CreateInstance<AudioZoneProfile>();
                var so = new SerializedObject(profile);
                so.FindProperty("ambienceEvent").stringValue = ambience;
                so.FindProperty("reverbAuxBus").stringValue = reverb;
                so.FindProperty("reverbSendLevel").floatValue = send;
                var bankList = so.FindProperty("banks");
                bankList.arraySize = banks.Length;
                for (int i = 0; i < banks.Length; i++) bankList.GetArrayElementAtIndex(i).stringValue = banks[i];
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(profile, path);
            }
            return AssetDatabase.AssetPathToGUID(path);
        }

        // ───────────── 3. 맵 ─────────────

        private static MapAsset GenerateMap(Profiles profiles, out string report)
        {
            string path = $"{Root}/{MapName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<MapAsset>(path);
            if (existing != null)
            {
                report = "맵은 기존 유지";
                int added = EnsureDemoSpawns(existing);
                if (added > 0) report += $"(스폰 {added}개 추가)";
                return existing;
            }

            var map = ScriptableObject.CreateInstance<MapAsset>();
            map.Initialize(MapSize, GridSpace.Unit);
            var catalog = EditorObjectCatalog.LoadAll();
            var service = new PlacementService(map.Data, catalog, PlacementService.CreateDefaultRules());
            var layout = new VillageLayout(service, catalog, new Random(20261117));
            layout.Build(profiles.Village, profiles.Forest, profiles.CliffEcho);

            AssetDatabase.CreateAsset(map, path);
            AssetDatabase.SaveAssets();
            report = $"맵 새로 만듦(오브젝트 {map.Data.Count}개, 존 {map.Data.Zones.Count}개, 스폰 {map.Data.Spawns.Count}개" +
                     (layout.Failures.Count > 0 ? $", 실패 {layout.Failures.Count}건" : "") + ")";
            foreach (string failure in layout.Failures) Debug.LogWarning($"[VillageDemo] 배치 실패: {failure}");
            return map;
        }

        /// <summary>
        /// 스폰이 없는 예전 데모 맵에 데모 스폰을 넣는다(스폰 기능 전에 만든 맵 이전용). 이미 있으면 건드리지 않는다.
        /// 맵툴 커맨드로 넣으므로 아티스트가 나중에 맵툴에서 그대로 고칠 수 있다. 추가한 개수를 돌려준다.
        /// </summary>
        private static int EnsureDemoSpawns(MapAsset map)
        {
            if (map == null || map.Data.Spawns.Count > 0) return 0;

            var catalog = EditorObjectCatalog.LoadAll();
            var service = new PlacementService(map.Data, catalog, PlacementService.CreateDefaultRules());
            var failures = new List<string>();
            AddDemoSpawns(service, catalog, failures);
            foreach (string failure in failures) Debug.LogWarning($"[VillageDemo] 스폰 추가 실패: {failure}");

            EditorUtility.SetDirty(map);
            AssetDatabase.SaveAssetIfDirty(map);
            return map.Data.Spawns.Count;
        }

        /// <summary>
        /// 데모 스폰 두 곳. 첫째가 기본 스폰이다.
        ///  - 마을 입구: 남북 길(x 29~33) 남쪽, 집 두 채 사이. 북쪽을 바라봄.
        ///    기본 줌에서 화면 아래 끝이 z≈6 이라 카메라 뒤쪽까지 마을이 찬다(남쪽 끝에 두면 화면 아래가 빈 풀밭).
        ///  - 광장: 십자 교차로 북쪽, 벤치 사이. 남쪽(카메라 쪽)을 바라봄.
        /// 길은 바닥 오브젝트라 그 위에 바로 둔다. 원하는 칸이 막는 오브젝트에 걸리면 가까운 다른 칸을 찾는다(검사의 '끼임' 경고와 같은 기준).
        /// </summary>
        private static void AddDemoSpawns(PlacementService service, IObjectCatalog catalog, List<string> failures)
        {
            AddDemoSpawn(service, catalog, failures, "마을 입구", new Vector3Int(31, 0, 14), GridRotation.R0);
            AddDemoSpawn(service, catalog, failures, "광장", new Vector3Int(30, 0, 31), GridRotation.R180);
        }

        private static void AddDemoSpawn(PlacementService service, IObjectCatalog catalog, List<string> failures,
            string name, Vector3Int preferred, GridRotation rotation)
        {
            if (!TryFindFreeCell(service.Map, catalog, preferred, 6, out var cell))
            {
                failures.Add($"스폰 {name}: {preferred} 근처에 빈 칸이 없습니다.");
                return;
            }
            var result = service.Execute(new AddSpawnCommand(new PlacedSpawn(0, name, cell, rotation)));
            if (!result.IsValid) failures.Add($"스폰 {name}: {result}");
        }

        /// <summary>preferred 에서 가까운 순으로(같은 높이) 스폰을 막는 오브젝트가 없는 칸을 찾는다.</summary>
        private static bool TryFindFreeCell(MapData map, IObjectCatalog catalog, Vector3Int preferred, int radius, out Vector3Int cell)
        {
            for (int r = 0; r <= radius; r++)
            {
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue; // 이번 고리만
                    var candidate = preferred + new Vector3Int(dx, 0, dz);
                    if (!map.Bounds.Contains(candidate)) continue;
                    if (MapValidator.TryFindSpawnBlocker(map, catalog, candidate, out _)) continue;
                    cell = candidate;
                    return true;
                }
            }
            cell = preferred;
            return false;
        }

        /// <summary>
        /// 64x64 셀(1m) 마을. 남쪽이 카메라 쪽.
        /// 가운데 십자 길을 따라 집 3채, 북동쪽 숲, 북서쪽 절벽.
        /// 고정 배치는 실패하면 경고로 남기고, 흩뿌리기는 자리가 나는 만큼만 놓는다.
        /// </summary>
        private sealed class VillageLayout
        {
            private readonly PlacementService service;
            private readonly IObjectCatalog catalog;
            private readonly Random rng;
            private readonly List<Vector2> trunks = new();

            public VillageLayout(PlacementService service, IObjectCatalog catalog, Random rng)
            {
                this.service = service;
                this.catalog = catalog;
                this.rng = rng;
            }

            public List<string> Failures { get; } = new();

            public void Build(string villageProfile, string forestProfile, string cliffProfile)
            {
                Roads();
                Houses();
                Props();
                Nature();
                Zones(villageProfile, forestProfile, cliffProfile);
                AddDemoSpawns(service, catalog, Failures); // 배치가 끝난 뒤라야 빈 칸을 고를 수 있다
            }

            private void Roads()
            {
                string[] tiles = { IdOf("Path_1"), IdOf("Path_2") };
                // 길 조각은 5x5. 교차점은 남북 길이 차지한다.
                var ns = RoadNorthSouth;
                var ew = RoadEastWest;
                for (int z = ns.yMin; z < ns.yMax; z += 5) Place(tiles[(z / 5) % 2], ns.xMin, z, RandomRotation());
                for (int x = ew.xMin; x < ew.xMax; x += 5)
                {
                    if (x == ns.xMin) continue;
                    Place(tiles[(x / 5) % 2], x, ew.yMin, RandomRotation());
                }
            }

            private void Houses()
            {
                Place(IdOf("House_1"), 14, 6);
                Place(IdOf("House_2"), 38, 8);
                Place(IdOf("House_3"), 13, 34);
            }

            private void Props()
            {
                string lantern = IdOf("Lantern");
                foreach (int z in new[] { 2, 12, 20, 34, 44 })
                {
                    Place(lantern, 27, z);
                    Place(lantern, 36, z, GridRotation.R180);
                }

                string fence = IdOf("Fence");
                for (int x = 12; x <= 24; x += 3) Place(fence, x, 3);

                Place(IdOf("Bench"), 36, 31);
                Place(IdOf("Bench"), 24, 31);
                foreach (var (x, z) in new[] { (51, 9), (52, 9), (51, 10), (52, 11) }) Place(IdOf("Crate"), x, z);
                foreach (var (x, z) in new[] { (27, 7), (37, 22), (27, 36) }) Place(IdOf("Flower Pot"), x, z);
            }

            private void Nature()
            {
                string[] broadleaf = Enumerable.Range(1, 8).Select(i => IdOf($"Tree_{i}")).ToArray();
                string[] pines = Enumerable.Range(1, 5).Select(i => IdOf($"Pine Tree_{i}")).ToArray();
                string[] forest = broadleaf.Concat(pines).ToArray();
                string[] cliffs = Enumerable.Range(1, 8).Select(i => IdOf($"Cliff_{i}")).ToArray();
                string[] rocks = Enumerable.Range(1, 4).Select(i => IdOf($"Rock_{i}")).ToArray();
                string[] flowers = Enumerable.Range(1, 5).Select(i => IdOf($"Flower_{i}")).ToArray();

                // 절벽을 먼저: 크기가 커서 나중이면 자리가 없다.
                Scatter(cliffs, new RectInt(0, 50, 30, 14), 3, spacing: 0f);
                Scatter(forest, new RectInt(38, 33, 26, 31), 14, spacing: 6f);
                Scatter(pines, new RectInt(0, 48, 38, 16), 5, spacing: 6f);
                Scatter(broadleaf, new RectInt(0, 0, 12, 24), 3, spacing: 6f);
                Scatter(broadleaf, new RectInt(52, 0, 12, 24), 3, spacing: 6f);
                Scatter(rocks, new RectInt(0, 0, 64, 64), 10, spacing: 0f);
                Scatter(flowers, new RectInt(8, 0, 48, 50), 18, spacing: 0f);
            }

            private void Zones(string villageProfile, string forestProfile, string cliffProfile)
            {
                int h = MapSize.y;
                AddZone("마을", villageProfile, 0,
                    new ZoneBox(new Vector3Int(0, 0, 0), new Vector3Int(64, h, 32)),
                    new ZoneBox(new Vector3Int(0, 0, 32), new Vector3Int(38, h, 18)));
                AddZone("숲", forestProfile, 0,
                    new ZoneBox(new Vector3Int(38, 0, 32), new Vector3Int(26, h, 32)),
                    new ZoneBox(new Vector3Int(0, 0, 50), new Vector3Int(38, h, 14)));
                // 숲 안의 작은 존. 우선순위가 높아 리버브만 바뀐다.
                AddZone("절벽 메아리", cliffProfile, 10,
                    new ZoneBox(new Vector3Int(0, 0, 50), new Vector3Int(30, h, 14)));
            }

            private GridRotation RandomRotation() => (GridRotation)rng.Next(4);

            private void Place(string id, int x, int z, GridRotation rotation = GridRotation.R0)
            {
                var result = service.Execute(new PlaceCommand(id, new Vector3Int(x, 0, z), rotation));
                if (!result.IsValid) Failures.Add($"{id} ({x},{z}) {rotation}: {result}");
            }

            /// <summary>영역 안에 겹치지 않게 count개까지 흩뿌린다. spacing>0이면 나무 줄기끼리 그만큼 띄운다.</summary>
            private void Scatter(string[] ids, RectInt area, int count, float spacing)
            {
                int placed = 0;
                for (int attempt = 0; attempt < count * 60 && placed < count; attempt++)
                {
                    string id = ids[rng.Next(ids.Length)];
                    if (!catalog.TryGet(id, out var definition)) continue;

                    var rotation = RandomRotation();
                    var size = rotation.RotateSize(definition.Size);
                    if (size.x > area.width || size.z > area.height) continue;

                    int x = rng.Next(area.xMin, area.xMax - size.x + 1);
                    int z = rng.Next(area.yMin, area.yMax - size.z + 1);
                    var center = new Vector2(x + size.x * 0.5f, z + size.z * 0.5f);
                    if (spacing > 0f && trunks.Any(t => (t - center).sqrMagnitude < spacing * spacing)) continue;

                    if (!service.Execute(new PlaceCommand(id, new Vector3Int(x, 0, z), rotation)).IsValid) continue;
                    if (spacing > 0f) trunks.Add(center);
                    placed++;
                }
            }

            private void AddZone(string name, string profileId, int priority, params ZoneBox[] boxes)
            {
                var result = service.Execute(new AddZoneCommand(new PlacedZone(0, name, profileId, priority, boxes)));
                if (!result.IsValid) Failures.Add($"존 {name}: {result}");
            }
        }

        // ───────────── 4. 씬 ─────────────

        private static string GenerateScene(string mapPath, out bool created)
        {
            EnsureFolder(Root + "/Demo");
            string path = ScenePath;
            created = !File.Exists(path);
            if (!created) return path;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var center = new Vector3(MapSize.x * 0.5f, 0f, MapSize.z * 0.5f);

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent<Camera>(out var camera))
                {
                    // 플레이어가 없을 때의 전경 구도. PlacePlayer 가 추적 카메라로 바꾼다.
                    camera.transform.position = center + new Vector3(0f, 38f, -46f);
                    camera.transform.LookAt(center + new Vector3(0f, 0f, 2f));
                    camera.farClipPlane = 600f;
                }
                else if (root.TryGetComponent<Light>(out var light))
                {
                    light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                    light.shadows = LightShadows.Soft;
                }
            }

            CreateGround(center);
            RebuildDecor(scene);

            var map = AssetDatabase.LoadAssetAtPath<MapAsset>(mapPath);
            var mapRoot = MapSceneView.CreateRoot(scene, map.name);
            var service = new PlacementService(map.Data, EditorObjectCatalog.LoadAll());
            using (var view = new MapSceneView(service, EditorObjectCatalog.LoadAll(), mapRoot)) view.Sync();
            using (var zones = ZoneBridge.Current?.CreateSceneSync(service, mapRoot)) zones?.Sync();
            using (var spawns = new SpawnSceneSync(service, mapRoot)) spawns.Sync();

            PlacePlayer(scene);
            SetupAudio(scene);
            EditorSceneManager.SaveScene(scene, path);
            return path;
        }

        // ───────────── 5. 플레이어와 카메라 ─────────────

        private const string PlayerName = "Player";
        private const string AvatarPrefabPath = "Assets/LocalContent/Chibi/Avatar/PFB_Avatar_Chibi.prefab";
        private const string DressSettingsPath = "Assets/LocalContent/Chibi/Demo/DressDemoSettings_Chibi.asset";

        /// <summary>씬에 스폰 지점도, 기존 플레이어도 없을 때 둘 자리(마을 입구 근처).</summary>
        private static readonly Vector3 FallbackPlayerPosition = new(31.5f, 0.2f, 14f);

        /// <summary>
        /// 이미 만든 데모 씬에 플레이어와 추적 카메라를 넣거나 새로 고친다.
        /// 맵의 스폰 지점을 씬에 맞춘 뒤(없으면 데모 스폰 추가) 플레이어를 기본 스폰에 세운다.
        /// 스폰이 없으면 기존 플레이어 자리를 그대로 쓴다.
        /// </summary>
        [MenuItem("Tools/Demo/마을 데모 플레이어 배치", priority = 11)]
        private static void PlacePlayerMenu()
        {
            const string title = "마을 데모 플레이어 배치";
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog(title, $"데모 씬이 없습니다.\n{ScenePath}\n\n'마을 데모 맵 생성'을 먼저 실행하세요.", "확인");
                return;
            }

            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath);
            }

            SyncSpawns(scene);
            var player = PlacePlayer(scene);
            SetupAudio(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = player;
            Debug.Log($"[VillageDemo] 플레이어 배치 완료 — {(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath) != null ? "Chibi 아바타" : "캡슐(아바타 없음)")}, 위치 {player.transform.position}");
        }

        /// <summary>데모 맵의 스폰 지점을 씬의 맵 루트 아래에 맞춘다. 맵에 스폰이 없으면 데모 스폰을 먼저 넣는다.</summary>
        private static void SyncSpawns(Scene scene)
        {
            var map = AssetDatabase.LoadAssetAtPath<MapAsset>($"{Root}/{MapName}.asset");
            if (map == null) return;
            var mapRoot = MapSceneView.FindRoot(scene, map.name);
            if (mapRoot == null) return;

            int added = EnsureDemoSpawns(map);
            if (added > 0) Debug.Log($"[VillageDemo] 스폰이 없던 맵에 데모 스폰 {added}개를 추가했습니다.");
            var service = new PlacementService(map.Data, EditorObjectCatalog.LoadAll());
            using var spawns = new SpawnSceneSync(service, mapRoot);
            spawns.Sync();
        }

        private static GameObject PlacePlayer(Scene scene)
        {
            Vector3 position = FallbackPlayerPosition;
            Quaternion rotation = Quaternion.identity;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name != PlayerName || root.GetComponent<PlayerMover>() == null) continue;
                position = root.transform.position;
                rotation = root.transform.rotation;
                Object.DestroyImmediate(root);
            }

            // 편집 중에도 플레이 시작 자리와 같아 보이도록 기본 스폰에 세운다(플레이 시엔 PlayerSpawner 가 다시 옮긴다).
            var spawn = MapTool.SpawnPoint.PickDefault(scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<MapTool.SpawnPoint>()));
            if (spawn != null)
            {
                position = spawn.transform.position;
                rotation = spawn.transform.rotation;
            }

            var player = new GameObject(PlayerName);
            SceneManager.MoveGameObjectToScene(player, scene);
            player.transform.SetPositionAndRotation(position, rotation);
            player.AddComponent<MapTool.PlayerSpawner>();

            var visual = CreateVisual(player.transform);
            float height = MeasureHeight(visual, 1.2f);
            var controller = player.AddComponent<CharacterController>();
            controller.height = height;
            controller.radius = Mathf.Clamp(height * 0.25f, 0.2f, 0.5f);
            controller.center = new Vector3(0f, height * 0.5f + controller.skinWidth, 0f);
            controller.stepOffset = Mathf.Min(0.35f, height * 0.3f);

            var mover = player.AddComponent<PlayerMover>();
            var moverSo = new SerializedObject(mover);
            moverSo.FindProperty("visual").objectReferenceValue = visual;
            moverSo.ApplyModifiedPropertiesWithoutUndo();

            // 기본 옷. 아바타일 때만 (캡슐은 입힐 데가 없다). 옷은 플레이할 때 Addressables 로 입는다.
            var dress = visual.GetComponentInChildren<AvatarDress.DressController>();
            if (dress != null)
            {
                var outfit = player.AddComponent<PlayerOutfit>();
                var outfitSo = new SerializedObject(outfit);
                outfitSo.FindProperty("settings").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<ScriptableObject>(DressSettingsPath);
                outfitSo.FindProperty("avatar").objectReferenceValue = dress;
                // 옷 갈아입기 화면(오른쪽 아래 버튼 + C 키). 씬에 이미 있으면 그걸 쓴다.
                outfitSo.FindProperty("customizeScreen").objectReferenceValue =
                    global::AvatarDress.Editor.Chibi.ChibiContentGenerator.AddCustomizeScreen(scene);
                outfitSo.ApplyModifiedPropertiesWithoutUndo();
                if (outfitSo.FindProperty("settings").objectReferenceValue == null)
                    Debug.LogWarning($"[VillageDemo] 옷 설정이 없어 맨몸으로 시작합니다: {DressSettingsPath}\n메뉴 Tools/AvatarDress/Chibi 콘텐츠 생성 을 먼저 실행하세요.");
            }

            // 걷기 애니메이션. 사람형 아바타이고 Starter Assets 클립이 있을 때만. 없으면 PlayerMover 의 흔들기 연출이 대신한다.
            var animator = visual.GetComponentInChildren<Animator>();
            if (animator != null && animator.avatar != null && animator.avatar.isHuman)
            {
                var locomotion = EnsureLocomotionController();
                if (locomotion != null)
                {
                    animator.runtimeAnimatorController = locomotion;
                    animator.applyRootMotion = false; // 이동은 CharacterController 가 한다
                    if (!animator.TryGetComponent<FootstepEvents>(out _)) animator.gameObject.AddComponent<FootstepEvents>();
                }
            }

            var camera = scene.GetRootGameObjects()
                .Select(r => r.GetComponent<Camera>())
                .FirstOrDefault(c => c != null && c.CompareTag("MainCamera"));
            if (camera == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                SceneManager.MoveGameObjectToScene(go, scene);
                camera = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
                camera.farClipPlane = 600f;
            }
            if (!camera.TryGetComponent<QuarterViewCamera>(out var follow))
                follow = camera.gameObject.AddComponent<QuarterViewCamera>();
            var followSo = new SerializedObject(follow);
            followSo.FindProperty("target").objectReferenceValue = player.transform;
            followSo.ApplyModifiedPropertiesWithoutUndo();
            follow.Snap();

            return player;
        }

        private const string LocomotionControllerPath = Root + "/Demo/PlayerLocomotion.controller";
        private const string IdleClipFile = "Stand--Idle";
        private const string WalkClipFile = "Locomotion--Walk_N";
        private const string RunClipFile = "Locomotion--Run_N";

        /// <summary>
        /// 대기 → 걷기 → 달리기 1D 블렌드 컨트롤러. 파라미터 Speed 는 PlayerMover 가 넘기는 0~1(최고 속도 대비).
        /// 걷기 문턱 0.44 는 Starter Assets 기준 걷기 2 m/s ÷ 데모 최고 속도 4.5 m/s.
        /// 이미 있으면 그대로 쓴다(아티스트가 문턱·클립을 바꿨을 수 있다). 다시 만들려면 지우고 메뉴를 실행한다.
        /// 클립이 없으면(Starter Assets 미설치) null.
        /// </summary>
        private static RuntimeAnimatorController EnsureLocomotionController()
        {
            var existing = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(LocomotionControllerPath);
            if (existing != null) return existing;

            var idle = FindClip(IdleClipFile);
            var walk = FindClip(WalkClipFile);
            var run = FindClip(RunClipFile);
            if (idle == null || walk == null || run == null)
            {
                Debug.Log("[VillageDemo] Starter Assets 걷기 클립이 없어 흔들기 연출로 대신합니다. Starter Assets - Third Person 을 임포트하면 애니메이션이 붙습니다.");
                return null;
            }

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LocomotionControllerPath));
            var controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(LocomotionControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var state = controller.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = UnityEditor.Animations.BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 0.44f);
            tree.AddChild(run, 1f);
            controller.layers[0].stateMachine.defaultState = state;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        /// <summary>파일 이름으로 FBX 를 찾아 그 안의 클립을 꺼낸다. 폴더를 옮겨도 찾는다.</summary>
        private static AnimationClip FindClip(string fileName)
        {
            foreach (var guid in AssetDatabase.FindAssets(fileName))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileName(path) != fileName + ".anim.fbx") continue;
                var clip = AssetDatabase.LoadAllAssetsAtPath(path)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                if (clip != null) return clip;
            }
            return null;
        }

        /// <summary>Chibi 아바타가 있으면 그것을, 없으면 캡슐을 모델로 쓴다. 충돌은 CharacterController 하나로만 한다.</summary>
        private static Transform CreateVisual(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
            GameObject visual;
            if (prefab != null)
            {
                visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
            }
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.name = "Visual (Capsule)";
                visual.transform.SetParent(parent, false);
                visual.transform.localPosition = new Vector3(0f, 1f, 0f);
            }
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
            return visual.transform;
        }

        private static float MeasureHeight(Transform visual, float fallback)
        {
            var renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return fallback;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            float height = bounds.max.y - visual.parent.position.y;
            return height > 0.3f ? height : fallback;
        }

        private static void CreateGround(Vector3 center)
        {
            const float extent = 220f;
            string meshPath = $"{Root}/Demo/Ground.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Ground" };
                mesh.vertices = new[]
                {
                    new Vector3(-extent, 0, -extent), new Vector3(-extent, 0, extent),
                    new Vector3(extent, 0, extent), new Vector3(extent, 0, -extent),
                };
                mesh.uv = Enumerable.Repeat(GrassUv, 4).ToArray();
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, meshPath);
            }

            var ground = new GameObject("Ground");
            ground.transform.position = center;
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.AddComponent<MeshRenderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>(SourceRoot + "/Materials/Color.mat");
            var collider = ground.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -0.5f, 0f);
            collider.size = new Vector3(extent * 2f, 1f, extent * 2f);
            ground.AddComponent<FootstepSurface>().SetSurface(GrassSurface);
            GameObjectUtility.SetStaticEditorFlags(ground, StaticEditorFlags.BatchingStatic);
        }

        // ───────────── 7. 오디오 (Wwise) ─────────────

        private const string GrassSurface = "Grass";
        private const string DirtSurface = "Dirt";
        private const string BankRegistryPath = Root + "/Demo/WwiseBankRegistry.asset";

        [MenuItem("Tools/Demo/마을 데모 오디오 배치", priority = 13)]
        private static void SetupAudioMenu()
        {
            const string title = "마을 데모 오디오 배치";
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog(title, $"데모 씬이 없습니다.\n{ScenePath}\n\n'마을 데모 맵 생성'을 먼저 실행하세요.", "확인");
                return;
            }
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath);
            }

            string report = SetupAudio(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[VillageDemo] 오디오 배치 완료 — {report}");
        }

        /// <summary>
        /// Wwise 오브젝트(WwiseGlobal·부트스트랩·리스너)와 플레이어 소리(존 리스너·발소리), 바닥 재질을 둔다.
        /// 이미 있는 것은 그대로 둔다. 뱅크 레지스트리는 매번 다시 수집한다.
        /// </summary>
        private static string SetupAudio(Scene scene)
        {
            var registry = WwiseSceneSetup.EnsureRegistry(BankRegistryPath);
            WwiseSceneSetup.EnsureWwiseGlobal(scene);
            WwiseSceneSetup.EnsureBootstrap(scene, registry);

            var roots = scene.GetRootGameObjects();
            var camera = roots.Select(r => r.GetComponent<Camera>()).FirstOrDefault(c => c != null && c.CompareTag("MainCamera"));
            if (camera != null) WwiseSceneSetup.EnsureListener(camera.gameObject);

            var player = roots.FirstOrDefault(r => r.name == PlayerName && r.GetComponent<PlayerMover>() != null);
            if (player != null)
            {
                // 존 앰비언스·리버브와 발소리를 같은 오브젝트에서 내야 리버브가 발소리에 걸린다.
                if (!player.TryGetComponent<AudioZoneListener>(out _)) player.AddComponent<AudioZoneListener>();
                if (!player.TryGetComponent<FootstepAudio>(out var footsteps)) footsteps = player.AddComponent<FootstepAudio>();
                foreach (var events in player.GetComponentsInChildren<FootstepEvents>(true))
                {
                    events.Sound = footsteps;
                    EditorUtility.SetDirty(events);
                }
            }

            foreach (var root in roots)
            {
                if (root.name == "Ground" && !root.TryGetComponent<FootstepSurface>(out _))
                    root.AddComponent<FootstepSurface>().SetSurface(GrassSurface);
                if (root.name == RoadBedName && !root.TryGetComponent<FootstepSurface>(out _))
                {
                    if (!root.TryGetComponent<MeshCollider>(out var collider)) collider = root.AddComponent<MeshCollider>();
                    collider.sharedMesh = root.GetComponent<MeshFilter>().sharedMesh;
                    root.AddComponent<FootstepSurface>().SetSurface(DirtSurface);
                }
            }

            bool weather = EnsureWeather(scene, camera);
            bool pauseMenu = EnsurePauseMenu(scene);

            return $"뱅크 {registry.Banks.Count}개, 리스너 {(camera != null ? "카메라" : "없음")}, 플레이어 {(player != null ? "존·발소리" : "없음")}" +
                   $", 날씨 {(weather ? "새로 둠" : "있음")}, Esc 메뉴 {(pauseMenu ? "새로 둠" : "있음")}";
        }

        private const string PauseMenuName = "PauseMenu";
        private const string PauseMenuUxmlPath = "Assets/Demo/UI/PauseMenu.uxml";
        private const string PauseMenuPanelSettingsPath = "Assets/Demo/UI/PauseMenuPanelSettings.asset";

        /// <summary>
        /// Esc 일시 정지 메뉴(볼륨 조절 포함)를 둔다. 오디오 서비스는 부트스트랩이 IAudioClient로 넘겨주므로 연결할 것은 없다.
        /// 이미 있으면 빠진 컴포넌트와 UXML·패널 설정만 채운다. 새로 두었으면 true.
        /// </summary>
        private static bool EnsurePauseMenu(Scene scene)
        {
            var go = scene.GetRootGameObjects().FirstOrDefault(r => r.TryGetComponent<PauseMenu>(out _));
            bool created = go == null;
            if (created) go = new GameObject(PauseMenuName);
            if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);

            if (!go.TryGetComponent<UnityEngine.UIElements.UIDocument>(out var doc)) doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            if (!go.TryGetComponent<PauseMenu>(out _)) go.AddComponent<PauseMenu>();
            doc.panelSettings = EnsurePauseMenuPanelSettings();
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(PauseMenuUxmlPath);
            if (doc.visualTreeAsset == null) Debug.LogError($"[Demo] Esc 메뉴 UXML이 없습니다: {PauseMenuUxmlPath}");
            EditorUtility.SetDirty(doc);
            return created;
        }

        /// <summary>Esc 메뉴용 패널 설정. 꾸미기(0)·날씨 관리자(100) 화면보다 위에 그려 뒤를 가린다. 없을 때만 만든다.</summary>
        private static UnityEngine.UIElements.PanelSettings EnsurePauseMenuPanelSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(PauseMenuPanelSettingsPath);
            if (settings != null) return settings;

            settings = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(WeatherThemePath);
            settings.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.sortingOrder = 1000;
            AssetDatabase.CreateAsset(settings, PauseMenuPanelSettingsPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        private const string WeatherName = "Weather";

        /// <summary>
        /// 날씨 진행자·화면 연출·관리자 모드(F2)를 한 오브젝트에 둔다. 이미 있으면 빠진 컴포넌트만 채운다.
        /// 해는 씬의 Directional Light, 비·눈은 메인 카메라를 따라간다. 새로 두었으면 true.
        /// </summary>
        private static bool EnsureWeather(Scene scene, Camera camera)
        {
            var roots = scene.GetRootGameObjects();
            var go = roots.FirstOrDefault(r => r.TryGetComponent<Weather.WeatherDirector>(out _));
            bool created = go == null;
            if (created) go = new GameObject(WeatherName);
            if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);

            if (!go.TryGetComponent<Weather.WeatherDirector>(out _)) go.AddComponent<Weather.WeatherDirector>();
            if (!go.TryGetComponent<Weather.WeatherVisuals>(out var visuals)) visuals = go.AddComponent<Weather.WeatherVisuals>();
            if (!go.TryGetComponent<UnityEngine.UIElements.UIDocument>(out var doc)) doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            if (!go.TryGetComponent<Weather.WeatherAdminPanel>(out _)) go.AddComponent<Weather.WeatherAdminPanel>();
            doc.panelSettings = EnsureWeatherPanelSettings();
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(WeatherScreenUxmlPath);
            if (doc.visualTreeAsset == null) Debug.LogError($"[Demo] 날씨 관리자 화면 UXML이 없습니다: {WeatherScreenUxmlPath}");
            EditorUtility.SetDirty(doc);

            var sun = roots.SelectMany(r => r.GetComponentsInChildren<Light>(true)).FirstOrDefault(l => l.type == LightType.Directional);
            visuals.Configure(sun, camera != null ? camera.transform : null);
            EditorUtility.SetDirty(visuals);
            return created;
        }

        private const string WeatherScreenUxmlPath = "Assets/Weather/UI/WeatherAdminScreen.uxml";
        private const string WeatherThemePath = "Assets/Weather/UI/WeatherRuntimeTheme.tss";
        private const string WeatherPanelSettingsPath = "Assets/Weather/UI/WeatherPanelSettings.asset";

        /// <summary>관리자 화면용 패널 설정(1920x1080 기준, 다른 UI 위). 없을 때만 만든다.</summary>
        private static UnityEngine.UIElements.PanelSettings EnsureWeatherPanelSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(WeatherPanelSettingsPath);
            if (settings != null) return settings;

            settings = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(WeatherThemePath);
            settings.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.sortingOrder = 100;
            AssetDatabase.CreateAsset(settings, WeatherPanelSettingsPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        // ───────────── 6. 맵 밖 꾸밈 (씬 전용) ─────────────

        private const string BackdropName = "Backdrop";
        private const string RoadBedName = "RoadBed";
        private const string OutskirtsName = "Outskirts";

        /// <summary>
        /// 흙길 바닥·남쪽 숲띠·배경 산을 다시 만든다. 맵 데이터가 아니라 씬에만 있는 것들이다.
        /// 길 래퍼 높이 보정도 함께 한다. 플레이어·맵 배치는 건드리지 않는다.
        /// </summary>
        [MenuItem("Tools/Demo/마을 데모 배경 새로 고침", priority = 12)]
        private static void RebuildDecorMenu()
        {
            const string title = "마을 데모 배경 새로 고침";
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog(title, $"데모 씬이 없습니다.\n{ScenePath}\n\n'마을 데모 맵 생성'을 먼저 실행하세요.", "확인");
                return;
            }
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath);
            }

            int lifted = EnsurePathLift();
            RebuildDecor(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[VillageDemo] 배경 새로 고침 완료 — 흙길·남쪽 숲·배경 산" + (lifted > 0 ? $", 길 래퍼 {lifted}개 높이 보정" : ""));
        }

        private static void RebuildDecor(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name is BackdropName or RoadBedName or OutskirtsName) Object.DestroyImmediate(root);

            var center = new Vector3(MapSize.x * 0.5f, 0f, MapSize.z * 0.5f);
            foreach (var go in new[] { CreateRoadBed(), CreateOutskirts(), CreateBackdrop(center) })
                SceneManager.MoveGameObjectToScene(go, scene);
        }

        /// <summary>
        /// 길 밑 흙바닥. 가장자리를 1.5m 마다 조금씩 흔들어 칼같은 띠가 아니라 다져진 길로 보이게 한다.
        /// 남북 길은 맵 남쪽 끝을 지나 숲 사이로 이어진다(마을 밖으로 나가는 길).
        /// </summary>
        private static GameObject CreateRoadBed()
        {
            const float halfWidth = 2.3f;
            const float exitLength = 34f;
            var rng = new Random(7);
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            var ns = RoadNorthSouth;
            var ew = RoadEastWest;
            float nsX = ns.center.x, ewZ = ew.center.y;
            AddStrip(new Vector2(nsX, ns.yMin - exitLength), new Vector2(nsX, ns.yMax - 0.3f));
            AddStrip(new Vector2(ew.xMin + 0.3f, ewZ), new Vector2(ew.xMax - 0.3f, ewZ));

            string meshPath = $"{Root}/Demo/RoadBed.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh { name = "RoadBed" };
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, Enumerable.Repeat(DirtUv, vertices.Count).ToList());
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, meshPath);
            else EditorUtility.SetDirty(mesh);

            var bed = new GameObject(RoadBedName);
            bed.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = bed.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(SourceRoot + "/Materials/Color.mat");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // 발소리: 풀밭(0)보다 1.5cm 위라 발밑 레이가 흙길을 먼저 맞힌다. 길 위 돌은 표시가 없어 건너뛴다.
            bed.AddComponent<MeshCollider>().sharedMesh = mesh;
            bed.AddComponent<FootstepSurface>().SetSurface(DirtSurface);
            GameObjectUtility.SetStaticEditorFlags(bed, StaticEditorFlags.BatchingStatic);
            return bed;

            void AddStrip(Vector2 from, Vector2 to)
            {
                Vector2 dir = to - from;
                float length = dir.magnitude;
                dir /= length;
                var side = new Vector2(-dir.y, dir.x);
                int segments = Mathf.Max(1, Mathf.RoundToInt(length / 1.5f));
                int start = vertices.Count;
                for (int i = 0; i <= segments; i++)
                {
                    Vector2 c = from + dir * (length * i / segments);
                    float left = halfWidth + Jitter(rng, 0.35f);
                    float right = halfWidth + Jitter(rng, 0.35f);
                    Vector2 l = c + side * left, r = c - side * right;
                    vertices.Add(new Vector3(l.x, RoadBedHeight, l.y));
                    vertices.Add(new Vector3(r.x, RoadBedHeight, r.y));
                }
                // 위에서 봤을 때 시계 방향 = 윗면이 앞면.
                for (int i = 0; i < segments; i++)
                {
                    int a = start + i * 2;
                    triangles.AddRange(new[] { a, a + 2, a + 3, a, a + 3, a + 1 });
                }
            }
        }

        /// <summary>
        /// 맵 남쪽 바깥 숲띠. 카메라가 남쪽에 있어 기본 구도에서 플레이어 뒤로 보이는 곳이다.
        /// 밖으로 나가는 흙길 양옆은 비워 둔다. 원본 프리팹을 그대로 쓴다(그리드 밖이라 래퍼·정의가 필요 없다).
        /// </summary>
        private static GameObject CreateOutskirts()
        {
            var root = new GameObject(OutskirtsName);
            var rng = new Random(20261118);
            string[] trees = Enumerable.Range(1, 8).Select(i => $"Tree_{i}")
                .Concat(Enumerable.Range(1, 5).Select(i => $"Pine Tree_{i}")).ToArray();
            string[] rocks = Enumerable.Range(1, 4).Select(i => $"Rock_{i}").ToArray();

            var area = new Rect(-14f, -34f, MapSize.x + 28f, 31f); // z -34 ~ -3
            float roadX = RoadNorthSouth.center.x;
            const float roadClear = 5.5f;
            const float spacing = 5f;
            var placed = new List<Vector2>();

            for (int attempt = 0; attempt < 2000 && placed.Count < 70; attempt++)
            {
                var p = new Vector2(Lerp(area.xMin, area.xMax), Lerp(area.yMin, area.yMax));
                // 길가에 가까울수록, 맵 가장자리에 가까울수록 듬성듬성: 앞줄이 벽처럼 막지 않게.
                if (Mathf.Abs(p.x - roadX) < roadClear) continue;
                if (p.y > -6f && rng.NextDouble() < 0.5) continue;
                if (placed.Any(q => (q - p).sqrMagnitude < spacing * spacing)) continue;
                placed.Add(p);
                Spawn(trees[rng.Next(trees.Length)], p, Lerp(0.85f, 1.25f));
            }
            // 길가 바위 몇 개.
            for (int i = 0; i < 8; i++)
            {
                float side = rng.Next(2) == 0 ? -1f : 1f;
                var p = new Vector2(roadX + side * Lerp(3.2f, 4.5f), Lerp(-30f, -2f));
                Spawn(rocks[rng.Next(rocks.Length)], p, Lerp(0.6f, 1f));
            }
            return root;

            float Lerp(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

            void Spawn(string prefabName, Vector2 p, float scale)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceRoot}/Prefabs/{prefabName}.prefab");
                if (prefab == null) return;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                go.transform.SetPositionAndRotation(new Vector3(p.x, 0f, p.y), Quaternion.Euler(0f, Lerp(0f, 360f), 0f));
                go.transform.localScale = Vector3.one * scale;
            }
        }

        private static float Jitter(Random rng, float amount) => ((float)rng.NextDouble() * 2f - 1f) * amount;

        /// <summary>그리드 밖 배경 산. 맵 데이터가 아니라 씬에 직접 둔다. 남쪽(270°)은 카메라 뒤 숲띠 너머를 막는다.</summary>
        private static GameObject CreateBackdrop(Vector3 center)
        {
            var backdrop = new GameObject(BackdropName);
            var spots = new (int index, float angle, float distance)[]
            {
                (1, 90f, 120f), (2, 140f, 125f), (3, 40f, 130f), (4, 185f, 120f), (2, -5f, 125f), (3, 240f, 130f), (1, 300f, 125f),
            };
            foreach (var (index, angle, distance) in spots)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceRoot}/Prefabs/Mountain_{index}.prefab");
                if (prefab == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, backdrop.transform);
                float rad = angle * Mathf.Deg2Rad;
                go.transform.position = center + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * distance;
                go.transform.rotation = Quaternion.Euler(0f, 90f - angle, 0f);
            }
            return backdrop;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
