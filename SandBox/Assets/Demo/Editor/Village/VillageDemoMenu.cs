using System.IO;
using MapTool.Core;
using MapTool.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Demo.Editor.VillageDemoConfig;

namespace Demo.Editor
{
    /// <summary>
    /// Low Poly Fantasy Village 에셋으로 통합 데모용 마을 맵을 만드는 메뉴. 실제 작업은 단계별 클래스가 한다.
    /// 1) 래퍼 프리팹 + 맵툴 정의 — <see cref="VillageDefinitionBuilder"/>
    /// 2) 존 오디오 프로필, 3) 맵 에셋(맵툴 커맨드로만 채움) — <see cref="VillageMapBuilder"/>
    /// 4) 데모 씬 — <see cref="VillageSceneBuilder"/>
    ///    (맵 밖 꾸밈 <see cref="VillageDecor"/>, 플레이어 <see cref="VillagePlayerSetup"/>, 오디오·UI <see cref="VillageSceneServices"/>)
    /// 이미 있는 에셋은 건너뛴다. 아티스트가 고친 맵·씬을 덮어쓰지 않으며, 다시 만들려면 해당 에셋을 지우고 실행한다.
    /// </summary>
    internal static class VillageDemoMenu
    {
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
                VillageDefinitionBuilder.FixPaletteMaterial();

                EditorUtility.DisplayProgressBar("마을 데모 맵 생성", "오브젝트 정의", 0.1f);
                int definitions = VillageDefinitionBuilder.GenerateDefinitions();

                EditorUtility.DisplayProgressBar("마을 데모 맵 생성", "오디오 프로필", 0.4f);
                var profiles = VillageMapBuilder.GenerateProfiles();

                EditorUtility.DisplayProgressBar("마을 데모 맵 생성", "맵 배치", 0.6f);
                var map = VillageMapBuilder.GenerateMap(profiles, out string mapReport);

                EditorUtility.DisplayProgressBar("마을 데모 맵 생성", "데모 씬", 0.85f);
                string mapPath = AssetDatabase.GetAssetPath(map);
                string scenePath = VillageSceneBuilder.GenerateScene(mapPath, out bool sceneCreated);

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

        // 아래 고치기 메뉴는 씬을 저장하지 않는다. 메뉴 하나가 Undo 한 번(Ctrl+Z)으로 되돌아가고, 저장은 사용자가 한다.
        // 맵 에셋의 스폰·래퍼 프리팹·메시 같은 에셋 파일 변경은 Undo 대상이 아니다.

        /// <summary>
        /// 이미 만든 데모 씬에 플레이어와 추적 카메라를 넣거나 고친다.
        /// 맵의 스폰 지점을 씬에 맞춘 뒤(없으면 데모 스폰 추가) 플레이어를 기본 스폰에 세운다.
        /// 기존 플레이어는 지우지 않고 빠진 컴포넌트·참조만 채운다. 스폰이 없으면 기존 자리를 그대로 쓴다.
        /// </summary>
        [MenuItem("Tools/Demo/마을 데모 플레이어 배치", priority = 11)]
        private static void PlacePlayerMenu()
        {
            const string title = "마을 데모 플레이어 배치";
            if (!TryOpenDemoScene(title, out var scene)) return;

            int group = VillageUndo.Begin(title);
            VillagePlayerSetup.SyncSpawns(scene);
            var player = VillagePlayerSetup.PlacePlayer(scene, out bool created);
            VillageSceneServices.SetupAudio(scene);
            VillageUndo.End(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = player;
            Debug.Log($"[VillageDemo] 플레이어 배치 완료(저장 안 함) — {(created ? "새로 만듦" : "기존 플레이어 유지")}, 위치 {player.transform.position}");
        }

        /// <summary>
        /// 흙길 바닥·남쪽 숲띠·배경 산을 지우고 다시 만든다. 맵 데이터가 아니라 씬에만 있는 것들이다.
        /// 플레이어·맵 배치와 래퍼 프리팹은 건드리지 않는다.
        /// </summary>
        [MenuItem("Tools/Demo/마을 데모 배경 새로 고침", priority = 12)]
        private static void RebuildDecorMenu()
        {
            const string title = "마을 데모 배경 새로 고침";
            if (!TryOpenDemoScene(title, out var scene)) return;
            if (!EditorUtility.DisplayDialog(title,
                    "흙길 바닥·남쪽 숲·배경 산을 지우고 다시 만듭니다.\n그 안을 손으로 고친 내용은 사라집니다.\n\n씬은 저장하지 않으며 Ctrl+Z 로 되돌릴 수 있습니다.",
                    "다시 만들기", "취소"))
                return;

            int group = VillageUndo.Begin(title);
            VillageDecor.RebuildDecor(scene);
            VillageUndo.End(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[VillageDemo] 배경 새로 고침 완료(저장 안 함) — 흙길·남쪽 숲·배경 산");
        }

        [MenuItem("Tools/Demo/마을 데모 오디오 배치", priority = 13)]
        private static void SetupAudioMenu()
        {
            const string title = "마을 데모 오디오 배치";
            if (!TryOpenDemoScene(title, out var scene)) return;

            int group = VillageUndo.Begin(title);
            string report = VillageSceneServices.SetupAudio(scene);
            VillageUndo.End(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[VillageDemo] 오디오 배치 완료(저장 안 함) — {report}");
        }

        /// <summary>
        /// 집 세 채를 문이 길 쪽을 보게 맵에서 돌려 놓고(<see cref="VillageMapBuilder.HouseLayout"/>), 씬을 맵에 맞춘 뒤
        /// 문(F로 드나들기)과 실내 방을 만든다. 실내는 마을 아래 같은 씬에 있다.
        /// 다시 실행하면 실내를 지우고 새로 만든다(손으로 고친 실내 내용은 사라진다).
        /// 맵 에셋 변경(집 이동)은 Undo 대상이 아니다 — 맵툴에서 되돌리거나 고친다.
        /// </summary>
        [MenuItem("Tools/Demo/마을 데모 집(문·실내) 배치", priority = 14)]
        private static void BuildInteriorsMenu()
        {
            const string title = "마을 데모 집(문·실내) 배치";
            if (!TryOpenDemoScene(title, out var scene)) return;
            var map = AssetDatabase.LoadAssetAtPath<MapAsset>(MapPath);
            if (map == null)
            {
                EditorUtility.DisplayDialog(title, $"맵이 없습니다.\n{MapPath}\n\n'마을 데모 맵 생성'을 먼저 실행하세요.", "확인");
                return;
            }

            int group = VillageUndo.Begin(title);
            string houses = VillageMapBuilder.ApplyHouseLayout(map);
            var root = MapSceneView.FindRoot(scene, map.name);
            if (root != null)
            {
                var catalog = EditorObjectCatalog.LoadAll();
                var service = new PlacementService(map.Data, catalog, PlacementService.CreateDefaultRules());
                using var view = new MapSceneView(service, catalog, root);
                view.Sync();
            }
            Physics.SyncTransforms(); // 옮긴 집 콜라이더로 문 벽면을 찾는다
            string interiors = VillageInteriors.Build(scene);
            VillageUndo.End(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[VillageDemo] 집 배치 완료(저장 안 함) — {houses} / {interiors}");
        }

        /// <summary>
        /// 데모 씬을 연다. 씬 파일이 없으면 안내하고 false.
        /// 다른 씬이 열려 있으면 저장 여부를 묻고, 사용자가 취소하면 false.
        /// </summary>
        internal static bool TryOpenDemoScene(string title, out Scene scene)
        {
            scene = default;
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog(title, $"데모 씬이 없습니다.\n{ScenePath}\n\n'마을 데모 맵 생성'을 먼저 실행하세요.", "확인");
                return false;
            }

            scene = SceneManager.GetActiveScene();
            if (scene.path == ScenePath) return true;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            scene = EditorSceneManager.OpenScene(ScenePath);
            return true;
        }
    }
}
