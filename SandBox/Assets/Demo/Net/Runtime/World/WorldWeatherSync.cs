using UnityEngine;
using Weather;

namespace Demo.Net
{
    /// <summary>
    /// 날씨 동기화 규칙(순수 함수, EditMode 테스트 대상).
    ///   보낼 때: 계절·날씨·시간 속도가 바뀌거나 시간이 흐름을 벗어나 뛰면(관리자 화면·불러오기) 바로,
    ///            그 밖에는 <see cref="PeriodSeconds"/>마다 값이 달라졌을 때만.
    ///   받을 때: 보낸 뒤 지난 시간만큼 시간대를 앞당긴다(<see cref="Extrapolate"/>).
    /// </summary>
    public static class WorldWeatherSync
    {
        /// <summary>평소 보내는 간격(초). 2Hz.</summary>
        public const float PeriodSeconds = 0.5f;

        /// <summary>흐름으로 예상한 시간과 이만큼(시) 넘게 다르면 바로 보낸다. 1분.</summary>
        public const float TimeJumpHours = 1f / 60f;

        /// <summary>받은 값의 나이를 이 이상(초)은 믿지 않는다(시계가 어긋났을 때 크게 튀지 않게).</summary>
        public const float MaxAgeSeconds = 1f;

        /// <param name="last">마지막으로 보낸 값(아직 없으면 기본값).</param>
        /// <param name="current">지금 값.</param>
        /// <param name="sinceLast">마지막으로 보낸 뒤 흐른 게임 시간(초, 날씨가 흐르는 시간과 같은 기준).</param>
        public static bool ShouldSend(in NetWeatherState last, in NetWeatherState current, float sinceLast)
        {
            if (!current.IsValid) return false;
            if (!last.IsValid) return true;
            if (last.SeasonId != current.SeasonId || last.WeatherId != current.WeatherId) return true;
            if (Mathf.Abs(last.HoursPerSecond - current.HoursPerSecond) > 1e-6f) return true;

            float expected = last.TimeOfDay + last.HoursPerSecond * Mathf.Max(0f, sinceLast);
            if (Mathf.Abs(WeatherFollow.TimeDrift(expected, current.TimeOfDay)) > TimeJumpHours) return true;

            if (sinceLast < PeriodSeconds) return false;
            return current.HoursPerSecond > 0f || current.IntensitiesDiffer(last) ||
                   Mathf.Abs(WeatherFollow.TimeDrift(last.TimeOfDay, current.TimeOfDay)) > 1e-4f;
        }

        /// <summary>보낸 뒤 ageSeconds가 지났을 때의 상태(시간대만 속도만큼 앞당긴다). 나이는 0~<see cref="MaxAgeSeconds"/>로 자른다.</summary>
        public static WeatherFrame Extrapolate(WeatherFrame frame, double ageSeconds)
        {
            float age = Mathf.Clamp((float)ageSeconds, 0f, MaxAgeSeconds);
            frame.TimeOfDay = Mathf.Repeat(frame.TimeOfDay + frame.HoursPerSecond * age, 24f);
            return frame;
        }
    }
}
