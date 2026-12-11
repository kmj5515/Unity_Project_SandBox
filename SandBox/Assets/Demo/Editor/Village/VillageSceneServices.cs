using System.Linq;
using Audio;
using Audio.Wwise.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Demo.Editor.VillageDemoConfig;

namespace Demo.Editor
{
    /// <summary>데모 씬의 오디오(Wwise·존 리스너·발소리)와 씬 단위 서비스(날씨, Esc 메뉴).</summary>
    internal static class VillageSceneServices
    {
        private const string BankRegistryPath = Root + "/Demo/WwiseBankRegistry.asset";

        /// <summary>
        /// Wwise 오브젝트(WwiseGlobal·부트스트랩·리스너)와 플레이어 소리(존 리스너·발소리), 바닥 재질을 둔다.
        /// 이미 있는 것은 그대로 둔다. 뱅크 레지스트리는 매번 다시 수집한다.
        /// 씬 변경은 Undo 에 남는다. Wwise 설정 코드(패키지)는 Undo 를 쓰지 않으므로 새로 생긴 것만 등록한다.
        /// </summary>
        internal static string SetupAudio(Scene scene)
        {
            var registry = WwiseSceneSetup.EnsureRegistry(BankRegistryPath);
            var camera = scene.GetRootGameObjects().Select(r => r.GetComponent<Camera>()).FirstOrDefault(c => c != null && c.CompareTag("MainCamera"));
            VillageUndo.TrackCreated(scene, () =>
            {
                WwiseSceneSetup.EnsureWwiseGlobal(scene);
                WwiseSceneSetup.EnsureBootstrap(scene, registry);
                if (camera != null) WwiseSceneSetup.EnsureListener(camera.gameObject);
            });

            var roots = scene.GetRootGameObjects();

            var player = roots.FirstOrDefault(r => r.name == PlayerName && r.GetComponent<PlayerMover>() != null);
            if (player != null)
            {
                // 존 앰비언스·리버브와 발소리를 같은 오브젝트에서 내야 리버브가 발소리에 걸린다.
                VillageUndo.Ensure<AudioZoneListener>(player);
                var footsteps = VillageUndo.Ensure<FootstepAudio>(player);
                foreach (var events in player.GetComponentsInChildren<FootstepEvents>(true))
                {
                    if (events.Sound == footsteps) continue;
                    Undo.RecordObject(events, VillageUndo.Name);
                    events.Sound = footsteps;
                }
            }

            foreach (var root in roots)
            {
                if (root.name == "Ground" && !root.TryGetComponent<FootstepSurface>(out _))
                    Undo.AddComponent<FootstepSurface>(root).SetSurface(GrassSurface);
                if (root.name == RoadBedName && !root.TryGetComponent<FootstepSurface>(out _))
                {
                    var collider = VillageUndo.Ensure<MeshCollider>(root);
                    Undo.RecordObject(collider, VillageUndo.Name);
                    collider.sharedMesh = root.GetComponent<MeshFilter>().sharedMesh;
                    Undo.AddComponent<FootstepSurface>(root).SetSurface(DirtSurface);
                }
            }

            bool weather = EnsureWeather(scene, camera);
            bool pauseMenu = EnsurePauseMenu(scene);
            bool uiStack = EnsureUIStack(scene);
            bool diagnostics = EnsureDiagnostics(scene);

            return $"뱅크 {registry.Banks.Count}개, 리스너 {(camera != null ? "카메라" : "없음")}, 플레이어 {(player != null ? "존·발소리" : "없음")}" +
                   $", 날씨 {(weather ? "새로 둠" : "있음")}, Esc 메뉴 {(pauseMenu ? "새로 둠" : "있음")}, UI 스택 {(uiStack ? "새로 둠" : "있음")}, 성능 HUD(F9) {(diagnostics ? "새로 둠" : "있음")}";
        }

        // ───────────── UI 스택 ─────────────

        private const string UIStackName = "UI";

        /// <summary>
        /// UI 스택 라우터(레이어: Game·GameMenu·Menu·Modal), 뒤로가기 입력(Esc·패드 B), 데모 연결(Esc → 일시정지 메뉴, 일시정지 → GamePause)을 둔다.
        /// 일시정지 메뉴와 꾸미기 화면은 플레이할 때 열리면서 레이어 아래로 옮겨진다.
        /// 라우터 오브젝트에는 UIDocument를 두지 않는다(옮겨진 화면이 그 문서의 자식 문서가 된다). 새로 두었으면 true.
        /// </summary>
        internal static bool EnsureUIStack(Scene scene)
        {
            var go = scene.GetRootGameObjects().FirstOrDefault(r => r.TryGetComponent<UIStack.UIRouter>(out _));
            bool created = go == null;
            if (created)
            {
                go = new GameObject(UIStackName);
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, VillageUndo.Name);
            }

            VillageUndo.Ensure<UIStack.UIRouter>(go);
            VillageUndo.Ensure<UIStack.UIBackInput>(go);
            VillageUndo.Ensure<DemoUIRouting>(go);
            return created;
        }

        // ───────────── 성능 HUD와 게임 진단 탭 ─────────────

        private const string DiagnosticsName = "Diagnostics";
        private const string DiagnosticsPanelSettingsPath = "Assets/Demo/UI/DiagnosticsPanelSettings.asset";

        /// <summary>
        /// 성능 HUD(F9)와 그 "게임" 탭(에셋 로더·오디오·UI 스택 진단)을 둔다. UI 스택 바깥의 별도 문서로,
        /// 모든 화면(Esc 메뉴 1000)보다 위에 그린다. 예전 F3 오버레이가 있던 오브젝트도 그대로 찾아 쓴다
        /// (컴포넌트 스크립트의 GUID를 유지해서 F3 시절 컴포넌트가 GameDiagnosticsPanel로 이어진다).
        /// 뱅크 관리자는 부트스트랩이 IAudioClient로 넘겨주므로 연결할 것은 없다. 새로 두었으면 true.
        /// </summary>
        internal static bool EnsureDiagnostics(Scene scene)
        {
            var go = scene.GetRootGameObjects().FirstOrDefault(r =>
                r.TryGetComponent<PerfHud.PerfHudController>(out _) || r.TryGetComponent<Diagnostics.GameDiagnosticsPanel>(out _));
            bool created = go == null;
            if (created)
            {
                go = new GameObject(DiagnosticsName);
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, VillageUndo.Name);
            }

            var doc = VillageUndo.Ensure<UnityEngine.UIElements.UIDocument>(go);
            VillageUndo.Ensure<PerfHud.PerfHudController>(go);
            VillageUndo.Ensure<Diagnostics.GameDiagnosticsPanel>(go);
            Undo.RecordObject(doc, VillageUndo.Name);
            doc.panelSettings = EnsureDiagnosticsPanelSettings();
            return created;
        }

        private static UnityEngine.UIElements.PanelSettings EnsureDiagnosticsPanelSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(DiagnosticsPanelSettingsPath);
            if (settings != null) return settings;

            settings = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(WeatherThemePath);
            settings.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.sortingOrder = 5000;
            AssetDatabase.CreateAsset(settings, DiagnosticsPanelSettingsPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        // ───────────── Esc 메뉴 ─────────────

        private const string PauseMenuName = "PauseMenu";
        private const string PauseMenuUxmlPath = "Assets/Demo/UI/PauseMenu.uxml";
        private const string PauseMenuPanelSettingsPath = "Assets/Demo/UI/PauseMenuPanelSettings.asset";

        /// <summary>
        /// Esc 일시 정지 메뉴(볼륨 조절 포함)를 둔다. 오디오 서비스는 부트스트랩이 IAudioClient로 넘겨주므로 연결할 것은 없다.
        /// 이미 있으면 빠진 컴포넌트와 UXML·패널 설정만 채운다. 새로 두었으면 true.
        /// </summary>
        internal static bool EnsurePauseMenu(Scene scene)
        {
            var go = scene.GetRootGameObjects().FirstOrDefault(r => r.TryGetComponent<PauseMenu>(out _));
            bool created = go == null;
            if (created)
            {
                go = new GameObject(PauseMenuName);
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, VillageUndo.Name);
            }

            var doc = VillageUndo.Ensure<UnityEngine.UIElements.UIDocument>(go);
            VillageUndo.Ensure<PauseMenu>(go);
            VillageUndo.Ensure<UiSounds>(go);
            var panelSettings = EnsurePauseMenuPanelSettings();
            Undo.RecordObject(doc, VillageUndo.Name);
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(PauseMenuUxmlPath);
            if (doc.visualTreeAsset == null) Debug.LogError($"[Demo] Esc 메뉴 UXML이 없습니다: {PauseMenuUxmlPath}");
            return created;
        }

        /// <summary>Esc 메뉴용 패널 설정. 꾸미기(0)·날씨 관리자(100) 화면보다 위에 그려 뒤를 가린다. 없을 때만 만든다.</summary>
        internal static UnityEngine.UIElements.PanelSettings EnsurePauseMenuPanelSettings()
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

        // ───────────── 날씨 ─────────────

        private const string WeatherName = "Weather";
        private const string WeatherScreenUxmlPath = "Assets/Weather/UI/WeatherAdminScreen.uxml";
        private const string WeatherThemePath = "Assets/Weather/UI/WeatherRuntimeTheme.tss";
        private const string WeatherPanelSettingsPath = "Assets/Weather/UI/WeatherPanelSettings.asset";

        /// <summary>
        /// 날씨 진행자·화면 연출·관리자 모드(F2)를 한 오브젝트에 둔다. 이미 있으면 빠진 컴포넌트만 채운다.
        /// 해는 씬의 Directional Light, 비·눈은 메인 카메라를 따라간다. 새로 두었으면 true.
        /// </summary>
        internal static bool EnsureWeather(Scene scene, Camera camera)
        {
            var roots = scene.GetRootGameObjects();
            var go = roots.FirstOrDefault(r => r.TryGetComponent<Weather.WeatherDirector>(out _));
            bool created = go == null;
            if (created)
            {
                go = new GameObject(WeatherName);
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, VillageUndo.Name);
            }

            VillageUndo.Ensure<Weather.WeatherDirector>(go);
            var visuals = VillageUndo.Ensure<Weather.WeatherVisuals>(go);
            var doc = VillageUndo.Ensure<UnityEngine.UIElements.UIDocument>(go);
            VillageUndo.Ensure<Weather.WeatherAdminPanel>(go);
            var panelSettings = EnsureWeatherPanelSettings();
            Undo.RecordObject(doc, VillageUndo.Name);
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(WeatherScreenUxmlPath);
            if (doc.visualTreeAsset == null) Debug.LogError($"[Demo] 날씨 관리자 화면 UXML이 없습니다: {WeatherScreenUxmlPath}");

            var sun = roots.SelectMany(r => r.GetComponentsInChildren<Light>(true)).FirstOrDefault(l => l.type == LightType.Directional);
            Undo.RecordObject(visuals, VillageUndo.Name);
            visuals.Configure(sun, camera != null ? camera.transform : null);
            return created;
        }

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
    }
}
