using System.Collections.Generic;
using System.IO;
using System.Linq;
using Demo.Pasture;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Demo.Editor
{
    /// <summary>
    /// 마을 북서쪽 집(house_3) 왼쪽, 가로 큰길 바로 위에 양 목장을 만든다: 울타리(마을 울타리 프리팹), 양·염소, 입구의 목장지기 '뭉게'(말 걸기), 대화창.
    /// 쓰는 에셋은 에셋스토어 것이라 git에 없다(없으면 안내하고 멈춘다):
    ///   - 양·염소: Assets/UrsaAnimation (LOW POLY CUBIC - Goat and Sheep Pack)
    ///   - 뭉게: Assets/Cozy_Sheep
    /// 동물용 애니메이터 컨트롤러는 LocalContent에 만든다(원본 클립을 참조하므로 같이 git에서 빠진다).
    /// 다시 실행하면 목장을 지우고 새로 만든다. 씬은 저장하지 않는다.
    /// </summary>
    internal static class VillagePasture
    {
        internal const string RootName = "[Pasture] 양 목장";
        internal static readonly Vector3 Center = new(5.5f, 0f, 40.5f);
        // 로컬 크기. 로컬 +X(입구 쪽)가 남쪽(큰길)을 보도록 Yaw만큼 돌린다 → 월드에선 가로 12m, 세로 10m.
        internal static readonly Vector2 Size = new(10f, 12f);
        internal const float Yaw = 90f;
        private const float GateWidth = 2.6f;
        private const float AnimalMargin = 1.2f;

        private const string UrsaRoot = "Assets/UrsaAnimation/LOW POLY CUBIC - Goat and Sheep Pack";
        private const string UrsaPrefabs = UrsaRoot + "/Prefabs_URP/";
        private const string UrsaClips = UrsaRoot + "/Animation/Goat&Sheep/";
        private const string CozyPrefab = "Assets/Cozy_Sheep/Sheep_Assets/Sheep_Prefab/SheepPrefab.prefab";
        private const string CozyController = "Assets/Cozy_Sheep/Sheep_Assets/Sheep Animator.controller";
        private const string FencePrefab = "Assets/LocalContent/Village/Prefabs/Fence.prefab";
        private const string ContentDir = "Assets/LocalContent/Village/Pasture";
        private const string AnimalControllerPath = ContentDir + "/PastureAnimal.controller";
        private const float NpcScale = 0.65f; // 2.4m → 1.55m, 플레이어 캐릭터와 비슷하게

        // 동물 배치(목장 중심 기준 x, z, yaw). 처음 자리만 정하고, 실행하면 알아서 돌아다닌다.
        private static readonly (string prefab, float x, float z, float yaw)[] Animals =
        {
            ("SK_Sheep_white", -2.5f, 1f, 40f),
            ("SK_Sheep_cream", 1.5f, -2f, 200f),
            ("SK_Sheep_white", 2.5f, 3f, 120f),
            ("SK_Sheep_dark", -1f, 4f, 300f),
            ("SK_Sheep_cream", -3f, -3.5f, 10f),
            ("SK_Goat_white", 0.5f, -4.5f, 80f),
        };

        [MenuItem("Tools/Demo/마을 양 목장 배치", priority = 15)]
        private static void PlaceMenu()
        {
            const string title = "마을 양 목장 배치";
            var missing = new[] { UrsaPrefabs, CozyPrefab, FencePrefab }
                .Where(p => !(AssetDatabase.IsValidFolder(p.TrimEnd('/')) || File.Exists(p))).ToList();
            if (missing.Count > 0)
            {
                EditorUtility.DisplayDialog(title, "필요한 에셋이 없습니다.\n" + string.Join("\n", missing)
                    + "\n\n에셋스토어에서 'Cozy Sheep', 'LOW POLY CUBIC - Goat and Sheep Pack'을 임포트하고, '마을 데모 맵 생성'을 먼저 실행하세요.", "확인");
                return;
            }
            if (!VillageDemoMenu.TryOpenDemoScene(title, out var scene)) return;

            int group = VillageUndo.Begin(title);
            var root = Build(scene, out string summary);
            VillageUndo.End(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            Debug.Log($"[VillageDemo] 양 목장 배치 완료(저장 안 함) — {summary}");
        }

        internal static GameObject Build(Scene scene, out string summary)
        {
            foreach (var old in scene.GetRootGameObjects().Where(r => r.name == RootName)) Undo.DestroyObjectImmediate(old);

            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, VillageUndo.Name);
            root.transform.position = new Vector3(Center.x, GroundY(Center), Center.z);
            root.transform.rotation = Quaternion.Euler(0f, Yaw, 0f);

            var area = root.AddComponent<PastureArea>();
            area.Configure(Size, AnimalMargin);

            int fences = BuildFence(root.transform);
            int animals = BuildAnimals(root.transform, area);
            var dialogue = BuildDialogue(root.transform, scene);
            BuildKeeper(root.transform, dialogue);

            summary = $"울타리 {fences}칸, 동물 {animals}마리, 목장지기 1명, 위치 {root.transform.position}";
            return root;
        }

        // ── 울타리: 네 변을 마을 울타리 프리팹으로 채운다. 로컬 +X 변(큰길 쪽) 가운데는 입구로 비운다 ──
        private static int BuildFence(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FencePrefab);
            var fenceRoot = new GameObject("Fence").transform;
            fenceRoot.SetParent(parent, false);

            float segment = MeasureLength(prefab, out bool alongX, out float centerOffset);
            var half = Size * 0.5f;
            int count = 0;
            // (시작, 끝) 로컬 좌표. 동쪽 변은 입구 양옆 두 토막.
            var edges = new List<(Vector2 a, Vector2 b)>
            {
                (new(-half.x, -half.y), new(half.x, -half.y)), // 남
                (new(-half.x, half.y), new(half.x, half.y)),   // 북
                (new(-half.x, -half.y), new(-half.x, half.y)), // 서
                (new(half.x, -half.y), new(half.x, -GateWidth * 0.5f)),
                (new(half.x, GateWidth * 0.5f), new(half.x, half.y)),
            };
            foreach (var (a, b) in edges)
            {
                float len = (b - a).magnitude;
                int n = Mathf.Max(1, Mathf.RoundToInt(len / segment));
                float scale = len / (n * segment); // 변 길이에 맞게 살짝 늘이거나 줄인다
                var dir = (b - a) / len;
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + (alongX ? -90f : 0f);
                for (int i = 0; i < n; i++)
                {
                    var mid = a + dir * (segment * scale * (i + 0.5f));
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
                    go.name = $"Fence {count + 1}";
                    go.transform.SetParent(fenceRoot, false);
                    var rot = Quaternion.Euler(0f, yaw, 0f);
                    var local = new Vector3(mid.x, 0f, mid.y) - rot * (alongX ? new Vector3(centerOffset, 0f, 0f) : new Vector3(0f, 0f, centerOffset)) * scale;
                    go.transform.localPosition = local;
                    go.transform.localRotation = rot;
                    var s = go.transform.localScale;
                    if (alongX) s.x *= scale; else s.z *= scale;
                    go.transform.localScale = s;
                    var world = go.transform.position;
                    world.y = GroundY(world);
                    go.transform.position = world;
                    count++;
                }
            }
            return count;
        }

        /// <summary>프리팹 한 칸 길이(긴 축). 피벗이 가운데가 아니면 그만큼 보정 값을 돌려준다.</summary>
        private static float MeasureLength(GameObject prefab, out bool alongX, out float centerOffset)
        {
            var renderers = prefab.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            var p = prefab.transform.position;
            alongX = b.size.x >= b.size.z;
            centerOffset = alongX ? b.center.x - p.x : b.center.z - p.z;
            return Mathf.Max(0.5f, alongX ? b.size.x : b.size.z);
        }

        // ── 동물 ──
        private static int BuildAnimals(Transform parent, PastureArea area)
        {
            var controller = EnsureAnimalController();
            var animalsRoot = new GameObject("Animals").transform;
            animalsRoot.SetParent(parent, false);
            int n = 0;
            foreach (var (name, x, z, yaw) in Animals)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(UrsaPrefabs + name + ".prefab");
                if (prefab == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
                go.transform.SetParent(animalsRoot, false);
                go.transform.localPosition = new Vector3(x, 0f, z);
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                var world = go.transform.position;
                world.y = GroundY(world);
                go.transform.position = world;

                // 팩의 예제 스크립트는 옛 입력(UnityEngine.Input)을 써서, 이 프로젝트(Input System 전용)에선 매 프레임 오류가 난다.
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb != null && mb.GetType().Name == "AnimationController") Object.DestroyImmediate(mb);

                var animator = go.GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    animator.runtimeAnimatorController = controller;
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                }
                go.AddComponent<PastureAnimal>().Configure(area, animator);
                n++;
            }
            return n;
        }

        /// <summary>Idle·Graze·Walk·Trot 네 상태짜리 컨트롤러. 전환은 코드(CrossFade)가 한다.</summary>
        private static AnimatorController EnsureAnimalController()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimalControllerPath);
            if (existing != null) return existing;
            if (!AssetDatabase.IsValidFolder(ContentDir)) AssetDatabase.CreateFolder("Assets/LocalContent/Village", "Pasture");
            var c = AnimatorController.CreateAnimatorControllerAtPath(AnimalControllerPath);
            var sm = c.layers[0].stateMachine;
            var idle = AddState(sm, "Idle", "GoatSheep_Idle.fbx", "GoatSheep_idle");
            AddState(sm, "Graze", "GoatSheep_Eating.fbx", "GoatSheep_eating");
            AddState(sm, "Walk", "GoatSheep_Walk_Forward.fbx", "GoatSheep_walk_forward");
            AddState(sm, "Trot", "GoatSheep_Trot_Forward.fbx", "GoatSheep_trot_forward");
            sm.defaultState = idle;
            AssetDatabase.SaveAssets();
            return c;
        }

        private static AnimatorState AddState(AnimatorStateMachine sm, string state, string file, string clipName)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(UrsaClips + file).OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == clipName);
            if (clip == null) Debug.LogWarning($"[VillagePasture] 클립 없음: {file} / {clipName}");
            var s = sm.AddState(state);
            s.motion = clip;
            return s;
        }

        // ── 대화창: 꾸미기 화면과 같은 GameMenu 레이어라 같은 PanelSettings를 쓴다 ──
        internal static NpcDialogueView BuildDialogue(Transform parent, Scene scene)
        {
            var go = new GameObject("NpcDialogue");
            go.transform.SetParent(parent, false);
            var doc = go.AddComponent<UIDocument>();
            var dress = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AvatarDress.UI.DressCustomizeScreen>(true)).FirstOrDefault();
            var dressDoc = dress != null ? dress.GetComponent<UIDocument>() : null;
            doc.panelSettings = dressDoc != null && dressDoc.panelSettings != null
                ? dressDoc.panelSettings
                : VillageSceneServices.EnsurePauseMenuPanelSettings();
            return go.AddComponent<NpcDialogueView>();
        }

        // ── 목장지기 뭉게: 입구 바로 바깥, 큰길 쪽을 보고 선다 ──
        private static void BuildKeeper(Transform parent, NpcDialogueView dialogue)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CozyPrefab);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
            go.name = "NPC 뭉게";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(Size.x * 0.5f + 1.2f, 0f, GateWidth * 0.5f + 0.9f);
            go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            go.transform.localScale = Vector3.one * NpcScale;
            var world = go.transform.position;
            world.y = GroundY(world);
            go.transform.position = world;

            var animator = go.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(CozyController);
                animator.applyRootMotion = false;
            }
            // 플레이어가 뚫고 지나가지 않게.
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.15f, 0f);
            col.radius = 0.55f;
            col.height = 2.3f;

            go.AddComponent<NpcTalker>().Configure("뭉게", dialogue);
        }

        private static float GroundY(Vector3 p)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, 50f, p.z), Vector3.down, 100f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<PastureArea>() != null) continue;
                if (h.point.y < 5f && h.point.y > best) best = h.point.y;
            }
            return float.IsNegativeInfinity(best) ? 0f : best;
        }
    }
}
