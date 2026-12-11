using System;
using System.Collections.Generic;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 게임 일시 정지. timeScale을 0으로 내려 이동·애니메이션·날씨 진행을 멈춘다.
    /// 소리는 PauseMenu가 Changed를 받아 IAudioService.SetPaused로 멈춘다. 발소리·날씨 소리는 멈추고
    /// 존 앰비언스는 계속 나서 메뉴에서 볼륨을 바꾸면 바로 들린다. timeScale과 무관하게 받는 입력(카메라 등)은 IsPaused를 보고 직접 막는다.
    ///
    /// 멈추게 한 쪽(owner)마다 따로 센다. UI가 멈춘 것과 다른 시스템(컷신 등)이 멈춘 것이 겹쳐도
    /// 한쪽이 풀었다고 다른 쪽의 정지까지 풀리지 않는다. 마지막 owner가 풀 때 재개한다.
    /// timeScale은 내가 0으로 만든 경우에만, 그 사이 다른 시스템이 바꾸지 않았을 때만 되돌린다.
    /// 같이 하기(<see cref="NetSession.IsMultiplayer"/>) 중에는 시간을 멈추지 않는다. IsPaused·Changed는 그대로 온다.
    /// </summary>
    public static class GamePause
    {
        private static readonly HashSet<object> owners = new();
        private static float savedTimeScale = 1f;
        private static bool ownsTimeScale;

        public static bool IsPaused => owners.Count > 0;

        /// <summary>true = 멈춤, false = 재개. 첫 owner가 멈출 때와 마지막 owner가 풀 때만 온다.</summary>
        public static event Action<bool> Changed;

        /// <summary>owner의 정지를 건다. 같은 owner가 두 번 걸어도 한 번으로 친다.</summary>
        public static void Pause(object owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (!owners.Add(owner) || owners.Count > 1) return;

            // 같이 할 때는 다른 사람의 세계가 멈추면 안 되므로 시간은 그대로 두고 내 입력만 막힌다(IsPaused).
            if (Time.timeScale > 0f && !NetSession.IsMultiplayer)
            {
                savedTimeScale = Time.timeScale;
                Time.timeScale = 0f;
                ownsTimeScale = true;
            }
            Changed?.Invoke(true);
        }

        /// <summary>owner의 정지를 푼다. 다른 owner가 남아 있으면 계속 멈춰 있다.</summary>
        public static void Resume(object owner)
        {
            if (owner == null || !owners.Remove(owner) || owners.Count > 0) return;

            if (ownsTimeScale && Time.timeScale == 0f) Time.timeScale = savedTimeScale;
            ownsTimeScale = false;
            Changed?.Invoke(false);
        }

        public static bool IsPausedBy(object owner) => owner != null && owners.Contains(owner);

        /// <summary>
        /// 남은 정지를 모두 푼다. 씬을 떠날 때처럼 owner가 더 이상 풀어 줄 수 없을 때만 쓴다(타이틀 화면).
        /// </summary>
        public static void ResumeAll()
        {
            if (owners.Count == 0) return;
            owners.Clear();
            if (ownsTimeScale && Time.timeScale == 0f) Time.timeScale = savedTimeScale;
            ownsTimeScale = false;
            Changed?.Invoke(false);
        }

        // 도메인 리로드를 끈 에디터에서 지난 플레이의 멈춤 상태가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            owners.Clear();
            savedTimeScale = 1f;
            ownsTimeScale = false;
            Changed = null;
        }
    }
}
