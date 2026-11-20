using System;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 게임 일시 정지. timeScale을 0으로 내려 이동·애니메이션·날씨 진행을 멈춘다. 소리(Wwise)는 계속 나므로
    /// 메뉴에서 볼륨을 바꾸면 바로 들린다. timeScale과 무관하게 받는 입력(카메라 등)은 IsPaused를 보고 직접 막는다.
    /// </summary>
    public static class GamePause
    {
        private static float savedTimeScale = 1f;

        public static bool IsPaused { get; private set; }

        /// <summary>true = 멈춤, false = 재개.</summary>
        public static event Action<bool> Changed;

        public static void Pause()
        {
            if (IsPaused) return;
            savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            IsPaused = true;
            Changed?.Invoke(true);
        }

        public static void Resume()
        {
            if (!IsPaused) return;
            Time.timeScale = savedTimeScale;
            IsPaused = false;
            Changed?.Invoke(false);
        }

        // 도메인 리로드를 끈 에디터에서 지난 플레이의 멈춤 상태가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsPaused = false;
            savedTimeScale = 1f;
            Changed = null;
        }
    }
}
