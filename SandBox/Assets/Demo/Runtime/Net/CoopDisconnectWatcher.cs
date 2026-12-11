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
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            NetSession.Disconnected -= OnDisconnected;
            NetSession.Disconnected += OnDisconnected;
        }

        private static void OnDisconnected(string reason)
        {
            Debug.Log($"[Coop] 연결이 끊겼습니다: {reason}");
            if (SceneManager.GetActiveScene().name == TitleMenu.DefaultSceneName) return;
            if (!Application.CanStreamedLevelBeLoaded(TitleMenu.DefaultSceneName)) return;
            SceneTransition.Load(TitleMenu.DefaultSceneName);
        }
    }
}
