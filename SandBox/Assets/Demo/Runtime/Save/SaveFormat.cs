using System;
using Weather;

namespace Demo
{
    /// <summary>저장 슬롯을 화면에 보여 줄 때 쓰는 문구.</summary>
    public static class SaveFormat
    {
        public static string SlotName(string slot)
        {
            if (slot == SaveStore.AutoSlot) return "자동 저장";
            if (slot != null && slot.StartsWith("slot") && int.TryParse(slot.Substring(4), out int n)) return $"슬롯 {n}";
            return slot;
        }

        /// <summary>"1시간 05분", "12분", "1분 미만".</summary>
        public static string PlayTime(float seconds)
        {
            int minutes = (int)(Math.Max(0f, seconds) / 60f);
            if (minutes < 1) return "1분 미만";
            if (minutes < 60) return $"{minutes}분";
            return $"{minutes / 60}시간 {minutes % 60:00}분";
        }

        /// <summary>"2026-12-10 15:30 · 1시간 05분 · 봄 · 맑음"</summary>
        public static string Summary(SaveData data)
        {
            if (data == null) return "비어 있음";
            string when = data.SavedAt == DateTime.MinValue ? "시각 모름" : data.SavedAt.ToString("yyyy-MM-dd HH:mm");
            string text = $"{when} · {PlayTime(data.PlaySeconds)}";
            if (data.HasWeather) text += $" · {SeasonLabel(data.Weather.Season)} · {WeatherLabel(data.Weather.Weather)}";
            return text;
        }

        private static string SeasonLabel(string name) =>
            Enum.TryParse(name, out Season s) && Enum.IsDefined(typeof(Season), s) ? WeatherLabels.Of(s) : name;

        private static string WeatherLabel(string name) =>
            Enum.TryParse(name, out WeatherKind w) && Enum.IsDefined(typeof(WeatherKind), w) ? WeatherLabels.Of(w) : name;
    }
}
