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

        /// <summary>
        /// 이미 만든 데모 씬에 플레이어와 추적 카메라를 넣거나 새로 고친다.
        /// 맵의 스폰 지점을 씬에 맞춘 뒤(없으면 데모 스폰 추가) 플레이어를 기본 스폰에 세운다.
        /// 스폰이 없으면 기존 플레이어 자리를 그대로 쓴다.
        /// </summary>
        [MenuItem("Tools/Demo/마을 데모 플레이어 배치", priority = 11)]
        private static void PlacePlayerMenu()
        {
            if (!TryOpenDemoScene("마을 데모 플레이어 배치", out var scene)) return;

            VillagePlayerSetup.SyncSpawns(scene);
            var player = VillagePlayerSetup.PlacePlayer(scene);
            VillageSceneServices.SetupAudio(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = player;
            Debug.Log($"[VillageDemo] 플레이어 배치 완료 — {(AssetDatabase.LoadAssetAtPath<GameObject>(VillagePlayerSetup.AvatarPrefabPath) != null ? "Chibi 아바타" : "캡슐(아바타 없음)")}, 위치 {player.transform.position}");
        }

        /// <summary>
        /// 흙길 바닥·남쪽 숲띠·배경 산을 다시 만든다. 맵 데이터가 아니라 씬에만 있는 것들이다.
        /// 길 래퍼 높이 보정도 함께 한다. 플레이어·맵 배치는 건드리지 않는다.
        /// </summary>
        [MenuItem("Tools/Demo/마을 데모 배경 새로 고침", priority = 12)]
        private static void RebuildDecorMenu()
        {
            if (!TryOpenDemoScene("마을 데모 배경 새로 고침", out var scene)) return;

            int lifted = VillageDefinitionBuilder.EnsurePathLift();
            VillageDecor.RebuildDecor(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[VillageDemo] 배경 새로 고침 완료 — 흙길·남쪽 숲·배경 산" + (lifted > 0 ? $", 길 래퍼 {lifted}개 높이 보정" : ""));
        }

        [MenuItem("Tools/Demo/마을 데모 오디오 배치", priority = 13)]
        private static void SetupAudioMenu()
        {
            if (!TryOpenDemoScene("마을 데모 오디오 배치", out var scene)) return;

            string report = VillageSceneServices.SetupAudio(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[VillageDemo] 오디오 배치 완료 — {report}");
        }

        /// <summary>
        /// 데모 씬을 연다. 씬 파일이 없으면 안내하고 false.
        /// 다른 씬이 열려 있으면 저장 여부를 묻고, 사용자가 취소하면 false.
        /// </summary>
        private static bool TryOpenDemoScene(string title, out Scene scene)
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
