using System.Collections.Generic;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 새 씬이 "보여도 되는" 상태가 될 때까지 씬 전환 페이드를 붙잡는다.
    /// 비동기로 준비하는 것(옷 입히기 등)이 씬 로드 중(Awake)에 Hold하고, 끝나면(성공·실패·파괴 모두) Release한다.
    /// <see cref="SceneTransition"/>이 Hold가 모두 풀리거나 제한 시간이 지날 때까지 화면을 덮어 둔다.
    /// </summary>
    public static class LoadingGate
    {
        private static readonly HashSet<object> holders = new();

        public static bool IsHeld => holders.Count > 0;

        public static int Count => holders.Count;

        public static void Hold(object owner)
        {
            if (owner != null) holders.Add(owner);
        }

        public static void Release(object owner)
        {
            if (owner != null) holders.Remove(owner);
        }

        /// <summary>제한 시간이 지나 붙잡은 것을 포기할 때. 남은 것을 비운다.</summary>
        public static void Clear() => holders.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => holders.Clear();
    }
}
