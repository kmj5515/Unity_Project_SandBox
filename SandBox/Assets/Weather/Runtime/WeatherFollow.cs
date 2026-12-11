using UnityEngine;

namespace Weather
{
    /// <summary>
    /// 따라가기(<see cref="WeatherSystem.IsFollower"/>) 보정 규칙. 받은 값과 내 값의 차이가 작으면 천천히 메우고, 크면 바로 맞춘다.
    /// </summary>
    public static class WeatherFollow
    {
        /// <summary>시간대 차이가 이보다 크면(시) 바로 맞춘다. 작으면 <see cref="BlendSeconds"/>에 걸쳐 메운다.</summary>
        public const float SnapHours = 0.25f;

        /// <summary>세기 값(0~1) 차이가 이보다 크면 바로 맞춘다.</summary>
        public const float SnapAmount = 0.25f;

        /// <summary>남은 차이가 1/e로 줄어드는 시간(초).</summary>
        public const float BlendSeconds = 1f;

        /// <summary>local에서 remote로 가는 가장 짧은 시간 차이(시, -12~12). 자정을 넘어도 짧은 쪽을 고른다.</summary>
        public static float TimeDrift(float local, float remote) => Mathf.Repeat(remote - local + 12f, 24f) - 12f;

        /// <summary>시간대 차이를 바로 맞출지.</summary>
        public static bool ShouldSnapTime(float drift) => Mathf.Abs(drift) > SnapHours;

        /// <summary>이번 프레임(dt초)에 남은 차이 중 메울 비율(0~1). 프레임 속도와 무관하게 같은 곡선을 그린다.</summary>
        public static float BlendFactor(float deltaTime) =>
            deltaTime <= 0f ? 0f : 1f - Mathf.Exp(-deltaTime / BlendSeconds);
    }
}
