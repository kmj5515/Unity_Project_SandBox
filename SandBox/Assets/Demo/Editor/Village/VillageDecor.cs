using System.Collections.Generic;
using System.Linq;
using Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Demo.Editor.VillageDemoConfig;
using Random = System.Random;

namespace Demo.Editor
{
    /// <summary>
    /// 맵 밖 꾸밈(흙길 바닥·남쪽 숲띠·배경 산). 맵 데이터가 아니라 씬에만 있는 것들이다.
    /// </summary>
    internal static class VillageDecor
    {
        /// <summary>
        /// 흙길 바닥·남쪽 숲띠·배경 산을 다시 만든다. 플레이어·맵 배치는 건드리지 않는다.
        /// <see cref="GeneratedDecor"/> 표시가 붙은 루트만 지운다. 표시가 하나도 없는 예전 씬이면 이름으로 찾는다.
        /// 지우기·만들기는 Undo 에 남는다(흙길 메시 에셋은 같은 시드로 다시 쓰므로 결과가 같다).
        /// </summary>
        internal static void RebuildDecor(Scene scene)
        {
            foreach (var root in FindDecorRoots(scene)) Undo.DestroyObjectImmediate(root);

            var center = new Vector3(MapSize.x * 0.5f, 0f, MapSize.z * 0.5f);
            foreach (var go in new[] { CreateRoadBed(), CreateOutskirts(), CreateBackdrop(center) })
            {
                go.AddComponent<GeneratedDecor>();
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, "배경 새로 고침");
            }
        }

        private static GameObject[] FindDecorRoots(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var marked = roots.Where(r => r.TryGetComponent<GeneratedDecor>(out _)).ToArray();
            return marked.Length > 0
                ? marked
                : roots.Where(r => r.name is BackdropName or RoadBedName or OutskirtsName).ToArray();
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

            // z -34 ~ -10. 앞줄을 -10 까지 비운다: 집 문이 남쪽을 보고 있어 문 앞(z≈8)에 서면 카메라가 z≈-4 까지 내려오는데,
            // 그보다 가까운 나무는 카메라 바로 앞에서 화면을 가린다. 마을 입구 스폰에서는 어차피 카메라 뒤라 보이지 않던 줄이다.
            var area = new Rect(-14f, -34f, MapSize.x + 28f, 24f);
            float roadX = RoadNorthSouth.center.x;
            const float roadClear = 5.5f;
            const float spacing = 5f;
            var placed = new List<Vector2>();

            for (int attempt = 0; attempt < 2000 && placed.Count < 70; attempt++)
            {
                var p = new Vector2(Lerp(area.xMin, area.xMax), Lerp(area.yMin, area.yMax));
                // 길가에 가까울수록, 맵 가장자리에 가까울수록 듬성듬성: 앞줄이 벽처럼 막지 않게.
                if (Mathf.Abs(p.x - roadX) < roadClear) continue;
                if (p.y > -14f && rng.NextDouble() < 0.5) continue;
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
    }
}
