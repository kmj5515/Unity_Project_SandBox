using System;
using System.Collections.Generic;
using Audio;
using UnityEngine;

namespace Weather
{
    /// <summary>Wwise 프로젝트에 만들 이름들. 비우면 그 항목은 보내지 않는다.</summary>
    [Serializable]
    public sealed class WeatherAudioNames
    {
        [Tooltip("날씨 소리가 든 뱅크. 레지스트리에 없으면(아직 Wwise에 안 만듦) 날씨 소리를 통째로 끈다.")]
        public string Bank = "Weather";

        [Header("State (전역)")]
        public string SeasonState = "Season";
        public string WeatherState = "Weather";

        [Header("이벤트")]
        [Tooltip("시작할 때 한 번 재생하는 날씨 루프. 비·바람 세기는 RTPC로, 날씨 종류는 State로 바뀐다.")]
        public string LoopEvent = "Play_Weather";
        [Min(0)] public int LoopFadeOutMs = 2000;
        public string ThunderEvent = "Play_Thunder";

        [Header("RTPC (전역). 세기는 0~100, 시간은 0~24, 천둥 거리는 km")]
        public string RainRtpc = "Rain_Intensity";
        public string WindRtpc = "Wind_Intensity";
        public string WetnessRtpc = "Ground_Wetness";
        public string SnowRtpc = "Snow_Cover";
        public string TimeRtpc = "Time_Of_Day";
        public string ThunderDistanceRtpc = "Thunder_Distance";
    }

    /// <summary>
    /// WeatherSystem 상태를 사운드 엔진에 옮긴다. MonoBehaviour가 아니어서 가짜 IAudioService로 테스트한다.
    ///   State: 계절·날씨가 바뀔 때만 보낸다.
    ///   RTPC: 지난번 보낸 값과 충분히 다를 때만 보낸다(세기 0.5, 시간 0.05시 = 3분).
    ///   루프: 뱅크가 다 올라온 뒤 한 번 재생, Dispose에서 페이드 아웃.
    ///   천둥: 번개 거리 ÷ 소리 속도만큼 기다렸다가 거리 RTPC를 맞추고 재생.
    ///   뱅크가 레지스트리에 없으면(Wwise 저작 전) 경고 한 번 뒤 아무것도 보내지 않는다(Silenced).
    /// </summary>
    public sealed class WeatherAudio : IDisposable
    {
        public const float IntensityEpsilon = 0.5f;
        public const float HoursEpsilon = 0.05f;

        private readonly IAudioService audio;
        private readonly WeatherAudioNames names;
        private readonly GameObject emitter;
        private readonly ISoundBankHandle bank;
        private readonly Dictionary<string, float> sentRtpcs = new();
        private readonly List<PendingThunder> thunders = new();

        private string sentSeason;
        private string sentWeather;
        private AudioPlayback loop;
        private bool loopStarted;
        private bool disposed;

        private struct PendingThunder
        {
            public float Remaining;
            public float DistanceKm;
        }

        /// <param name="banks">null이면 뱅크를 관리하지 않고 바로 보낸다.</param>
        /// <param name="emitter">루프와 천둥을 낼 오브젝트. 날씨 소리는 2D라 위치는 상관없다.</param>
        public WeatherAudio(IAudioService audio, SoundBankManager banks, WeatherAudioNames names, GameObject emitter)
        {
            this.audio = audio ?? throw new ArgumentNullException(nameof(audio));
            this.names = names ?? new WeatherAudioNames();
            this.emitter = emitter;

            if (banks != null && !string.IsNullOrEmpty(this.names.Bank))
            {
                try
                {
                    bank = banks.Acquire(this.names.Bank);
                }
                catch (Exception e)
                {
                    Silenced = true;
                    Debug.LogWarning($"[Weather] 날씨 뱅크 '{this.names.Bank}'를 올리지 못해 날씨 소리를 끕니다. " +
                                     $"Wwise 프로젝트에 날씨 소리를 만들고 뱅크를 생성하세요. ({e.Message})");
                }
            }
        }

        /// <summary>뱅크를 못 올려서 아무것도 보내지 않는 상태.</summary>
        public bool Silenced { get; }

        public bool IsBankReady => bank == null || bank.IsReady;
        public bool IsLoopPlaying => loop.IsValid;
        public string SentSeason => sentSeason;
        public string SentWeather => sentWeather;
        public int PendingThunderCount => thunders.Count;
        public WeatherAudioNames Names => names;

        /// <summary>마지막으로 보낸 RTPC 값(관리자 화면 표시용).</summary>
        public IReadOnlyDictionary<string, float> SentRtpcs => sentRtpcs;

        public void Update(WeatherSystem weather, float deltaTime)
        {
            if (disposed) throw new ObjectDisposedException(nameof(WeatherAudio));
            if (Silenced || weather == null) return;

            SendState(names.SeasonState, weather.Season.ToString(), ref sentSeason);
            SendState(names.WeatherState, weather.Weather.ToString(), ref sentWeather);

            SendRtpc(names.RainRtpc, weather.IsRaining ? weather.Precipitation * 100f : 0f, IntensityEpsilon);
            SendRtpc(names.WindRtpc, weather.Wind * 100f, IntensityEpsilon);
            SendRtpc(names.WetnessRtpc, weather.Wetness * 100f, IntensityEpsilon);
            SendRtpc(names.SnowRtpc, weather.SnowCover * 100f, IntensityEpsilon);
            SendRtpc(names.TimeRtpc, weather.TimeOfDay, HoursEpsilon, wraps: 24f);

            // 이벤트는 뱅크가 메모리에 있어야 재생된다.
            if (!IsBankReady) return;

            if (!loopStarted && !string.IsNullOrEmpty(names.LoopEvent))
            {
                loopStarted = true;
                loop = audio.PostEvent(names.LoopEvent, emitter);
            }

            for (int i = thunders.Count - 1; i >= 0; i--)
            {
                var thunder = thunders[i];
                thunder.Remaining -= deltaTime;
                if (thunder.Remaining > 0f)
                {
                    thunders[i] = thunder;
                    continue;
                }
                thunders.RemoveAt(i);
                if (!string.IsNullOrEmpty(names.ThunderDistanceRtpc))
                    audio.SetRtpc(names.ThunderDistanceRtpc, thunder.DistanceKm);
                audio.PostEvent(names.ThunderEvent, emitter);
            }
        }

        /// <summary>번개를 받아 천둥을 예약한다. 다음 Update들에서 지연이 지나면 재생된다.</summary>
        public void OnLightning(LightningStrike strike)
        {
            if (disposed || Silenced || string.IsNullOrEmpty(names.ThunderEvent)) return;
            thunders.Add(new PendingThunder { Remaining = strike.ThunderDelaySeconds, DistanceKm = strike.DistanceKm });
        }

        /// <summary>루프를 줄여 멈추고 뱅크를 놓는다. 예약된 천둥은 버린다.</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (loop.IsValid) audio.Stop(loop, names.LoopFadeOutMs);
            loop = AudioPlayback.Invalid;
            thunders.Clear();
            bank?.Dispose();
        }

        private void SendState(string group, string value, ref string sent)
        {
            if (string.IsNullOrEmpty(group) || value == sent) return;
            sent = value;
            audio.SetState(group, value);
        }

        private void SendRtpc(string name, float value, float epsilon, float wraps = 0f)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (sentRtpcs.TryGetValue(name, out float last))
            {
                float delta = Mathf.Abs(value - last);
                if (wraps > 0f) delta = Mathf.Min(delta, wraps - delta);
                // 끝값(0, 100)에 닿을 때는 작은 차이라도 보내 정확히 멈추게 한다.
                bool reachesEnd = value != last && (value <= 0f || value >= 100f);
                if (delta < epsilon && !reachesEnd) return;
            }
            sentRtpcs[name] = value;
            audio.SetRtpc(name, value);
        }
    }
}
