using System;

namespace Weather
{
    /// <summary>
    /// 저장용 날씨 상태. 계절·날씨는 enum 순서가 바뀌어도 깨지지 않게 이름으로 담는다.
    /// 번개 예약과 난수 상태는 담지 않는다(불러온 뒤 새로 정한다).
    /// </summary>
    [Serializable]
    public struct WeatherSnapshot
    {
        public string Season;
        public string Weather;
        public float TimeOfDay;
        public float Precipitation;
        public float Wind;
        public float Cloudiness;
        public float Wetness;
        public float SnowCover;
    }
}
