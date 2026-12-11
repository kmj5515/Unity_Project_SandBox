using System;
using Unity.Netcode;
using UnityEngine;
using Weather;

namespace Demo.Net
{
    /// <summary>
    /// 호스트가 보내는 날씨 한 장(25바이트). 계절·날씨는 enum 번호(byte), 세기 값(0~1)은 1/255 단위 byte,
    /// 시간대·시간 속도는 float, 보낸 시각은 서버 시간(초, 참가자가 지연만큼 시간을 앞당기는 데 쓴다).
    /// 프로토콜이 바뀌면 <see cref="CoopNetwork.ProtocolVersion"/>을 올린다.
    /// </summary>
    public struct NetWeatherState : INetworkSerializable, IEquatable<NetWeatherState>
    {
        /// <summary>호스트가 한 번이라도 채웠는지(기본값과 구분).</summary>
        public const byte ValidFlag = 1;

        public byte Flags;
        public byte SeasonId;
        public byte WeatherId;
        public float TimeOfDay;
        public float HoursPerSecond;
        public byte Precipitation;
        public byte Wind;
        public byte Cloudiness;
        public byte Wetness;
        public byte SnowCover;
        /// <summary>보낸 때의 서버 시간(초).</summary>
        public double Stamp;

        public bool IsValid => (Flags & ValidFlag) != 0;

        public static NetWeatherState From(in WeatherFrame frame, double stamp) => new()
        {
            Flags = ValidFlag,
            SeasonId = (byte)frame.Season,
            WeatherId = (byte)frame.Weather,
            TimeOfDay = Mathf.Repeat(frame.TimeOfDay, 24f),
            HoursPerSecond = Mathf.Max(0f, frame.HoursPerSecond),
            Precipitation = Quantize(frame.Precipitation),
            Wind = Quantize(frame.Wind),
            Cloudiness = Quantize(frame.Cloudiness),
            Wetness = Quantize(frame.Wetness),
            SnowCover = Quantize(frame.SnowCover),
            Stamp = stamp,
        };

        /// <summary>날씨 상태로 푼다. 모르는 계절·날씨 번호는 봄·맑음으로 본다.</summary>
        public WeatherFrame ToFrame() => new()
        {
            Season = SeasonId <= (byte)Season.Winter ? (Season)SeasonId : Season.Spring,
            Weather = WeatherId <= (byte)WeatherKind.Snow ? (WeatherKind)WeatherId : WeatherKind.Clear,
            TimeOfDay = TimeOfDay,
            HoursPerSecond = HoursPerSecond,
            Precipitation = Dequantize(Precipitation),
            Wind = Dequantize(Wind),
            Cloudiness = Dequantize(Cloudiness),
            Wetness = Dequantize(Wetness),
            SnowCover = Dequantize(SnowCover),
        };

        public static byte Quantize(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
        public static float Dequantize(byte value) => value / 255f;

        /// <summary>세기 값 중 하나라도 다른지(양자화 단위).</summary>
        public bool IntensitiesDiffer(in NetWeatherState other) =>
            Precipitation != other.Precipitation || Wind != other.Wind || Cloudiness != other.Cloudiness ||
            Wetness != other.Wetness || SnowCover != other.SnowCover;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Flags);
            serializer.SerializeValue(ref SeasonId);
            serializer.SerializeValue(ref WeatherId);
            serializer.SerializeValue(ref TimeOfDay);
            serializer.SerializeValue(ref HoursPerSecond);
            serializer.SerializeValue(ref Precipitation);
            serializer.SerializeValue(ref Wind);
            serializer.SerializeValue(ref Cloudiness);
            serializer.SerializeValue(ref Wetness);
            serializer.SerializeValue(ref SnowCover);
            serializer.SerializeValue(ref Stamp);
        }

        public bool Equals(NetWeatherState other) =>
            Flags == other.Flags && SeasonId == other.SeasonId && WeatherId == other.WeatherId &&
            TimeOfDay.Equals(other.TimeOfDay) && HoursPerSecond.Equals(other.HoursPerSecond) &&
            !IntensitiesDiffer(other) && Stamp.Equals(other.Stamp);

        public override bool Equals(object obj) => obj is NetWeatherState other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(SeasonId, WeatherId, TimeOfDay, HoursPerSecond, Precipitation, Stamp);
    }
}
