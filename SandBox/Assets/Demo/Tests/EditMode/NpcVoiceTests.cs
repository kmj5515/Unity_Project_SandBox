using System;
using System.Collections.Generic;
using System.Linq;
using Audio;
using Audio.Validation;
using Demo.Pasture;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public sealed class NpcVoiceTests
    {
        private sealed class RecordingAudio : IAudioService
        {
            /// <summary>보낸 순서대로: "rtpc:이름=값" 또는 "post:이름".</summary>
            public readonly List<string> Calls = new();
            public readonly List<GameObject> Targets = new();
            public AudioPlayback PostEvent(string eventName, GameObject emitter)
            {
                Calls.Add("post:" + eventName);
                Targets.Add(emitter);
                return new AudioPlayback((uint)Calls.Count);
            }
            public void Stop(AudioPlayback playback, int fadeOutMs = 0) { }
            public void StopAll(GameObject emitter) { }
            public void SetSwitch(string group, string value, GameObject emitter) { }
            public void SetState(string group, string value) { }
            public void SetRtpc(string name, float value, GameObject emitter = null)
            {
                Calls.Add($"rtpc:{name}={value:0.##}");
                Targets.Add(emitter);
            }
            public void SetAuxSend(string bus, float level, GameObject emitter) { }
        }

        private sealed class Backend : ISoundBankBackend
        {
            public readonly HashSet<string> Known = new();
            public bool Ready = true;
            public void Load(string bank)
            {
                if (!Known.Contains(bank)) throw new KeyNotFoundException($"'{bank}' 없음");
            }
            public void Unload(string bank) { }
            public bool IsReady(string bank) => Ready;
            public event Action<string> LoadFailed { add { } remove { } }
        }

        private readonly List<GameObject> created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in created) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            created.Clear();
            GamePause.ResumeAll();
        }

        private T Make<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            created.Add(go);
            return go.AddComponent<T>();
        }

        private (NpcVoice Voice, RecordingAudio Audio, SoundBankManager Banks) Ready()
        {
            var audio = new RecordingAudio();
            var backend = new Backend();
            backend.Known.Add(NpcVoice.DefaultBank);
            var banks = new SoundBankManager(backend);
            var voice = Make<NpcVoice>("Dialogue");
            voice.Initialize(audio, banks);
            return (voice, audio, banks);
        }

        [Test]
        public void Pacer_SkipsSpacesAndPunctuation()
        {
            var pacer = new VoiceBlipPacer(0f);
            const string text = "안녕! 나는 뭉게.";
            Assert.IsTrue(pacer.OnReveal(text, 0, 1, 0f), "글자");
            Assert.IsFalse(pacer.OnReveal(text, 2, 4, 1f), "'! ' 는 조용하다");
            Assert.IsTrue(pacer.OnReveal(text, 3, 5, 2f), "공백 뒤 글자가 섞여 있으면 낸다");
            Assert.IsFalse(pacer.OnReveal(text, 9, 10, 3f), "마침표");
        }

        [Test]
        public void Pacer_KeepsMinimumInterval_ResetStartsFresh()
        {
            var pacer = new VoiceBlipPacer(0.1f);
            const string text = "가나다라마바사";
            Assert.IsTrue(pacer.OnReveal(text, 0, 1, 0f));
            Assert.IsFalse(pacer.OnReveal(text, 1, 2, 0.05f), "간격 안");
            Assert.IsTrue(pacer.OnReveal(text, 2, 3, 0.1f), "간격이 지나면 다시");

            pacer.Reset();
            Assert.IsTrue(pacer.OnReveal(text, 0, 1, 0.12f), "새 줄은 바로 첫 글자에서");
        }

        [Test]
        public void Pacer_FortyCharsPerSecond_AtMostFourteenBlips()
        {
            var pacer = new VoiceBlipPacer(0.075f);
            string text = new string('가', 40);
            int blips = 0;
            for (int i = 0; i < 40; i++)
                if (pacer.OnReveal(text, i, i + 1, i / 40f)) blips++;
            Assert.That(blips, Is.InRange(10, 14), "1초 40글자라도 1초에 14번을 넘지 않는다");
        }

        [Test]
        public void OnReveal_SendsSpeakerPitchThenPost()
        {
            var (voice, audio, banks) = Ready();
            using (banks)
            {
                Assert.IsTrue(voice.OnReveal(-5f, "어서 와", 0, 1, 0f));
                CollectionAssert.AreEqual(new[] { "rtpc:Voice_Pitch=-5", "post:Play_Npc_Voice" }, audio.Calls);
                Assert.That(audio.Targets, Has.All.EqualTo(voice.gameObject));

                Assert.IsTrue(voice.OnReveal(40f, "어서 와", 1, 2, 1f));
                Assert.AreEqual("rtpc:Voice_Pitch=12", audio.Calls[2], "-12~12반음으로 자른다");
            }
        }

        [Test]
        public void OnReveal_SilentWhilePaused()
        {
            var (voice, audio, banks) = Ready();
            using (banks)
            {
                var owner = new object();
                GamePause.Pause(owner);
                Assert.IsFalse(voice.OnReveal(0f, "가", 0, 1, 0f), "멈춘 동안 쌓였다가 재개 때 한꺼번에 나지 않게");
                GamePause.Resume(owner);
                Assert.IsTrue(voice.OnReveal(0f, "가", 0, 1, 1f));
                Assert.AreEqual(2, audio.Calls.Count);
            }
        }

        [Test]
        public void BankLoadingOrMissing_IsQuiet()
        {
            var audio = new RecordingAudio();
            var backend = new Backend { Ready = false };
            backend.Known.Add(NpcVoice.DefaultBank);
            using var banks = new SoundBankManager(backend);
            var voice = Make<NpcVoice>("Dialogue");
            voice.Initialize(audio, banks);
            Assert.IsFalse(voice.OnReveal(0f, "가", 0, 1, 0f), "로딩 중");

            using var empty = new SoundBankManager(new Backend());
            var missing = Make<NpcVoice>("Dialogue2");
            missing.Initialize(audio, empty);
            Assert.IsTrue(missing.IsSilenced);
            Assert.IsFalse(missing.OnReveal(0f, "가", 0, 1, 0f));
            Assert.IsEmpty(audio.Calls);
        }

        [Test]
        public void AudioNames_BankEventRtpc()
        {
            var names = Make<NpcVoice>("Dialogue").AudioNames("t").ToList();
            CollectionAssert.AreEqual(new[] { AudioNameKind.Bank, AudioNameKind.Event, AudioNameKind.Rtpc }, names.Select(n => n.Kind));
            CollectionAssert.AreEqual(new[] { "UI", "Play_Npc_Voice", "Voice_Pitch" }, names.Select(n => n.Name));
        }

        [Test]
        public void Talker_VoiceFromNameUnlessOverridden()
        {
            Assert.Less(NpcTalker.DefaultVoiceSemitones("덕배 아저씨"), 0f, "아저씨는 낮게");
            Assert.Greater(NpcTalker.DefaultVoiceSemitones("콩이"), NpcTalker.DefaultVoiceSemitones("로즈"), "콩이가 가장 높다");
            Assert.AreEqual(0f, NpcTalker.DefaultVoiceSemitones("모르는 사람"));

            var talker = Make<NpcTalker>("Npc");
            talker.Configure("순덕 할머니", null);
            Assert.AreEqual(NpcTalker.DefaultVoiceSemitones("순덕 할머니"), talker.VoiceSemitones);
            talker.SetVoice(20f);
            Assert.AreEqual(12f, talker.VoiceSemitones, "직접 정하면 그 값(-12~12)");
        }
    }
}
