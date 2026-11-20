using System;
using UnityEngine;

namespace Weather
{
    /// <summary>계절. Wwise State 값 이름으로 그대로 쓴다(Spring/Summer/Autumn/Winter).</summary>
    public enum Season
    {
        Spring,
        Summer,
        Autumn,
        Winter,
    }

    /// <summary>날씨. Wwise State 값 이름으로 그대로 쓴다(Clear/Rain/Storm/Snow).</summary>
    public enum WeatherKind
    {
        Clear,
        Rain,
        Storm,
        Snow,
    }

    public static class WeatherLabels
    {
        public static readonly string[] Seasons = { "봄", "여름", "가을", "겨울" };
        public static readonly string[] Weathers = { "맑음", "비", "폭풍", "눈" };

        public static string Of(Season season) => Seasons[(int)season];
        public static string Of(WeatherKind weather) => Weathers[(int)weather];

        /// <summary>14.5 → "14:30".</summary>
        public static string Clock(float hours)
        {
            int minutes = Mathf.FloorToInt(Mathf.Repeat(hours, 24f) * 60f);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }
    }

    /// <summary>날씨 하나가 향하는 연속 값(0~1). 날씨가 바뀌면 지금 값에서 이 값으로 천천히 옮겨 간다.</summary>
    public readonly struct WeatherTargets
    {
        public WeatherTargets(float precipitation, float wind, float cloudiness)
        {
            Precipitation = precipitation;
            Wind = wind;
            Cloudiness = cloudiness;
        }

        public float Precipitation { get; }
        public float Wind { get; }
        public float Cloudiness { get; }

        public static WeatherTargets Of(WeatherKind weather) => weather switch
        {
            WeatherKind.Rain => new WeatherTargets(0.55f, 0.35f, 0.75f),
            WeatherKind.Storm => new WeatherTargets(1f, 0.9f, 1f),
            WeatherKind.Snow => new WeatherTargets(0.5f, 0.25f, 0.7f),
            _ => new WeatherTargets(0f, 0.15f, 0.1f),
        };
    }

    /// <summary>번개 한 번. 소리(천둥)는 거리만큼 늦게 도착한다.</summary>
    public readonly struct LightningStrike
    {
        /// <summary>소리 속도(km/s).</summary>
        public const float SpeedOfSoundKmPerSecond = 0.343f;

        public LightningStrike(float distanceKm) => DistanceKm = Mathf.Max(0f, distanceKm);

        public float DistanceKm { get; }

        /// <summary>번쩍인 뒤 천둥이 들릴 때까지 걸리는 시간(초).</summary>
        public float ThunderDelaySeconds => DistanceKm / SpeedOfSoundKmPerSecond;

        public override string ToString() => $"번개 {DistanceKm:0.0}km (천둥 {ThunderDelaySeconds:0.0}초 뒤)";
    }

    /// <summary>전환 속도와 번개 빈도. 씬의 WeatherDirector에서 조절한다.</summary>
    [Serializable]
    public sealed class WeatherSettings
    {
        [Tooltip("날씨를 바꿨을 때 강수·바람·구름이 새 값에 닿기까지 걸리는 시간(초).")]
        [Min(0.1f)] public float TransitionSeconds = 6f;

        [Tooltip("최대 강수에서 마른 땅이 완전히 젖기까지(초).")]
        [Min(0.1f)] public float WettingSeconds = 20f;

        [Tooltip("완전히 젖은 땅이 다 마르기까지(초).")]
        [Min(0.1f)] public float DryingSeconds = 90f;

        [Tooltip("눈이 오기 시작해 다 쌓이기까지(초).")]
        [Min(0.1f)] public float SnowAccumulateSeconds = 40f;

        [Tooltip("쌓인 눈이 다 녹기까지(초).")]
        [Min(0.1f)] public float SnowMeltSeconds = 120f;

        [Tooltip("폭풍일 때 번개 간격(초) 최소~최대.")]
        public Vector2 LightningInterval = new(5f, 15f);

        [Tooltip("번개 거리(km) 최소~최대. 천둥은 거리 ÷ 소리 속도만큼 늦게 들린다.")]
        public Vector2 LightningDistanceKm = new(0.3f, 3f);
    }
}
