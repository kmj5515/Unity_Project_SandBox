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
    ///   따라가기(IsFollower): 같이 하기의 참가자. 스스로 정하는 일(번개 예약)을 하지 않고 Follow로 받은 값을 따른다.
    ///     시간·전환·젖음·적설은 받는 사이에도 그대로 흐르고, 받은 값과의 차이는 WeatherFollow 규칙으로 메운다.
    /// </summary>
    public sealed class WeatherSystem
    {
        private readonly WeatherSettings settings;
        private readonly System.Random random;
        private float nextLightning;

        // 따라가기 보정(받은 값 - 내 값). Follow가 정하고 Tick이 조금씩 메운다.
        private bool correcting;
        private float timeFix, precipitationFix, windFix, cloudinessFix, wetnessFix, snowCoverFix;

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

        /// <summary>
        /// 다른 곳(같이 하기의 호스트)이 정한 날씨를 따라가는지. 켜면 번개를 스스로 예약하지 않는다
        /// (번개는 <see cref="PlayLightning"/>로 받는다). 끄면 예전과 똑같이 동작한다. 기본 false.
        /// </summary>
        public bool IsFollower { get; set; }

        /// <summary>Follow로 받은 차이를 아직 메우는 중인지(테스트·진단용).</summary>
        public bool IsCorrecting => correcting;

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

        public void SetTimeOfDay(float hours)
        {
            TimeOfDay = Mathf.Repeat(hours, 24f);
            timeFix = 0f; // 직접 정한 시간이 이긴다
        }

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
            ClearCorrections();
            ScheduleLightning();
            if (changed) Changed?.Invoke();
        }

        /// <summary>지금 상태를 실시간 동기화용으로 뜬다(할당 없음).</summary>
        public WeatherFrame CaptureFrame() => new()
        {
            Season = Season,
            Weather = Weather,
            TimeOfDay = TimeOfDay,
            HoursPerSecond = HoursPerSecond,
            Precipitation = Precipitation,
            Wind = Wind,
            Cloudiness = Cloudiness,
            Wetness = Wetness,
            SnowCover = SnowCover,
        };

        /// <summary>
        /// 받은 상태를 따라간다. 계절·날씨·시간 속도는 바로 바꾸고(바뀌면 Changed 한 번),
        /// 시간대·세기 값은 차이가 작으면 Tick마다 조금씩 메우고(<see cref="WeatherFollow.BlendSeconds"/>), 크거나 snap이면 바로 맞춘다.
        /// 모르는 계절·날씨 값은 지금 값을 유지한다.
        /// </summary>
        public void Follow(in WeatherFrame frame, bool snap = false)
        {
            var season = frame.Season >= Season.Spring && frame.Season <= Season.Winter ? frame.Season : Season;
            var weather = frame.Weather >= WeatherKind.Clear && frame.Weather <= WeatherKind.Snow ? frame.Weather : Weather;
            bool changed = season != Season || weather != Weather;
            if (weather != Weather) ScheduleLightning();
            Season = season;
            Weather = weather;
            HoursPerSecond = Mathf.Max(0f, frame.HoursPerSecond);

            float drift = WeatherFollow.TimeDrift(TimeOfDay, frame.TimeOfDay);
            if (snap || WeatherFollow.ShouldSnapTime(drift))
            {
                TimeOfDay = Mathf.Repeat(frame.TimeOfDay, 24f);
                timeFix = 0f;
            }
            else timeFix = drift;

            precipitationFix = Correction(Precipitation, frame.Precipitation, snap, out float precipitation);
            windFix = Correction(Wind, frame.Wind, snap, out float wind);
            cloudinessFix = Correction(Cloudiness, frame.Cloudiness, snap, out float cloudiness);
            wetnessFix = Correction(Wetness, frame.Wetness, snap, out float wetness);
            snowCoverFix = Correction(SnowCover, frame.SnowCover, snap, out float snowCover);
            Precipitation = precipitation;
            Wind = wind;
            Cloudiness = cloudiness;
            Wetness = wetness;
            SnowCover = snowCover;
            correcting = timeFix != 0f || precipitationFix != 0f || windFix != 0f || cloudinessFix != 0f || wetnessFix != 0f || snowCoverFix != 0f;

            if (changed) Changed?.Invoke();
        }

        /// <summary>날씨와 관계없이 지금 번개를 친다(시연용). 거리는 설정 범위에서 고른다.</summary>
        public LightningStrike StrikeLightning()
        {
            var strike = new LightningStrike(Range(settings.LightningDistanceKm));
            Lightning?.Invoke(strike);
            return strike;
        }

        /// <summary>정해진 번개를 그대로 친다(예약·난수 없음). 따라가기에서 호스트의 번개를 똑같이 보여 줄 때 쓴다.</summary>
        public void PlayLightning(LightningStrike strike) => Lightning?.Invoke(strike);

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

            if (correcting) ApplyCorrections(deltaTime);

            if (!IsFollower && Weather == WeatherKind.Storm && Precipitation >= 0.5f)
            {
                nextLightning -= deltaTime;
                if (nextLightning <= 0f)
                {
                    ScheduleLightning();
                    StrikeLightning();
                }
            }
        }

        // 남은 차이 중 BlendFactor만큼 옮긴다. 아주 작아지면 끝낸다.
        private void ApplyCorrections(float deltaTime)
        {
            float k = WeatherFollow.BlendFactor(deltaTime);
            TimeOfDay = Mathf.Repeat(TimeOfDay + Take(ref timeFix, k), 24f);
            Precipitation = Mathf.Clamp01(Precipitation + Take(ref precipitationFix, k));
            Wind = Mathf.Clamp01(Wind + Take(ref windFix, k));
            Cloudiness = Mathf.Clamp01(Cloudiness + Take(ref cloudinessFix, k));
            Wetness = Mathf.Clamp01(Wetness + Take(ref wetnessFix, k));
            SnowCover = Mathf.Clamp01(SnowCover + Take(ref snowCoverFix, k));
            correcting = timeFix != 0f || precipitationFix != 0f || windFix != 0f || cloudinessFix != 0f || wetnessFix != 0f || snowCoverFix != 0f;
        }

        private static float Take(ref float remaining, float k)
        {
            if (remaining == 0f) return 0f;
            float step = remaining * k;
            remaining -= step;
            if (Mathf.Abs(remaining) < 1e-5f)
            {
                step += remaining;
                remaining = 0f;
            }
            return step;
        }

        // 세기 값 보정: 작으면 차이를 돌려주고(값은 그대로), 크거나 snap이면 바로 맞추고 0.
        private static float Correction(float local, float remote, bool snap, out float value)
        {
            remote = Mathf.Clamp01(remote);
            float diff = remote - local;
            if (snap || Mathf.Abs(diff) > WeatherFollow.SnapAmount)
            {
                value = remote;
                return 0f;
            }
            value = local;
            return diff;
        }

        private void ClearCorrections()
        {
            correcting = false;
            timeFix = precipitationFix = windFix = cloudinessFix = wetnessFix = snowCoverFix = 0f;
        }

        private void ScheduleLightning() => nextLightning = Range(settings.LightningInterval);

        private float Range(Vector2 range)
        {
            float min = Mathf.Min(range.x, range.y), max = Mathf.Max(range.x, range.y);
            return min + (float)random.NextDouble() * (max - min);
        }
    }
}
