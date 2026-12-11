using System.IO;
using System.Linq;
using MapTool.Core;
using MapTool.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Demo.Editor.VillageDemoConfig;
using Object = UnityEngine.Object;

namespace Demo.Editor
{
    /// <summary>데모 씬의 플레이어(아바타·이동·옷·걷기 애니메이션)와 추적 카메라.</summary>
    internal static class VillagePlayerSetup
    {
        internal const string AvatarPrefabPath = "Assets/LocalContent/Chibi/Avatar/PFB_Avatar_Chibi.prefab";
        internal const string DressSettingsPath = "Assets/LocalContent/Chibi/Demo/DressDemoSettings_Chibi.asset";

        /// <summary>씬에 스폰 지점도, 기존 플레이어도 없을 때 둘 자리(마을 입구 근처).</summary>
        private static readonly Vector3 FallbackPlayerPosition = new(31.5f, 0.2f, 14f);

        /// <summary>데모 맵의 스폰 지점을 씬의 맵 루트 아래에 맞춘다. 맵에 스폰이 없으면 데모 스폰을 먼저 넣는다.</summary>
        internal static void SyncSpawns(Scene scene)
        {
            var map = AssetDatabase.LoadAssetAtPath<MapAsset>(MapPath);
            if (map == null) return;
            var mapRoot = MapSceneView.FindRoot(scene, map.name);
            if (mapRoot == null) return;

            int added = VillageMapBuilder.EnsureDemoSpawns(map);
            if (added > 0) Debug.Log($"[VillageDemo] 스폰이 없던 맵에 데모 스폰 {added}개를 추가했습니다.");
            var service = new PlacementService(map.Data, EditorObjectCatalog.LoadAll());
            using var spawns = new SpawnSceneSync(service, mapRoot);
            spawns.Sync();
        }

        /// <summary>
        /// 플레이어와 추적 카메라를 둔다. 플레이어가 이미 있으면 지우지 않고 빠진 컴포넌트·참조만 채운 뒤 기본 스폰으로 옮긴다
        /// (손본 컨트롤러 크기·옷·애니메이터 설정은 그대로). 스폰이 없으면 기존 자리를 그대로 쓴다. 변경은 Undo 에 남는다.
        /// </summary>
        internal static GameObject PlacePlayer(Scene scene, out bool created)
        {
            var player = scene.GetRootGameObjects()
                .FirstOrDefault(r => r.name == PlayerName && r.TryGetComponent<PlayerMover>(out _));
            created = player == null;
            if (created)
            {
                player = new GameObject(PlayerName);
                SceneManager.MoveGameObjectToScene(player, scene);
                player.transform.SetPositionAndRotation(FallbackPlayerPosition, Quaternion.identity);
                Undo.RegisterCreatedObjectUndo(player, VillageUndo.Name);
            }

            // 편집 중에도 플레이 시작 자리와 같아 보이도록 기본 스폰에 세운다(플레이 시엔 PlayerSpawner 가 다시 옮긴다).
            var spawn = MapTool.SpawnPoint.PickDefault(scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<MapTool.SpawnPoint>()));
            if (spawn != null)
            {
                Undo.RecordObject(player.transform, VillageUndo.Name);
                player.transform.SetPositionAndRotation(spawn.transform.position, spawn.transform.rotation);
            }
            VillageUndo.Ensure<MapTool.PlayerSpawner>(player);

            // 모델: PlayerMover 가 가리키는 것, 없으면 렌더러가 있는 첫 자식, 그래도 없으면 새로 만든다.
            player.TryGetComponent<PlayerMover>(out var mover);
            var visual = mover != null ? new SerializedObject(mover).FindProperty("visual").objectReferenceValue as Transform : null;
            if (visual == null)
                visual = player.transform.Cast<Transform>().FirstOrDefault(c => c.GetComponentInChildren<Renderer>(true) != null);
            bool newVisual = visual == null;
            if (newVisual)
            {
                visual = CreateVisual(player.transform);
                Undo.RegisterCreatedObjectUndo(visual.gameObject, VillageUndo.Name);
            }

            if (!player.TryGetComponent<CharacterController>(out var controller))
            {
                float height = MeasureHeight(visual, 1.2f);
                controller = Undo.AddComponent<CharacterController>(player);
                controller.height = height;
                controller.radius = Mathf.Clamp(height * 0.25f, 0.2f, 0.5f);
                controller.center = new Vector3(0f, height * 0.5f + controller.skinWidth, 0f);
                controller.stepOffset = Mathf.Min(0.35f, height * 0.3f);
            }

            if (mover == null) mover = Undo.AddComponent<PlayerMover>(player);
            var moverSo = new SerializedObject(mover);
            var visualProperty = moverSo.FindProperty("visual");
            if (visualProperty.objectReferenceValue == null)
            {
                visualProperty.objectReferenceValue = visual;
                moverSo.ApplyModifiedProperties();
            }

            // 기본 옷. 아바타일 때만 (캡슐은 입힐 데가 없다). 옷은 플레이할 때 Addressables 로 입는다. 비어 있는 참조만 채운다.
            var dress = visual.GetComponentInChildren<AvatarDress.DressController>();
            if (dress != null)
            {
                var outfit = VillageUndo.Ensure<PlayerOutfit>(player);
                var outfitSo = new SerializedObject(outfit);
                var settings = outfitSo.FindProperty("settings");
                if (settings.objectReferenceValue == null)
                    settings.objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(DressSettingsPath);
                var avatar = outfitSo.FindProperty("avatar");
                if (avatar.objectReferenceValue == null) avatar.objectReferenceValue = dress;
                // 옷 갈아입기 화면(오른쪽 아래 버튼 + C 키). 씬에 이미 있으면 그걸 쓴다.
                var screen = outfitSo.FindProperty("customizeScreen");
                if (screen.objectReferenceValue == null)
                    screen.objectReferenceValue = VillageUndo.TrackCreated(scene,
                        () => global::AvatarDress.Editor.Chibi.ChibiContentGenerator.AddCustomizeScreen(scene));
                outfitSo.ApplyModifiedProperties();
                // 꾸미기 화면을 UI 스택의 GameMenu 레이어 화면으로 잇는다(Esc는 스택이 이 화면에만 준다).
                if (screen.objectReferenceValue is Component screenComponent)
                    VillageUndo.Ensure<DressScreenView>(screenComponent.gameObject);
                if (settings.objectReferenceValue == null)
                    Debug.LogWarning($"[VillageDemo] 옷 설정이 없어 맨몸으로 시작합니다: {DressSettingsPath}\n메뉴 Tools/AvatarDress/Chibi 콘텐츠 생성 을 먼저 실행하세요.");
            }

            // 걷기 애니메이션. 사람형 아바타이고 Starter Assets 클립이 있을 때만. 없으면 PlayerMover 의 흔들기 연출이 대신한다.
            // 기존 모델은 컨트롤러가 비어 있을 때만 넣는다(다른 컨트롤러로 바꿨을 수 있다).
            var animator = visual.GetComponentInChildren<Animator>();
            if (animator != null && animator.avatar != null && animator.avatar.isHuman)
            {
                var locomotion = EnsureLocomotionController();
                if (locomotion != null && (newVisual || animator.runtimeAnimatorController == null))
                {
                    Undo.RecordObject(animator, VillageUndo.Name);
                    animator.runtimeAnimatorController = locomotion;
                    animator.applyRootMotion = false; // 이동은 CharacterController 가 한다
                }
                if (locomotion != null && animator.runtimeAnimatorController == locomotion)
                    VillageUndo.Ensure<FootstepEvents>(animator.gameObject);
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
                Undo.RegisterCreatedObjectUndo(go, VillageUndo.Name);
            }
            var follow = VillageUndo.Ensure<QuarterViewCamera>(camera.gameObject);
            var followSo = new SerializedObject(follow);
            followSo.FindProperty("target").objectReferenceValue = player.transform;
            followSo.ApplyModifiedProperties();
            Undo.RecordObject(camera.transform, VillageUndo.Name);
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
        internal static RuntimeAnimatorController EnsureLocomotionController()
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

        internal static float MeasureHeight(Transform visual, float fallback)
        {
            var renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return fallback;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            float height = bounds.max.y - visual.parent.position.y;
            return height > 0.3f ? height : fallback;
        }
    }
}
