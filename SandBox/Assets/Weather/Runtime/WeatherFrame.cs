namespace Weather
{
    /// <summary>
    /// 지금 날씨 상태 한 장(실시간 동기화용). 저장용 <see cref="WeatherSnapshot"/>과 달리 enum 그대로 담고 시간 속도도 담는다.
    /// 문자열이 없어 만들고 옮길 때 할당이 없다.
    /// </summary>
    public struct WeatherFrame
    {
        public Season Season;
        public WeatherKind Weather;
        public float TimeOfDay;
        public float HoursPerSecond;
        public float Precipitation;
        public float Wind;
        public float Cloudiness;
        public float Wetness;
        public float SnowCover;
    }
}
