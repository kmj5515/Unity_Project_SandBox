using System;
using System.Collections.Generic;
using System.Linq;
using Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Weather.Tests
{
    public sealed class WeatherAudioTests
    {
        private sealed class RecordingAudio : IAudioService
        {
            public readonly List<string> Calls = new();
            private uint nextId = 1;

            public AudioPlayback PostEvent(string eventName, GameObject emitter)
            {
                var playback = new AudioPlayback(nextId++);
                Calls.Add($"post {eventName} #{playback.Id}");
                return playback;
            }

            public void Stop(AudioPlayback playback, int fadeOutMs = 0) => Calls.Add($"stop #{playback.Id} {fadeOutMs}ms");
            public void StopAll(GameObject emitter) => Calls.Add("stopall");
            public void SetSwitch(string group, string value, GameObject emitter) => Calls.Add($"switch {group}={value}");
            public void SetState(string group, string value) => Calls.Add($"state {group}={value}");
            public void SetRtpc(string name, float value, GameObject emitter = null) => Calls.Add($"rtpc {name}={value:0.##}");
            public void SetAuxSend(string bus, float level, GameObject emitter) => Calls.Add($"aux {bus}");

            public int Count(string prefix) => Calls.Count(c => c.StartsWith(prefix, StringComparison.Ordinal));
        }

        private sealed class Backend : ISoundBankBackend
        {
            public readonly HashSet<string> Known = new() { "Weather" };
            public bool Ready = true;
            public readonly List<string> Log = new();

            public void Load(string bank)
            {
                if (!Known.Contains(bank)) throw new KeyNotFoundException($"'{bank}' 없음");
                Log.Add("load " + bank);
            }

            public void Unload(string bank) => Log.Add("unload " + bank);
            public bool IsReady(string bank) => Ready;
            public event Action<string> LoadFailed { add { } remove { } }
        }

        private static WeatherSystem MakeWeather(WeatherKind weather = WeatherKind.Clear)
            => new(new WeatherSettings(), Season.Autumn, weather, 10f, 3);

        [Test]
        public void FirstUpdateSendsStatesRtpcsAndStartsLoop()
        {
            var audio = new RecordingAudio();
            using var weather = new WeatherAudio(audio, null, new WeatherAudioNames(), null);

            weather.Update(MakeWeather(WeatherKind.Rain), 0.016f);

            CollectionAssert.Contains(audio.Calls, "state Season=Autumn");
            CollectionAssert.Contains(audio.Calls, "state Weather=Rain");
            CollectionAssert.Contains(audio.Calls, "rtpc Rain_Intensity=55");
            CollectionAssert.Contains(audio.Calls, "rtpc Time_Of_Day=10");
            Assert.AreEqual(1, audio.Count("post Play_Weather"));
            Assert.IsTrue(weather.IsLoopPlaying);
        }

        [Test]
        public void SendsOnlyOnMeaningfulChange()
        {
            var audio = new RecordingAudio();
            var system = MakeWeather();
            using var weather = new WeatherAudio(audio, null, new WeatherAudioNames(), null);
            weather.Update(system, 0f);
            audio.Calls.Clear();

            weather.Update(system, 0.016f);
            Assert.IsEmpty(audio.Calls, "바뀐 게 없으면 아무것도 안 보낸다");

            system.SetWeather(WeatherKind.Storm);
            system.Tick(0.01f); // 강수 0 → 0.0017, 기준(0.5/100) 미만
            weather.Update(system, 0.01f);
            CollectionAssert.AreEqual(new[] { "state Weather=Storm" }, audio.Calls);

            audio.Calls.Clear();
            system.Tick(1f);
            weather.Update(system, 1f);
            Assert.AreEqual(1, audio.Count("rtpc Rain_Intensity="));
            Assert.AreEqual(0, audio.Count("post"), "루프는 한 번만");
        }

        [Test]
        public void RainRtpcIsZeroWhileSnowing()
        {
            var audio = new RecordingAudio();
            using var weather = new WeatherAudio(audio, null, new WeatherAudioNames(), null);
            weather.Update(MakeWeather(WeatherKind.Snow), 0f);

            CollectionAssert.Contains(audio.Calls, "rtpc Rain_Intensity=0");
            CollectionAssert.Contains(audio.Calls, "rtpc Snow_Cover=100");
        }

        [Test]
        public void TimeRtpcWrapsWithoutResendingAtMidnight()
        {
            var audio = new RecordingAudio();
            var system = MakeWeather();
            system.SetTimeOfDay(23.99f);
            using var weather = new WeatherAudio(audio, null, new WeatherAudioNames(), null);
            weather.Update(system, 0f);
            audio.Calls.Clear();

            system.SetTimeOfDay(0.01f); // 0.02시 차이
            weather.Update(system, 0f);
            Assert.AreEqual(0, audio.Count("rtpc Time_Of_Day"));
        }

        [Test]
        public void ThunderArrivesAfterSoundDelayWithDistance()
        {
            var audio = new RecordingAudio();
            var system = MakeWeather();
            using var weather = new WeatherAudio(audio, null, new WeatherAudioNames(), null);
            weather.Update(system, 0f);
            audio.Calls.Clear();

            weather.OnLightning(new LightningStrike(0.686f)); // 2초 뒤
            weather.Update(system, 1.5f);
            Assert.AreEqual(0, audio.Count("post Play_Thunder"));
            Assert.AreEqual(1, weather.PendingThunderCount);

            weather.Update(system, 0.6f);
            int rtpc = audio.Calls.IndexOf("rtpc Thunder_Distance=0.69");
            int post = audio.Calls.FindIndex(c => c.StartsWith("post Play_Thunder", StringComparison.Ordinal));
            Assert.GreaterOrEqual(rtpc, 0);
            Assert.Greater(post, rtpc, "거리를 먼저 맞추고 재생");
            Assert.AreEqual(0, weather.PendingThunderCount);
        }

        [Test]
        public void WaitsForBankBeforePostingEvents()
        {
            var audio = new RecordingAudio();
            var backend = new Backend { Ready = false };
            var banks = new SoundBankManager(backend);
            var system = MakeWeather();
            var weather = new WeatherAudio(audio, banks, new WeatherAudioNames(), null);

            weather.OnLightning(new LightningStrike(0f));
            weather.Update(system, 0.1f);
            Assert.AreEqual(0, audio.Count("post"));
            Assert.Greater(audio.Count("state"), 0, "State·RTPC는 뱅크와 관계없이 보낸다");

            backend.Ready = true;
            weather.Update(system, 0.1f);
            Assert.AreEqual(1, audio.Count("post Play_Weather"));
            Assert.AreEqual(1, audio.Count("post Play_Thunder"));

            weather.Dispose();
            CollectionAssert.Contains(audio.Calls, "stop #1 2000ms");
            Assert.AreEqual(0, banks.GetRefCount("Weather"));
        }

        [Test]
        public void MissingBankSilencesWithOneWarning()
        {
            var audio = new RecordingAudio();
            var backend = new Backend();
            backend.Known.Clear();
            var banks = new SoundBankManager(backend);

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("날씨 뱅크 'Weather'"));
            using var weather = new WeatherAudio(audio, banks, new WeatherAudioNames(), null);
            var system = MakeWeather(WeatherKind.Storm);
            weather.OnLightning(new LightningStrike(0f));
            weather.Update(system, 1f);

            Assert.IsTrue(weather.Silenced);
            Assert.IsEmpty(audio.Calls);
        }

        [Test]
        public void EmptyNamesAreSkipped()
        {
            var audio = new RecordingAudio();
            var names = new WeatherAudioNames { LoopEvent = "", WindRtpc = "", SeasonState = "" };
            using var weather = new WeatherAudio(audio, null, names, null);
            weather.Update(MakeWeather(), 0f);

            Assert.AreEqual(0, audio.Count("post"));
            Assert.AreEqual(0, audio.Count("rtpc Wind"));
            Assert.AreEqual(0, audio.Count("state Season"));
        }
    }
}
