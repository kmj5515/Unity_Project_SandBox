using UnityEngine;
using UnityEngine.SceneManagement;

namespace Demo
{
    /// <summary>
    /// 같이 하던 중 끊기면(호스트가 방을 닫음, 네트워크 문제) 타이틀로 돌아간다. 이유는 타이틀이 보여 준다.
    /// 이미 타이틀이면 그대로 둔다(연결 중 실패는 타이틀이 직접 알린다).
    /// </summary>
    public static class CoopDisconnectWatcher
    {
        private static bool quitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            quitting = false;
            NetSession.Disconnected -= OnDisconnected;
            NetSession.Disconnected += OnDisconnected;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        // 게임을 끄는 중(에디터에서는 Play 멈춤)에 방이 닫히면 타이틀을 열 수 없다. 그때는 돌아가지 않는다.
        private static void OnQuitting() => quitting = true;

        // 에디터에서 Play를 멈추면 Netcode가 Application.quitting보다 먼저 방을 닫는다.
        private static bool IsShuttingDown
        {
            get
            {
#if UNITY_EDITOR
                if (!UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return true;
#endif
                return quitting;
            }
        }

        private static void OnDisconnected(string reason)
        {
            Debug.Log($"[Coop] 연결이 끊겼습니다: {reason}");
            if (IsShuttingDown) return;
            if (SceneManager.GetActiveScene().name == TitleMenu.DefaultSceneName) return;
            if (!Application.CanStreamedLevelBeLoaded(TitleMenu.DefaultSceneName)) return;
            SceneTransition.Load(TitleMenu.DefaultSceneName);
        }
    }
}
