using UnityEngine;

namespace Weather
{
    /// <summary>
    /// 시간대·계절·구름으로 해의 각도와 빛 색을 정하는 순수 계산. 씬 반영은 WeatherVisuals가 한다.
    ///   해 높이: 6시에 뜨고 18시에 진다. 정오 최고 고도는 여름 70°, 봄·가을 55°, 겨울 35°.
    ///   밤: 해 대신 약한 푸른 달빛(같은 Light를 반대편으로 돌려 쓴다).
    ///   구름: 빛 세기를 최대 65%까지 줄이고 색을 회색 쪽으로 뺀다.
    /// </summary>
    public static class SkyModel
    {
        public const float SunriseHour = 6f;
        public const float MoonIntensity = 0.12f;

        public readonly struct Sky
        {
            public Sky(Quaternion rotation, Color lightColor, float lightIntensity, Color ambient, Color fog, float fogDensity, float skyExposure)
            {
                Rotation = rotation;
                LightColor = lightColor;
                LightIntensity = lightIntensity;
                Ambient = ambient;
                Fog = fog;
                FogDensity = fogDensity;
                SkyExposure = skyExposure;
            }

            public Quaternion Rotation { get; }
            public Color LightColor { get; }
            public float LightIntensity { get; }
            public Color Ambient { get; }
            public Color Fog { get; }
            public float FogDensity { get; }
            public float SkyExposure { get; }
        }

        public static float MaxElevation(Season season) => season switch
        {
            Season.Summer => 70f,
            Season.Winter => 35f,
            _ => 55f,
        };

        /// <summary>해 고도(도). 낮에는 양수, 밤에는 음수.</summary>
        public static float SunElevation(float hours, Season season)
        {
            float phase = (Mathf.Repeat(hours, 24f) - SunriseHour) / 12f * Mathf.PI;
            return Mathf.Sin(phase) * MaxElevation(season);
        }

        /// <summary>0(밤)~1(한낮). 해가 지평선 근처일 때 부드럽게 넘어간다.</summary>
        public static float Daylight(float hours, Season season)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-6f, 12f, SunElevation(hours, season)));

        public static Sky Evaluate(float hours, Season season, float cloudiness, float precipitation)
        {
            cloudiness = Mathf.Clamp01(cloudiness);
            precipitation = Mathf.Clamp01(precipitation);

            float elevation = SunElevation(hours, season);
            float day = Daylight(hours, season);
            // 6시 동쪽(90°)에서 18시 서쪽(270°)으로 돈다.
            float azimuth = Mathf.Repeat(hours, 24f) / 24f * 360f - 90f;

            // 밤에는 달: 해 반대편, 고도 30° 고정.
            bool night = elevation < -2f;
            float pitch = night ? 30f : Mathf.Max(elevation, 2f);
            float yaw = night ? azimuth + 180f : azimuth;
            var rotation = Quaternion.Euler(pitch, yaw, 0f);

            // 해가 낮을수록 주황빛, 계절에 따라 살짝 다른 색.
            float low = 1f - Mathf.InverseLerp(5f, 30f, elevation);
            var noon = SeasonTint(season);
            var sunColor = Color.Lerp(noon, new Color(1f, 0.55f, 0.3f), low * day);
            var moonColor = new Color(0.55f, 0.65f, 0.95f);
            var color = night ? moonColor : sunColor;
            color = Color.Lerp(color, new Color(0.7f, 0.72f, 0.75f), cloudiness * 0.6f);

            float cloudDim = Mathf.Lerp(1f, 0.35f, cloudiness);
            float intensity = night ? MoonIntensity * Mathf.Lerp(1f, 0.4f, cloudiness)
                                    : Mathf.Lerp(0.2f, 1.3f, day) * cloudDim;

            var dayAmbient = Color.Lerp(new Color(0.55f, 0.6f, 0.68f), new Color(0.5f, 0.52f, 0.55f), cloudiness);
            var nightAmbient = new Color(0.08f, 0.1f, 0.16f);
            var ambient = Color.Lerp(nightAmbient, dayAmbient, day);
            if (season == Season.Winter) ambient = Color.Lerp(ambient, new Color(0.62f, 0.68f, 0.78f), 0.25f * day);

            var fog = Color.Lerp(nightAmbient * 1.2f, Color.Lerp(new Color(0.72f, 0.8f, 0.88f), new Color(0.6f, 0.62f, 0.65f), cloudiness), day);
            float fogDensity = Mathf.Lerp(0.002f, 0.02f, Mathf.Max(precipitation, cloudiness * 0.4f));
            float exposure = Mathf.Lerp(0.15f, 1.2f, day) * Mathf.Lerp(1f, 0.5f, cloudiness);

            return new Sky(rotation, color, intensity, ambient, fog, fogDensity, exposure);
        }

        private static Color SeasonTint(Season season) => season switch
        {
            Season.Spring => new Color(1f, 0.97f, 0.9f),
            Season.Summer => new Color(1f, 0.96f, 0.85f),
            Season.Autumn => new Color(1f, 0.88f, 0.72f),
            _ => new Color(0.9f, 0.94f, 1f),
        };
    }
}
