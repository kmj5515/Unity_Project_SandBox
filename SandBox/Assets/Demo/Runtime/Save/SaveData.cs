using System;
using System.Globalization;
using UnityEngine;
using Weather;

namespace Demo
{
    /// <summary>
    /// 저장 파일 한 개의 내용(JSON). 필드를 더할 때는 기본값으로도 동작하게 하고, 깨지는 변경이면 Version을 올린다.
    /// 옷차림은 DressPreset JSON 문자열을 그대로 담는다(형식은 AvatarDress가 관리).
    /// </summary>
    [Serializable]
    public sealed class SaveData
    {
        public const int CurrentVersion = 1;

        public int Version = CurrentVersion;
        /// <summary>UTC, ISO 8601 왕복 형식("o").</summary>
        public string SavedAtUtc;
        public float PlaySeconds;
        /// <summary>저장한 씬 이름. 불러올 때 이 씬을 연다(없으면 타이틀의 기본 게임 씬).</summary>
        public string Scene;

        public bool HasPlayer;
        public Vector3 PlayerPosition;
        public float PlayerYaw;

        public bool HasWeather;
        public WeatherSnapshot Weather;

        public string OutfitJson;

        /// <summary>저장 시각(현지 시간). 알 수 없으면 DateTime.MinValue.</summary>
        public DateTime SavedAt =>
            DateTime.TryParse(SavedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t)
                ? t.ToLocalTime()
                : DateTime.MinValue;

        public void StampNow() => SavedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

        public string ToJson() => JsonUtility.ToJson(this, true);

        /// <summary>JSON을 읽는다. 비었거나 깨졌거나 더 새 버전에서 만든 파일이면 false와 이유.</summary>
        public static bool TryParse(string json, out SaveData data, out string error)
        {
            data = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "빈 파일";
                return false;
            }
            try
            {
                data = JsonUtility.FromJson<SaveData>(json);
            }
            catch (ArgumentException e)
            {
                error = $"JSON 형식 오류: {e.Message}";
                return false;
            }
            if (data == null || data.Version <= 0)
            {
                data = null;
                error = "저장 데이터가 아님";
                return false;
            }
            if (data.Version > CurrentVersion)
            {
                error = $"더 새 버전(v{data.Version})에서 만든 저장";
                data = null;
                return false;
            }
            return true;
        }
    }
}
