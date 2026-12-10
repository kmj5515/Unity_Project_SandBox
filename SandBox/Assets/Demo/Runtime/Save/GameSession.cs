using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 씬을 넘어 이어지는 한 판의 상태. 타이틀이 '새 게임'·'불러오기'를 정해 두면 게임 씬의 GameSaveController가 받아 적용한다.
    /// 타이틀을 거치지 않고 게임 씬을 바로 플레이하면 새 게임과 같다.
    /// </summary>
    public static class GameSession
    {
        /// <summary>게임 씬이 시작할 때 적용할 저장. null이면 새 게임.</summary>
        public static SaveData Pending { get; private set; }

        /// <summary>이번 판의 누적 플레이 시간(초). 일시 정지 중에는 늘지 않는다.</summary>
        public static float PlaySeconds { get; set; }

        public static void StartNew()
        {
            Pending = null;
            PlaySeconds = 0f;
        }

        public static void StartFrom(SaveData data)
        {
            Pending = data;
            PlaySeconds = data != null ? data.PlaySeconds : 0f;
        }

        /// <summary>적용할 저장을 꺼낸다. 한 번만 적용되도록 비운다.</summary>
        public static SaveData TakePending()
        {
            var pending = Pending;
            Pending = null;
            return pending;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Pending = null;
            PlaySeconds = 0f;
        }
    }
}
