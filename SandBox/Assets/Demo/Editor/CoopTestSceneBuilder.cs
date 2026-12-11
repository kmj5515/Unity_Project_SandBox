using System.Linq;
using Audio;
using Audio.Wwise.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Demo.Editor
{
    /// <summary>
    /// 같이 하기 시험 씬(Assets/Scenes/CoopTest.unity)을 만든다. 마을(라이선스 에셋) 없이 이 PC에서 2~4명 같이 하기를 시험한다.
    ///   바닥(160m)과 상자·경사로·계단(크기 가늠용), 해(Directional Light), 캡슐 플레이어(CharacterController + PlayerMover),
    ///   쿼터뷰 카메라, 날씨(진행자·연출·관리자 F2), UI 스택·Esc 메뉴·성능 HUD, Wwise 부트스트랩.
    ///   UI·날씨는 마을 데모와 같은 도우미(<see cref="VillageSceneServices"/>)로 둔다. 저장 담당(GameSaveController)은 플레이할 때 저절로 생긴다.
    /// 혼자 하기로도 그대로 돈다. 빌드 설정에 없으면 맨 뒤에 넣는다(기존 순서 유지). 다시 실행하면 씬을 새로 만든다.
    /// 일괄 실행: -executeMethod Demo.Editor.CoopTestSceneBuilder.Build
    /// 시험: SandBox.exe -coopHost -gameScene CoopTest / SandBox.exe -coopJoin 127.0.0.1
    /// </summary>
    public static class CoopTestSceneBuilder
    {
        public const string SceneName = "CoopTest";
        public const string ScenePath = "Assets/Scenes/" + SceneName + ".unity";
        private const string MaterialFolder = "Assets/Demo/CoopTest";

        /// <summary>시작 시간 속도(1분/초). 같이 할 때 시간이 맞는지 눈으로 볼 수 있게 흐르게 둔다.</summary>
        public const float HoursPerSecond = 1f / 60f;

        [MenuItem("Tools/Demo/같이 하기 시험 씬 만들기")]
        private static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorSceneManager.OpenScene(ScenePath);
        }

        public static void Build()
        {
            VillageDemoConfig.EnsureFolder("Assets/Scenes");
            VillageDemoConfig.EnsureFolder(MaterialFolder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var camera = roots.Select(r => r.GetComponent<Camera>()).First(c => c != null);
            camera.farClipPlane = 400f;
            foreach (var light in roots.Select(r => r.GetComponent<Light>()).Where(l => l != null))
            {
                light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                light.shadows = LightShadows.Soft;
            }

            var ground = MakeMaterial("Ground", new Color(0.42f, 0.55f, 0.36f));
            var block = MakeMaterial("Block", new Color(0.78f, 0.62f, 0.45f));
            var accent = MakeMaterial("Accent", new Color(0.35f, 0.5f, 0.75f));
            var playerMaterial = MakeMaterial("Player", new Color(0.95f, 0.85f, 0.55f));
            CreateGround(ground);
            CreateProps(block, accent);
            var player = CreatePlayer(playerMaterial);

            var follow = camera.gameObject.AddComponent<QuarterViewCamera>();
            var followSo = new SerializedObject(follow);
            followSo.FindProperty("target").objectReferenceValue = player.transform;
            followSo.ApplyModifiedPropertiesWithoutUndo();
            follow.Snap();

            // Wwise: 타이틀과 같은 레지스트리(커밋되는 위치)를 쓴다.
            var registry = WwiseSceneSetup.EnsureRegistry(TitleSceneBuilder.RegistryPath);
            WwiseSceneSetup.EnsureWwiseGlobal(scene);
            WwiseSceneSetup.EnsureBootstrap(scene, registry);
            WwiseSceneSetup.EnsureListener(camera.gameObject);

            // 날씨·Esc 메뉴·UI 스택·성능 HUD: 마을 데모와 같은 구성.
            VillageSceneServices.EnsureWeather(scene, camera);
            VillageSceneServices.EnsurePauseMenu(scene);
            VillageSceneServices.EnsureUIStack(scene);
            VillageSceneServices.EnsureDiagnostics(scene);
            ConfigureWeather(scene);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CoopTest] 같이 하기 시험 씬을 만들었습니다: {ScenePath} (빌드 설정에 포함)");
        }

        // ───── 바닥·소품 ─────

        private static void CreateGround(Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane); // 10m × scale, MeshCollider 포함
            go.name = "Ground";
            go.transform.localScale = new Vector3(16f, 1f, 16f);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<FootstepSurface>().SetSurface(VillageDemoConfig.GrassSurface);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        private static void CreateProps(Material block, Material accent)
        {
            var root = new GameObject("Props");

            // 크기 가늠용 상자(1m·2m·3m)
            Box(root, "Box 1m", new Vector3(6f, 0.5f, 6f), Vector3.one, block);
            Box(root, "Box 2m", new Vector3(9f, 1f, 4f), Vector3.one * 2f, block);
            Box(root, "Box 3m", new Vector3(-8f, 1.5f, 8f), Vector3.one * 3f, accent);
            Box(root, "Wall", new Vector3(0f, 1f, 18f), new Vector3(14f, 2f, 0.5f), block);

            // 경사로(약 15도)와 그 위 단
            var ramp = Box(root, "Ramp", new Vector3(-10f, 0.9f, -6f), new Vector3(3f, 0.3f, 7f), accent);
            ramp.transform.rotation = Quaternion.Euler(-15f, 0f, 0f);
            Box(root, "Ramp Top", new Vector3(-10f, 0.9f, -0.9f), new Vector3(3f, 1.8f, 3.4f), block);

            // 계단(단 높이 0.25m)
            for (int i = 0; i < 6; i++)
            {
                float h = 0.25f * (i + 1);
                Box(root, $"Step {i + 1}", new Vector3(10f, h * 0.5f, -6f - i * 0.5f), new Vector3(3f, h, 0.5f), i % 2 == 0 ? block : accent);
            }
        }

        private static GameObject Box(GameObject parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        // ───── 플레이어 ─────

        /// <summary>마을 플레이어와 같은 뼈대(이름 Player, CharacterController + PlayerMover, visual 자식)에 모델만 캡슐이다.</summary>
        private static GameObject CreatePlayer(Material material)
        {
            const float height = 1.8f;
            var player = new GameObject(VillageDemoConfig.PlayerName);
            player.transform.position = new Vector3(0f, 0.05f, 0f);

            var controller = player.AddComponent<CharacterController>();
            controller.height = height;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, height * 0.5f + controller.skinWidth, 0f);
            controller.stepOffset = 0.35f;

            var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            visual.name = "Visual (Capsule)";
            visual.transform.SetParent(player.transform, false);
            visual.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            visual.transform.localScale = new Vector3(0.7f, height * 0.5f, 0.7f);
            visual.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.DestroyImmediate(visual.GetComponent<Collider>());

            // 앞쪽 표시(어느 쪽을 보는지)
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Nose";
            nose.transform.SetParent(visual.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0.35f, 0.5f);
            nose.transform.localScale = new Vector3(0.3f, 0.12f, 0.3f);
            nose.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.DestroyImmediate(nose.GetComponent<Collider>());

            var mover = player.AddComponent<PlayerMover>();
            var so = new SerializedObject(mover);
            so.FindProperty("visual").objectReferenceValue = visual.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            return player;
        }

        // ───── 날씨·재질·빌드 설정 ─────

        private static void ConfigureWeather(Scene scene)
        {
            var director = scene.GetRootGameObjects().Select(r => r.GetComponent<Weather.WeatherDirector>()).FirstOrDefault(d => d != null);
            if (director == null) return;
            var so = new SerializedObject(director);
            so.FindProperty("hoursPerSecond").floatValue = HoursPerSecond;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Material MakeMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            else material.color = color;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void AddToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Any(s => s.path == path)) return;
            EditorBuildSettings.scenes = scenes.Append(new EditorBuildSettingsScene(path, true)).ToArray();
        }
    }
}
