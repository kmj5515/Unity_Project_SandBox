using UnityEditor;

namespace Demo.Editor
{
    /// <summary>
    /// 에디터에서 같이 하기를 자동으로 시작하는 토글. 켜 두면 타이틀에서 Play할 때
    /// 메인 에디터는 새 게임으로 방을 열고, Multiplayer Play Mode 클론은 127.0.0.1로 참가한다(호스트가 늦으면 30초까지 다시 시도).
    /// 설정은 EditorPrefs라 클론도 같은 값을 본다. 명령줄(-coopHost/-coopJoin)이 있으면 그쪽이 먼저다.
    /// </summary>
    public static class CoopEditorAutoStartMenu
    {
        private const string MenuPath = "Tools/Demo/같이 하기 자동 시작 (에디터)";

        [MenuItem(MenuPath, priority = 30)]
        private static void Toggle()
        {
            bool on = !EditorPrefs.GetBool(CoopCommandLine.EditorAutoStartKey, false);
            EditorPrefs.SetBool(CoopCommandLine.EditorAutoStartKey, on);
            UnityEngine.Debug.Log($"[Coop] 에디터 자동 시작: {(on ? "켬" : "끔")}");
        }

        [MenuItem(MenuPath, validate = true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, EditorPrefs.GetBool(CoopCommandLine.EditorAutoStartKey, false));
            return true;
        }
    }
}
