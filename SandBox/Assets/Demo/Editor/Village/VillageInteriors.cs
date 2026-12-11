using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using static Demo.Editor.VillageDemoConfig;

namespace Demo.Editor
{
    /// <summary>
    /// 마을 집 세 채에 드나드는 문과 실내 방을 만든다. 실내는 같은 씬의 마을 아래(y=<see cref="FloorY"/>)에 있고,
    /// 둘레를 검은 바닥으로 깔아 방만 보이게 한다. 천장은 없고 카메라 쪽 벽은 <see cref="InteriorWall"/>이 낮춘다.
    /// 방은 문이 로컬 +z 벽에 오도록 짠 뒤 바깥 문 방향으로 돌려 놓는다(들어가면 바깥과 같은 쪽에 문이 있다).
    /// 다시 실행하면 <see cref="RootName"/> 아래를 지우고 새로 만든다. 플레이어에는 <see cref="DoorInteractor"/>만 더한다.
    /// </summary>
    internal static class VillageInteriors
    {
        internal const string RootName = "Interiors";
        private const float FloorY = -60f;
        private const string MaterialFolder = Root + "/Interior";

        // 방 크기(m). 이 팩의 캐릭터는 키가 3m 가까이 되어 실제 집보다 크게 잡는다.
        private const float RoomWidth = 12f, RoomDepth = 9f, RoomHeight = 3.6f, WallThickness = 0.2f;
        private const float DoorWidth = 1.6f, DoorHeight = 2.8f;
        /// <summary>손으로 짠 가구(침대·탁자·선반)를 캐릭터에 맞추는 배율. 팩 소품은 원래 크기로 둔다.</summary>
        private const float FurnitureScale = 1.3f;

        /// <summary>
        /// 집별 바깥 문(회전 전, 집 기준): 문이 난 벽의 바깥 방향과, 집 피벗에서 그 벽을 따라 문 가운데까지의 거리(m).
        /// 집 메시가 통짜라 문 위치는 정면 렌더에서 잰 값이다. 맵에서 집을 돌리면 집의 회전을 따라 옮긴다. 벽 표면은 레이캐스트로 찾는다.
        /// </summary>
        private static readonly (string House, Vector3 LocalOutward, float Lateral)[] Doors =
        {
            ("House_1", Vector3.forward, -1.56f),
            ("House_2", Vector3.forward, -1.42f),
            ("House_3", Vector3.left, 2.51f),
        };

        private static readonly Color[] RugColors = { new(0.62f, 0.22f, 0.2f), new(0.2f, 0.36f, 0.55f), new(0.33f, 0.48f, 0.27f) };
        private static readonly Color[] BlanketColors = { new(0.85f, 0.55f, 0.6f), new(0.95f, 0.8f, 0.45f), new(0.55f, 0.7f, 0.9f) };

        private sealed class Palette
        {
            public Material Floor, Wall, Trim, Wood, DarkWood, Linen, Stone, Window, Void, VoidUnlit, Fire, Doormat;
            public Material[] Rug, Blanket;
        }

        internal static string Build(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            foreach (var old in roots.Where(r => r.name == RootName)) Undo.DestroyObjectImmediate(old);

            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, VillageUndo.Name);

            var palette = EnsurePalette();
            var prompt = Undo.AddComponent<UnityEngine.UIElements.UIDocument>(root);
            prompt.panelSettings = VillageSceneServices.EnsurePauseMenuPanelSettings();
            prompt.sortingOrder = -10; // 같은 패널의 Esc 메뉴보다 아래
            Undo.AddComponent<DoorPrompt>(root);
            // 실내 둘레를 검게: 방 바깥으로 보이는 것은 이 바닥뿐이다.
            var center = new Vector3(MapSize.x * 0.5f, FloorY - 0.4f, MapSize.z * 0.5f);
            // 빛을 받지 않는 검정이라 마을 나무·집의 그림자가 비치지 않는다.
            var voidFloor = Box(root.transform, "VoidFloor", center, new Vector3(600f, 0.1f, 600f), palette.VoidUnlit, collider: false);
            var voidRenderer = voidFloor.GetComponent<MeshRenderer>();
            voidRenderer.shadowCastingMode = ShadowCastingMode.Off;
            voidRenderer.receiveShadows = false;

            int built = 0;
            var missing = new System.Collections.Generic.List<string>();
            for (int i = 0; i < Doors.Length; i++)
            {
                var spec = Doors[i];
                var house = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == spec.House);
                if (house == null)
                {
                    missing.Add(spec.House);
                    continue;
                }
                var outward = Vector3.ProjectOnPlane(house.rotation * spec.LocalOutward, Vector3.up).normalized;
                BuildHouse(root.transform, house, outward, spec.Lateral, i, palette);
                built++;
            }

            var player = roots.FirstOrDefault(r => r.name == PlayerName && r.GetComponent<PlayerMover>() != null);
            if (player != null) VillageUndo.Ensure<DoorInteractor>(player);

            return $"집 {built}채{(missing.Count > 0 ? $" (못 찾음: {string.Join(", ", missing)})" : "")}, 플레이어 문 상호작용 {(player != null ? "있음" : "플레이어 없음")}";
        }

        private static void BuildHouse(Transform root, Transform house, Vector3 outward, float lateral, int index, Palette palette)
        {
            var group = new GameObject(house.name).transform;
            group.SetParent(root, false);

            // ── 바깥 문 ──
            // 문이 난 벽을 따라가는 방향. 집이 돌면 바깥 방향과 함께 돌아서 피벗 기준 거리(lateral)가 그대로 맞는다.
            var across = Vector3.Cross(Vector3.up, outward);
            var bounds = WorldBounds(house);
            var line = house.position + across * lateral;
            var face = FindWallFace(house, line, outward, bounds);
            var outsideDoor = CreatePortal(group, "Door_Outside", face + outward * 0.35f, outward, "들어가기", 2.2f, out var outsideArrival);
            outsideArrival.localPosition = new Vector3(0f, 0f, 1.3f);
            SnapToGround(outsideArrival);
            // 발판: 벽에 붙여 땅 위에. 레이캐스트에 걸리지 않게 충돌체 없이 만들고, 땅 높이는 만들기 전에 잰다.
            var matPos = face + outward * 0.6f;
            if (Physics.Raycast(matPos + Vector3.up * 3f, Vector3.down, out var ground, 6f)) matPos.y = ground.point.y;
            var outsideMat = Doormat(group, palette);
            outsideMat.SetPositionAndRotation(matPos, Quaternion.LookRotation(outward));

            // ── 실내 방 ──
            var room = new GameObject("Room").transform;
            room.SetParent(group, false);
            room.SetPositionAndRotation(new Vector3(bounds.center.x, FloorY, bounds.center.z), Quaternion.LookRotation(outward));
            var interior = Undo.AddComponent<InteriorRoom>(room.gameObject);
            interior.LocalBounds = new Bounds(new Vector3(0f, RoomHeight * 0.5f, 0f), new Vector3(RoomWidth, RoomHeight + 2f, RoomDepth));

            float doorX = Mathf.Clamp(lateral, -RoomWidth * 0.5f + 2f, RoomWidth * 0.5f - 2f);
            BuildShell(room, doorX, palette);
            BuildFurniture(room, doorX, index, palette);

            var insidePos = room.TransformPoint(new Vector3(doorX, 0f, RoomDepth * 0.5f - 0.45f));
            var insideDoor = CreatePortal(group, "Door_Inside", insidePos, -outward, "나가기", 1.8f, out var insideArrival);
            insideArrival.localPosition = new Vector3(0f, 0.05f, 1.2f);
            var insideMat = Doormat(room, palette);
            insideMat.localPosition = new Vector3(doorX, 0f, RoomDepth * 0.5f - 0.65f);

            outsideDoor.Configure(insideDoor, outsideArrival, "들어가기", 2.2f);
            insideDoor.Configure(outsideDoor, insideArrival, "나가기", 1.8f);
            outsideDoor.SetLantern(PlaceLantern(group, house, face, outward));
            EditorUtility.SetDirty(outsideDoor);
            EditorUtility.SetDirty(insideDoor);
        }

        // ───────────── 문 ─────────────

        private static DoorPortal CreatePortal(Transform parent, string name, Vector3 position, Vector3 forward, string prompt, float radius,
            out Transform arrival)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
            arrival = new GameObject("Arrival").transform;
            arrival.SetParent(go.transform, false);
            var portal = go.AddComponent<DoorPortal>();
            portal.Configure(null, arrival, prompt, radius);
            return portal;
        }

        // 팩 랜턴(Lantern.prefab): 기둥은 피벗, 팔이 +z 로 뻗어 끝에 유리(머티리얼 1번)가 달려 있다.
        private const float LanternSide = 1.7f;     // 문 가운데에서 기둥까지(벽을 따라)
        private const float LanternOut = 0.45f;     // 벽에서 기둥까지
        private static readonly Vector3 LanternGlass = new(0f, 2.26f, 1.04f);

        /// <summary>
        /// 바깥 문 옆에 랜턴을 세운다. 팔이 문 쪽으로 오게 돌리고, 기둥이 무엇과도 겹치지 않는 쪽을 고른다(둘 다 막히면 오른쪽).
        /// 불은 꺼 둔 채로 두고, 플레이어가 문 앞에 서면 DoorInteractor 가 켠다. 실내 문은 하나뿐이라 달지 않는다.
        /// </summary>
        private static DoorLantern PlaceLantern(Transform parent, Transform house, Vector3 face, Vector3 outward)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceRoot}/Prefabs/Lantern.prefab");
            if (asset == null)
            {
                Debug.LogWarning("[VillageDemo] 랜턴 프리팹이 없어 문 랜턴을 건너뜁니다.");
                return null;
            }

            var across = Vector3.Cross(Vector3.up, outward);
            Physics.SyncTransforms();
            float side = 1f;
            foreach (float s in new[] { 1f, -1f })
            {
                var p = face + outward * LanternOut + across * (s * LanternSide);
                bool blocked = false;
                foreach (var c in Physics.OverlapCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 2.6f, 0.3f))
                    if (c.name != "Ground") { blocked = true; break; }
                if (blocked) continue;
                side = s;
                break;
            }

            var pos = face + outward * LanternOut + across * (side * LanternSide);
            if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var ground, 6f)) pos.y = ground.point.y;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = "DoorLantern";
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-across * side)); // 팔(+z)이 문 쪽

            var lightGo = new GameObject("LanternLight");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = LanternGlass + Vector3.down * 0.15f;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.74f, 0.4f);
            light.range = 5f;
            light.shadows = LightShadows.None;
            light.enabled = false;

            var lantern = go.AddComponent<DoorLantern>();
            lantern.Configure(light, go.GetComponent<MeshRenderer>(), 1);
            return lantern;
        }

        /// <summary>문 앞 발판(테두리 + 판). 피벗은 바닥 가운데, 앞쪽은 문에서 나오는 방향.</summary>
        private static Transform Doormat(Transform parent, Palette p)
        {
            var mat = Group(parent, "Doormat", Vector3.zero);
            Box(mat, "Edge", new Vector3(0f, 0.015f, 0f), new Vector3(2.05f, 0.03f, 1.15f), p.DarkWood, collider: false);
            var top = Box(mat, "Mat", new Vector3(0f, 0.025f, 0f), new Vector3(1.85f, 0.04f, 0.95f), p.Doormat, collider: false);
            top.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return mat;
        }

        /// <summary>문 선을 따라 바깥에서 집 쪽으로 쏴서 벽 표면(바닥 높이)을 찾는다. 못 맞히면 경계 상자 면을 쓴다.</summary>
        private static Vector3 FindWallFace(Transform house, Vector3 line, Vector3 outward, Bounds bounds)
        {
            float reach = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(outward.x), 0f, Mathf.Abs(outward.z)));
            var origin = new Vector3(line.x, 1.2f, line.z);
            origin += outward * (Vector3.Dot(bounds.center - origin, outward) + reach + 5f); // 집 바깥 5m
            Physics.SyncTransforms();
            float best = float.MaxValue;
            Vector3 hitPoint = default;
            foreach (var hit in Physics.RaycastAll(origin, -outward, reach * 2f + 10f))
            {
                if (!hit.transform.IsChildOf(house) && !house.IsChildOf(hit.transform)) continue;
                if (hit.distance >= best) continue;
                best = hit.distance;
                hitPoint = hit.point;
            }
            if (best < float.MaxValue) return new Vector3(hitPoint.x, 0f, hitPoint.z);

            Debug.LogWarning($"[VillageDemo] {house.name} 벽을 레이캐스트로 찾지 못해 경계 상자 면을 씁니다.");
            var face = origin - outward * 5f;
            return new Vector3(face.x, 0f, face.z);
        }

        private static void SnapToGround(Transform t)
        {
            Physics.SyncTransforms();
            if (Physics.Raycast(t.position + Vector3.up * 3f, Vector3.down, out var hit, 6f))
                t.position = hit.point + Vector3.up * 0.05f;
        }

        private static Bounds WorldBounds(Transform t)
        {
            var b = new Bounds(t.position, Vector3.zero);
            foreach (var r in t.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            return b;
        }

        // ───────────── 방 껍데기 ─────────────

        private static void BuildShell(Transform room, float doorX, Palette p)
        {
            var floor = Box(room, "Floor", new Vector3(0f, -0.1f, 0f), new Vector3(RoomWidth, 0.2f, RoomDepth), p.Floor);
            floor.AddComponent<Audio.FootstepSurface>().SetSurface(WoodSurface); // 나무 바닥 발소리
            // 바닥 널: 얇은 줄로 결을 낸다.
            for (float x = -RoomWidth * 0.5f + 1f; x < RoomWidth * 0.5f; x += 1f)
                Box(room, "Plank", new Vector3(x, 0.002f, 0f), new Vector3(0.04f, 0.004f, RoomDepth), p.DarkWood, collider: false);

            float hw = RoomWidth * 0.5f, hd = RoomDepth * 0.5f;
            var door = Wall(room, "Wall_Door", new Vector3(0f, 0f, hd), Vector3.forward, RoomWidth + WallThickness * 2f, p);
            var back = Wall(room, "Wall_Back", new Vector3(0f, 0f, -hd), Vector3.back, RoomWidth + WallThickness * 2f, p);
            var left = Wall(room, "Wall_Left", new Vector3(-hw, 0f, 0f), Vector3.left, RoomDepth, p);
            var right = Wall(room, "Wall_Right", new Vector3(hw, 0f, 0f), Vector3.right, RoomDepth, p);

            // 실내 문(문짝 + 틀). 벽 표면(안쪽)에 붙인다. 벽 로컬 x 는 방 x 와 방향이 같다(+z 벽).
            WallDecor(door, "DoorFrame", doorX, (DoorHeight + 0.15f) * 0.5f, DoorWidth + 0.3f, DoorHeight + 0.15f, 0.06f, p.DarkWood);
            WallDecor(door, "Door", doorX, DoorHeight * 0.5f, DoorWidth, DoorHeight, 0.1f, p.Wood);
            WallDecor(door, "DoorKnob", doorX + DoorWidth * 0.35f, 1.3f, 0.12f, 0.12f, 0.16f, p.Trim);

            // 창문(뒷벽 둘, 옆벽 하나씩). 밖이 밝은 낮처럼 보이게 조금 빛나는 유리.
            // 옆벽 좌표는 벽 기준이라 방향이 다르다: 왼쪽 벽 +x = 방 +z, 오른쪽 벽 +x = 방 -z. 둘 다 방 뒤쪽(z -1.8)에 둬서 선반·벽난로와 겹치지 않게 한다.
            foreach (var (wall, xs) in new[] { (back, new[] { -2.5f, 2.5f }), (left, new[] { -1.8f }), (right, new[] { 1.8f }) })
            {
                foreach (float x in xs)
                {
                    WallDecor(wall, "WindowFrame", x, 1.9f, 1.7f, 1.4f, 0.06f, p.DarkWood);
                    WallDecor(wall, "Window", x, 1.9f, 1.45f, 1.15f, 0.08f, p.Window);
                }
            }

            // 걸레받이 겸 벽 아래 띠: 벽을 낮춰도 방 경계가 읽힌다.
            foreach (var wall in new[] { door, back, left, right })
                WallDecor(wall, "Trim", 0f, 0.12f, WallLength(wall), 0.24f, 0.04f, p.Trim);
        }

        private static float WallLength(Transform wall) => wall.GetComponent<BoxCollider>().size.x;

        /// <summary>벽 하나: 부모(충돌, forward = 바깥) + 보이는 메시(InteriorWall, 낮아지는 쪽).</summary>
        private static Transform Wall(Transform room, string name, Vector3 localCenter, Vector3 localOutward, float length, Palette p)
        {
            var wall = new GameObject(name).transform;
            wall.SetParent(room, false);
            wall.localPosition = localCenter + localOutward * (WallThickness * 0.5f) + Vector3.up * (RoomHeight * 0.5f);
            wall.localRotation = Quaternion.LookRotation(localOutward);
            var collider = wall.gameObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(length, RoomHeight, WallThickness);

            var visual = Box(wall, "Visual", Vector3.zero, new Vector3(length, RoomHeight, WallThickness), p.Wall, collider: false);
            visual.AddComponent<InteriorWall>();
            return wall;
        }

        /// <summary>벽 안쪽 면에 붙는 장식. 벽 메시의 자식이라 벽이 낮아지면 함께 눌린다. 좌표는 벽 기준(m, 바닥이 y=0).</summary>
        private static void WallDecor(Transform wall, string name, float x, float y, float width, float height, float depth, Material material)
        {
            var visual = wall.Find("Visual");
            var s = visual.localScale; // (길이, 높이, 두께)
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.transform.SetParent(visual, false);
            // 벽 메시의 로컬 단위(크기 1 큐브)로 바꾼다. 안쪽 = 로컬 -z.
            go.transform.localScale = new Vector3(width / s.x, height / s.y, depth / s.z);
            go.transform.localPosition = new Vector3(x / s.x, (y - RoomHeight * 0.5f) / s.y, -0.5f - depth * 0.5f / s.z);
        }

        // ───────────── 가구 ─────────────

        private static void BuildFurniture(Transform room, float doorX, int index, Palette p)
        {
            float hw = RoomWidth * 0.5f, hd = RoomDepth * 0.5f;

            Box(room, "Rug", new Vector3(0f, 0.01f, 0.4f), new Vector3(4.2f, 0.02f, 2.8f), p.Rug[index % p.Rug.Length], collider: false);

            var furniture = new GameObject("Furniture").transform;
            furniture.SetParent(room, false);
            furniture.localScale = Vector3.one * FurnitureScale;
            float k = 1f / FurnitureScale; // 방 좌표(m) → 가구 묶음 좌표

            // 침대: 뒷벽 왼쪽 구석, 머리가 뒷벽.
            var bed = Group(furniture, "Bed", new Vector3((-hw + 1.1f) * k, 0f, (-hd + 1.3f) * k));
            Box(bed, "Frame", new Vector3(0f, 0.2f, 0f), new Vector3(1.2f, 0.4f, 2.1f), p.Wood);
            Box(bed, "Mattress", new Vector3(0f, 0.47f, 0.02f), new Vector3(1.1f, 0.16f, 2.0f), p.Linen, collider: false);
            Box(bed, "Blanket", new Vector3(0f, 0.57f, 0.35f), new Vector3(1.14f, 0.06f, 1.3f), p.Blanket[index % p.Blanket.Length], collider: false);
            Box(bed, "Pillow", new Vector3(0f, 0.6f, -0.78f), new Vector3(0.75f, 0.14f, 0.36f), p.Linen, collider: false);
            Box(bed, "Headboard", new Vector3(0f, 0.55f, -1.02f), new Vector3(1.24f, 1.1f, 0.08f), p.DarkWood, collider: false);

            // 탁자: 방 오른쪽 가운데.
            var table = Group(furniture, "Table", new Vector3(2.2f * k, 0f, -0.6f * k));
            Box(table, "Top", new Vector3(0f, 0.76f, 0f), new Vector3(1.5f, 0.07f, 0.9f), p.Wood);
            foreach (var (x, z) in new[] { (-0.65f, -0.37f), (0.65f, -0.37f), (-0.65f, 0.37f), (0.65f, 0.37f) })
                Box(table, "Leg", new Vector3(x, 0.37f, z), new Vector3(0.08f, 0.74f, 0.08f), p.DarkWood, collider: false);
            Box(table, "Bowl", new Vector3(0.2f, 0.84f, 0.05f), new Vector3(0.3f, 0.09f, 0.3f), p.Trim, collider: false);

            // 선반: 왼쪽 벽 가운데쯤.
            var shelf = Group(furniture, "Shelf", new Vector3((-hw + 0.3f) * k, 0f, 1.0f * k), Quaternion.Euler(0f, 90f, 0f));
            Box(shelf, "Body", new Vector3(0f, 0.9f, 0f), new Vector3(1.4f, 1.8f, 0.4f), p.DarkWood);
            for (int i = 0; i < 3; i++)
            {
                float y = 0.35f + i * 0.55f;
                Box(shelf, "Board", new Vector3(0f, y, 0.03f), new Vector3(1.3f, 0.04f, 0.38f), p.Wood, collider: false);
                for (int b = 0; b < 4; b++)
                    Box(shelf, "Book", new Vector3(-0.45f + b * 0.28f + i * 0.05f, y + 0.17f, 0.05f), new Vector3(0.1f + (b % 2) * 0.04f, 0.3f - (b % 3) * 0.04f, 0.28f),
                        b % 2 == 0 ? p.Rug[(i + b) % p.Rug.Length] : p.Blanket[(i + b) % p.Blanket.Length], collider: false);
            }

            // 벽난로: 오른쪽 벽, 따뜻한 빛.
            var fire = Group(furniture, "Fireplace", new Vector3((hw - 0.45f) * k, 0f, 1.6f * k), Quaternion.Euler(0f, -90f, 0f));
            Box(fire, "Stone", new Vector3(0f, 0.65f, 0f), new Vector3(1.5f, 1.3f, 0.6f), p.Stone);
            Box(fire, "Opening", new Vector3(0f, 0.38f, 0.22f), new Vector3(0.8f, 0.6f, 0.2f), p.Void, collider: false);
            Box(fire, "Embers", new Vector3(0f, 0.14f, 0.24f), new Vector3(0.6f, 0.1f, 0.14f), p.Fire, collider: false);
            Box(fire, "Mantel", new Vector3(0f, 1.34f, 0.04f), new Vector3(1.7f, 0.08f, 0.7f), p.DarkWood, collider: false);
            Light(fire, "FireLight", new Vector3(0f, 0.5f, 0.7f), new Color(1f, 0.55f, 0.25f), 2.5f, 5f);

            // 팩 소품(원래 크기).
            Prefab(room, "Bench", new Vector3(2.2f, 0f, -2.1f), 0f);
            Prefab(room, "Crate", new Vector3(hw - 0.75f, 0f, -hd + 0.75f), 12f);
            Prefab(room, "Crate", new Vector3(hw - 1.85f, 0f, -hd + 0.7f), -8f);
            Prefab(room, "Flower Pot", new Vector3(doorX - DoorWidth * 0.5f - 0.9f, 0f, hd - 0.75f), 0f);
            Prefab(room, "Flower Pot", new Vector3(doorX + DoorWidth * 0.5f + 0.9f, 0f, hd - 0.75f), 0f);

            // 방 전체를 밝히는 따뜻한 등.
            Light(room, "RoomLight", new Vector3(0f, RoomHeight - 0.4f, 0f), new Color(1f, 0.86f, 0.68f), 3f, 11f);
        }

        // ───────────── 만들기 도우미 ─────────────

        private static Transform Group(Transform parent, string name, Vector3 localPos, Quaternion? rotation = null)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = rotation ?? Quaternion.identity;
            return t;
        }

        private static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material material, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            return go;
        }

        private static void Light(Transform parent, string name, Vector3 localPos, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        private static void Prefab(Transform room, string name, Vector3 localPos, float yaw)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceRoot}/Prefabs/{name}.prefab");
            if (asset == null)
            {
                Debug.LogWarning($"[VillageDemo] 실내 소품 프리팹이 없습니다: {name}");
                return;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, room);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        // ───────────── 머티리얼 ─────────────

        private static Palette EnsurePalette()
        {
            EnsureFolder(MaterialFolder);
            return new Palette
            {
                Floor = Mat("Floor", new Color(0.55f, 0.38f, 0.24f)),
                Wall = Mat("Wall", new Color(0.86f, 0.78f, 0.64f)),
                Trim = Mat("Trim", new Color(0.36f, 0.24f, 0.16f)),
                Wood = Mat("Wood", new Color(0.62f, 0.43f, 0.27f)),
                DarkWood = Mat("DarkWood", new Color(0.33f, 0.21f, 0.13f)),
                Linen = Mat("Linen", new Color(0.95f, 0.93f, 0.88f)),
                Stone = Mat("Stone", new Color(0.55f, 0.53f, 0.5f)),
                Window = Mat("Window", new Color(0.55f, 0.75f, 0.92f), emission: new Color(0.35f, 0.5f, 0.65f)),
                Void = Mat("Void", new Color(0.02f, 0.02f, 0.03f), smoothness: 0f),
                VoidUnlit = UnlitMat("VoidUnlit", new Color(0.015f, 0.015f, 0.02f)),
                Fire = Mat("Fire", new Color(1f, 0.5f, 0.15f), emission: new Color(2.5f, 0.9f, 0.2f)),
                Doormat = Mat("Doormat", new Color(0.58f, 0.29f, 0.17f)),
                Rug = RugColors.Select((c, i) => Mat($"Rug_{i}", c)).ToArray(),
                Blanket = BlanketColors.Select((c, i) => Mat($"Blanket_{i}", c)).ToArray(),
            };
        }

        private static Material UnlitMat(string name, Color color)
        {
            string path = $"{MaterialFolder}/M_Interior_{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>있으면 색만 맞추고, 없으면 URP Lit 으로 만든다.</summary>
        private static Material Mat(string name, Color color, Color? emission = null, float smoothness = 0.15f)
        {
            string path = $"{MaterialFolder}/M_Interior_{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.SetColor("_EmissionColor", emission.Value);
            }
            else material.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
