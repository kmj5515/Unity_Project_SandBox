using System;
using UnityEngine;

namespace Weather
{
    /// <summary>
    /// 계절·날씨·시간대 상태. MonoBehaviour가 아니어서 EditMode로 테스트한다. 시간은 Tick(dt)으로만 흐른다.
    ///
    ///   계절·날씨: 바로 바뀐다(Wwise State, 전환은 Wwise가 맡음). Changed 이벤트.
    ///   강수·바람·구름: 날씨별 목표값(WeatherTargets)으로 TransitionSeconds에 걸쳐 옮겨 간다.
    ///   젖음: 비·폭풍이면 강수만큼까지 빨리 젖고, 아니면 천천히 마른다.
    ///   적설: 눈이면 쌓이고, 아니면 천천히 녹는다.
    ///   시간대: HoursPerSecond(실제 1초당 게임 시간)로 흐르고 24시에서 0시로 돈다. 0이면 멈춤.
    ///   번개: 폭풍이고 강수가 절반을 넘으면 LightningInterval마다 Lightning 이벤트.
    /// </summary>
    public sealed class WeatherSystem
    {
        private readonly WeatherSettings settings;
        private readonly System.Random random;
        private float nextLightning;

        public WeatherSystem(WeatherSettings settings, Season season, WeatherKind weather, float timeOfDay, int seed = 0)
        {
            this.settings = settings ?? new WeatherSettings();
            random = new System.Random(seed);
            Season = season;
            Weather = weather;
            TimeOfDay = Mathf.Repeat(timeOfDay, 24f);

            // 시작할 때는 전환 없이 그 날씨 그대로.
            var targets = WeatherTargets.Of(weather);
            Precipitation = targets.Precipitation;
            Wind = targets.Wind;
            Cloudiness = targets.Cloudiness;
            Wetness = IsRaining ? Precipitation : 0f;
            SnowCover = weather == WeatherKind.Snow ? 1f : 0f;
            ScheduleLightning();
        }

        public Season Season { get; private set; }
        public WeatherKind Weather { get; private set; }

        /// <summary>0 이상 24 미만(시).</summary>
        public float TimeOfDay { get; private set; }

        /// <summary>실제 1초에 흐르는 게임 시간(시). 0이면 시간이 멈춘다. 음수는 0으로 본다.</summary>
        public float HoursPerSecond { get; set; }

        public float Precipitation { get; private set; }
        public float Wind { get; private set; }
        public float Cloudiness { get; private set; }
        public float Wetness { get; private set; }
        public float SnowCover { get; private set; }

        public bool IsRaining => Weather is WeatherKind.Rain or WeatherKind.Storm;
        public bool IsSnowing => Weather == WeatherKind.Snow;

        public WeatherSettings Settings => settings;

        /// <summary>계절이나 날씨가 바뀌었을 때.</summary>
        public event Action Changed;

        public event Action<LightningStrike> Lightning;

        public void SetSeason(Season season)
        {
            if (season == Season) return;
            Season = season;
            Changed?.Invoke();
        }

        public void SetWeather(WeatherKind weather)
        {
            if (weather == Weather) return;
            Weather = weather;
            ScheduleLightning();
            Changed?.Invoke();
        }

        public void SetTimeOfDay(float hours) => TimeOfDay = Mathf.Repeat(hours, 24f);

        /// <summary>지금 상태를 저장용으로 뜬다.</summary>
        public WeatherSnapshot Capture() => new()
        {
            Season = Season.ToString(),
            Weather = Weather.ToString(),
            TimeOfDay = TimeOfDay,
            Precipitation = Precipitation,
            Wind = Wind,
            Cloudiness = Cloudiness,
            Wetness = Wetness,
            SnowCover = SnowCover,
        };

        /// <summary>
        /// 저장한 상태로 전환 없이 바로 맞춘다. 모르는 계절·날씨 이름은 지금 값을 유지한다.
        /// 세기 값은 0~1로 자르고, 번개는 새로 예약한다. 계절이나 날씨가 바뀌면 Changed를 낸다.
        /// </summary>
        public void Restore(WeatherSnapshot snapshot)
        {
            var season = Enum.TryParse(snapshot.Season, out Season s) && Enum.IsDefined(typeof(Season), s) ? s : Season;
            var weather = Enum.TryParse(snapshot.Weather, out WeatherKind w) && Enum.IsDefined(typeof(WeatherKind), w) ? w : Weather;
            bool changed = season != Season || weather != Weather;

            Season = season;
            Weather = weather;
            TimeOfDay = Mathf.Repeat(snapshot.TimeOfDay, 24f);
            Precipitation = Mathf.Clamp01(snapshot.Precipitation);
            Wind = Mathf.Clamp01(snapshot.Wind);
            Cloudiness = Mathf.Clamp01(snapshot.Cloudiness);
            Wetness = Mathf.Clamp01(snapshot.Wetness);
            SnowCover = Mathf.Clamp01(snapshot.SnowCover);
            ScheduleLightning();
            if (changed) Changed?.Invoke();
        }

        /// <summary>날씨와 관계없이 지금 번개를 친다(시연용). 거리는 설정 범위에서 고른다.</summary>
        public LightningStrike StrikeLightning()
        {
            var strike = new LightningStrike(Range(settings.LightningDistanceKm));
            Lightning?.Invoke(strike);
            return strike;
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            if (HoursPerSecond > 0f) TimeOfDay = Mathf.Repeat(TimeOfDay + HoursPerSecond * deltaTime, 24f);

            var targets = WeatherTargets.Of(Weather);
            float step = deltaTime / settings.TransitionSeconds;
            Precipitation = Mathf.MoveTowards(Precipitation, targets.Precipitation, step);
            Wind = Mathf.MoveTowards(Wind, targets.Wind, step);
            Cloudiness = Mathf.MoveTowards(Cloudiness, targets.Cloudiness, step);

            float wetTarget = IsRaining ? Precipitation : 0f;
            Wetness = Mathf.MoveTowards(Wetness, wetTarget,
                deltaTime / (wetTarget > Wetness ? settings.WettingSeconds : settings.DryingSeconds));

            SnowCover = IsSnowing
                ? Mathf.MoveTowards(SnowCover, 1f, Precipitation * deltaTime / settings.SnowAccumulateSeconds)
                : Mathf.MoveTowards(SnowCover, 0f, deltaTime / settings.SnowMeltSeconds);

            if (Weather == WeatherKind.Storm && Precipitation >= 0.5f)
            {
                nextLightning -= deltaTime;
                if (nextLightning <= 0f)
                {
                    ScheduleLightning();
                    StrikeLightning();
                }
            }
        }

        private void ScheduleLightning() => nextLightning = Range(settings.LightningInterval);

        private float Range(Vector2 range)
        {
            float min = Mathf.Min(range.x, range.y), max = Mathf.Max(range.x, range.y);
            return min + (float)random.NextDouble() * (max - min);
        }
    }
}
