using System;
using System.Collections.Generic;
using System.Linq;
using Audio;
using Audio.Validation;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public sealed class BackgroundMusicTests
    {
        private sealed class RecordingAudio : IAudioService
        {
            public readonly List<string> Calls = new();
            public bool Fail;
            private uint next;

            public AudioPlayback PostEvent(string eventName, GameObject emitter)
            {
                Calls.Add("post " + eventName);
                return Fail ? default : new AudioPlayback(++next);
            }

            public AudioPlayback PostEventIgnoringPause(string eventName, GameObject emitter)
            {
                Calls.Add("post-ignoring-pause " + eventName);
                return Fail ? default : new AudioPlayback(++next);
            }

            public void Stop(AudioPlayback playback, int fadeOutMs = 0) => Calls.Add($"stop {playback.Id} {fadeOutMs}");
            public void StopAll(GameObject emitter) { }
            public void SetSwitch(string group, string value, GameObject emitter) { }
            public void SetState(string group, string value) { }
            public void SetRtpc(string name, float value, GameObject emitter = null) { }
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
        }

        private BackgroundMusic Make(string eventName = BackgroundMusic.VillageEvent)
        {
            var go = new GameObject("Music");
            created.Add(go);
            return BackgroundMusic.Ensure(go, eventName);
        }

        private static Backend KnownBackend(bool ready = true)
        {
            var backend = new Backend { Ready = ready };
            backend.Known.Add(BackgroundMusic.DefaultBank);
            return backend;
        }

        [Test]
        public void StartsOnce_WhenBankReady_IgnoringPause()
        {
            var audio = new RecordingAudio();
            var backend = KnownBackend(ready: false);
            using var banks = new SoundBankManager(backend);
            var music = Make(BackgroundMusic.TitleEvent);
            music.Initialize(audio, banks);

            Assert.IsFalse(music.TryStart(), "뱅크 로딩 중엔 기다린다");
            backend.Ready = true;
            Assert.IsTrue(music.TryStart());
            Assert.IsFalse(music.TryStart(), "이미 틀었으면 다시 틀지 않는다");

            CollectionAssert.AreEqual(new[] { "post-ignoring-pause Play_Music_Title" }, audio.Calls,
                "일시정지에 멈추지 않는다(Game_Paused가 버스만 낮춘다)");
            Assert.IsTrue(music.IsPlaying);
        }

        [Test]
        public void FadeOut_StopsWithFade_AndNeverRestarts()
        {
            var audio = new RecordingAudio();
            using var banks = new SoundBankManager(KnownBackend());
            var music = Make();
            music.Initialize(audio, banks);
            music.TryStart();

            music.FadeOut(500);

            Assert.IsFalse(music.IsPlaying);
            Assert.IsFalse(music.TryStart(), "떠나는 중엔 다시 틀지 않는다");
            CollectionAssert.AreEqual(new[] { "post-ignoring-pause Play_Music_Village", "stop 1 500" }, audio.Calls);
        }

        [Test]
        public void FadeOut_BeforeStart_PreventsStart()
        {
            var audio = new RecordingAudio();
            using var banks = new SoundBankManager(KnownBackend());
            var music = Make();
            music.Initialize(audio, banks);

            music.FadeOut();

            Assert.IsFalse(music.TryStart());
            Assert.IsEmpty(audio.Calls);
        }

        [Test]
        public void MissingBank_IsSilenced()
        {
            var audio = new RecordingAudio();
            using var banks = new SoundBankManager(new Backend());
            var music = Make();
            music.Initialize(audio, banks);

            Assert.IsTrue(music.IsSilenced);
            Assert.IsFalse(music.TryStart());
            Assert.IsEmpty(audio.Calls);
        }

        [Test]
        public void PostFailure_GivesUp()
        {
            var audio = new RecordingAudio { Fail = true };
            using var banks = new SoundBankManager(KnownBackend());
            var music = Make();
            music.Initialize(audio, banks);

            Assert.IsFalse(music.TryStart());
            Assert.IsFalse(music.TryStart());
            Assert.IsTrue(music.IsSilenced);
            Assert.AreEqual(1, audio.Calls.Count, "실패하면 매 프레임 다시 시도하지 않는다");
        }

        [Test]
        public void Ensure_KeepsExistingComponent()
        {
            var music = Make(BackgroundMusic.TitleEvent);
            var again = BackgroundMusic.Ensure(music.gameObject, BackgroundMusic.VillageEvent);

            Assert.AreSame(music, again);
            Assert.AreEqual(BackgroundMusic.TitleEvent, again.PlayEvent, "이미 있으면 이벤트를 바꾸지 않는다");
        }

        [Test]
        public void AudioNames_BankAndEvent()
        {
            var names = Make().AudioNames("t").ToList();
            CollectionAssert.AreEqual(new[] { AudioNameKind.Bank, AudioNameKind.Event }, names.Select(n => n.Kind));
            CollectionAssert.AreEqual(new[] { "Music", "Play_Music_Village" }, names.Select(n => n.Name));
        }
    }
}
