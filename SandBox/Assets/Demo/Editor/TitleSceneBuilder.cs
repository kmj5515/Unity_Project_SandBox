using System.Collections.Generic;
using System.Linq;
using Audio.Wwise.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Demo.Editor
{
    /// <summary>
    /// 타이틀 씬(Assets/Scenes/Title.unity)을 만들고 빌드 설정 맨 앞에 둔다. 다시 실행하면 씬을 새로 만든다.
    /// 일괄 실행: -executeMethod Demo.Editor.TitleSceneBuilder.Build
    /// </summary>
    public static class TitleSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Title.unity";
        private const string UxmlPath = "Assets/Demo/UI/Title.uxml";
        internal const string AudioFolder = "Assets/Demo/Audio";
        internal const string RegistryPath = AudioFolder + "/WwiseBankRegistry.asset";

        [MenuItem("Tools/Demo/타이틀 씬 만들기")]
        private static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorSceneManager.OpenScene(ScenePath);
        }

        public static void Build()
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            if (uxml == null)
            {
                Debug.LogError($"[Title] UXML이 없습니다: {UxmlPath}");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(12, 14, 20, 255);
            camera.cullingMask = 0;

            var menuGo = new GameObject("TitleMenu");
            var doc = menuGo.AddComponent<UIDocument>();
            doc.panelSettings = VillageSceneServices.EnsurePauseMenuPanelSettings();
            doc.visualTreeAsset = uxml;
            menuGo.AddComponent<TitleMenu>();
            menuGo.AddComponent<UiSounds>();

            // Wwise: 배경 환경음·메뉴 효과음·볼륨 미리 듣기용. 레지스트리는 커밋되는 위치에 둔다(마을 데모 것은 gitignore 폴더).
            if (!AssetDatabase.IsValidFolder(AudioFolder)) AssetDatabase.CreateFolder("Assets/Demo", "Audio");
            var registry = WwiseSceneSetup.EnsureRegistry(RegistryPath);
            WwiseSceneSetup.EnsureWwiseGlobal(scene);
            WwiseSceneSetup.EnsureBootstrap(scene, registry);
            WwiseSceneSetup.EnsureListener(cameraGo);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettingsFirst(ScenePath);
            Debug.Log($"[Title] 타이틀 씬을 만들었습니다: {ScenePath} (빌드 설정 맨 앞)");
        }

        private static void AddToBuildSettingsFirst(string path)
        {
            var scenes = new List<EditorBuildSettingsScene> { new(path, true) };
            scenes.AddRange(EditorBuildSettings.scenes.Where(s => s.path != path));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
