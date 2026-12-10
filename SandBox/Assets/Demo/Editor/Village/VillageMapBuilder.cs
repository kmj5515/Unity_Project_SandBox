using System.Collections.Generic;
using System.Linq;
using Audio;
using MapTool.Core;
using MapTool.Editor;
using UnityEditor;
using UnityEngine;
using static Demo.Editor.VillageDemoConfig;
using static Demo.Editor.VillageDefinitionBuilder;
using Random = System.Random;

namespace Demo.Editor
{
    /// <summary>
    /// 2단계: 존 오디오 프로필(마을 / 숲 / 절벽 메아리).
    /// 3단계: 맵 에셋(배치 + 존 + 스폰) — 맵툴 커맨드로만 채운다.
    /// </summary>
    internal static class VillageMapBuilder
    {
        // ───────────── 오디오 프로필 ─────────────

        internal sealed class Profiles
        {
            public string Village;
            public string Forest;
            public string CliffEcho;
        }

        /// <summary>이름은 Wwise 프로젝트 이름 자리표시. Wwise 통합 시 실제 이벤트·버스·뱅크로 바꾼다.</summary>
        internal static Profiles GenerateProfiles()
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

        // ───────────── 맵 ─────────────

        internal static MapAsset GenerateMap(Profiles profiles, out string report)
        {
            var existing = AssetDatabase.LoadAssetAtPath<MapAsset>(MapPath);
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

            AssetDatabase.CreateAsset(map, MapPath);
            AssetDatabase.SaveAssets();
            report = $"맵 새로 만듦(오브젝트 {map.Data.Count}개, 존 {map.Data.Zones.Count}개, 스폰 {map.Data.Spawns.Count}개" +
                     (layout.Failures.Count > 0 ? $", 실패 {layout.Failures.Count}건" : "") + ")";
            foreach (string failure in layout.Failures) Debug.LogWarning($"[VillageDemo] 배치 실패: {failure}");
            return map;
        }

        /// <summary>
        /// 집 세 채의 자리(점유 최소 칸)와 방향. 문이 남쪽(기본 카메라 쪽)을 보게 돌려 길에서 문이 보이게 한다.
        /// 동·서를 보는 문은 북쪽을 바라보는 기본 카메라에서 벽이 옆으로 누워 거의 보이지 않아 쓰지 않는다.
        /// 원본(R0)에서 House_1·2 의 문은 +z 면, House_3 는 -x 면에 있다. R90 = 위에서 볼 때 시계 방향 90°.
        ///  - House_1: R180 → 문이 남쪽, 남북 길(x 29~33) 쪽 모서리 가까이. 가로등 줄(x 27)과 1칸, 남쪽 울타리(z 3)와 5칸 띄운다.
        ///  - House_2: R180 → 문이 남쪽. 남북 길 건너편.
        ///  - House_3: R270 → 문이 남쪽, 동서 길(z 25~29)을 바로 본다.
        /// 문 위치(집 기준)는 <see cref="VillageInteriors"/>가 집의 회전을 따라 옮긴다.
        /// </summary>
        internal static readonly (string Name, Vector3Int Cell, GridRotation Rotation)[] HouseLayout =
        {
            ("House_1", new Vector3Int(15, 0, 9), GridRotation.R180),
            ("House_2", new Vector3Int(38, 0, 10), GridRotation.R180),
            ("House_3", new Vector3Int(13, 0, 32), GridRotation.R270),
        };

        /// <summary>
        /// 이미 만든 맵의 집을 <see cref="HouseLayout"/> 자리·방향으로 옮긴다. 맵툴 커맨드로 옮기므로 맵툴에서 그대로 고칠 수 있다.
        /// 새 자리에 꽃·바위(흩뿌린 장식)가 걸리면 치우고, 그 밖의 것이 걸리면 그 집은 두고 이유를 돌려준다.
        /// </summary>
        internal static string ApplyHouseLayout(MapAsset map)
        {
            var catalog = EditorObjectCatalog.LoadAll();
            var service = new PlacementService(map.Data, catalog, PlacementService.CreateDefaultRules());
            var lines = new List<string>();
            int cleared = 0;

            foreach (var (name, cell, rotation) in HouseLayout)
            {
                string id = IdOf(name);
                var house = map.Data.Objects.FirstOrDefault(o => o.DefinitionId == id);
                if (house.DefinitionId == null)
                {
                    lines.Add($"{name}: 맵에 없음");
                    continue;
                }
                if (house.Cell == cell && house.Rotation == rotation)
                {
                    lines.Add($"{name}: 그대로");
                    continue;
                }

                // 새 자리에 걸리는 흩뿌린 장식(꽃·바위)을 먼저 치운다. 화분(flower_pot)은 손으로 놓은 소품이라 두지 않는다.
                if (catalog.TryGet(id, out var definition))
                {
                    var target = house.WithPose(cell, rotation).GetBounds(definition);
                    var decor = map.Data.Objects
                        .Where(o => o.InstanceId != house.InstanceId && IsScatteredDecor(o.DefinitionId))
                        .Where(o => catalog.TryGet(o.DefinitionId, out var d) && OverlapsXZ(o.GetBounds(d), target))
                        .Select(o => o.InstanceId).ToList();
                    foreach (int instance in decor)
                        if (service.Execute(new RemoveCommand(instance)).IsValid) cleared++;
                }

                var result = service.Execute(new MoveCommand(house.InstanceId, cell, rotation));
                lines.Add(result.IsValid ? $"{name}: {house.Cell} {house.Rotation} → {cell} {rotation}" : $"{name}: 옮기지 못함 — {result}");
            }

            EditorUtility.SetDirty(map);
            AssetDatabase.SaveAssetIfDirty(map);
            return string.Join(", ", lines) + (cleared > 0 ? $" (장식 {cleared}개 치움)" : "");
        }

        private static bool IsScatteredDecor(string id) =>
            id.StartsWith(IdOf("Rock")) || (id.StartsWith(IdOf("Flower")) && id != IdOf("Flower Pot"));

        private static bool OverlapsXZ(BoundsInt a, BoundsInt b) =>
            a.xMin < b.xMax && b.xMin < a.xMax && a.zMin < b.zMax && b.zMin < a.zMax;

        /// <summary>
        /// 스폰이 없는 예전 데모 맵에 데모 스폰을 넣는다(스폰 기능 전에 만든 맵 이전용). 이미 있으면 건드리지 않는다.
        /// 맵툴 커맨드로 넣으므로 아티스트가 나중에 맵툴에서 그대로 고칠 수 있다. 추가한 개수를 돌려준다.
        /// </summary>
        internal static int EnsureDemoSpawns(MapAsset map)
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
                foreach (var house in HouseLayout) Place(IdOf(house.Name), house.Cell.x, house.Cell.z, house.Rotation);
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
    }
}
