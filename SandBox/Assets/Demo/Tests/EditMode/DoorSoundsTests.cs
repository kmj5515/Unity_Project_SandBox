using System;
using System.Collections.Generic;
using System.Linq;
using Audio;
using Audio.Validation;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public sealed class DoorSoundsTests
    {
        private sealed class RecordingAudio : IAudioService
        {
            public readonly List<(string Event, GameObject Emitter)> Posts = new();
            public AudioPlayback PostEvent(string eventName, GameObject emitter)
            {
                Posts.Add((eventName, emitter));
                return new AudioPlayback((uint)Posts.Count);
            }
            public void Stop(AudioPlayback playback, int fadeOutMs = 0) { }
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

        private DoorSounds Make()
        {
            var go = new GameObject("Player");
            created.Add(go);
            return go.AddComponent<DoorSounds>();
        }

        [Test]
        public void OpenAndClose_PostFromPlayer()
        {
            var audio = new RecordingAudio();
            var backend = new Backend();
            backend.Known.Add(DoorSounds.DefaultBank);
            using var banks = new SoundBankManager(backend);
            var sounds = Make();
            sounds.Initialize(audio, banks);

            Assert.IsTrue(sounds.PlayOpen());
            Assert.IsTrue(sounds.PlayClose());

            CollectionAssert.AreEqual(new[] { DoorSounds.DefaultOpenEvent, DoorSounds.DefaultCloseEvent }, audio.Posts.Select(p => p.Event));
            Assert.That(audio.Posts.Select(p => p.Emitter), Has.All.EqualTo(sounds.gameObject), "플레이어에서 낸다(존 리버브를 받게)");
        }

        [Test]
        public void BankLoading_SkipsUntilReady()
        {
            var audio = new RecordingAudio();
            var backend = new Backend { Ready = false };
            backend.Known.Add(DoorSounds.DefaultBank);
            using var banks = new SoundBankManager(backend);
            var sounds = Make();
            sounds.Initialize(audio, banks);

            Assert.IsFalse(sounds.PlayOpen(), "로딩 중엔 건너뛴다");
            backend.Ready = true;
            Assert.IsTrue(sounds.PlayOpen());
            Assert.AreEqual(1, audio.Posts.Count);
        }

        [Test]
        public void MissingBank_IsSilenced()
        {
            var audio = new RecordingAudio();
            using var banks = new SoundBankManager(new Backend());
            var sounds = Make();
            sounds.Initialize(audio, banks);

            Assert.IsTrue(sounds.IsSilenced);
            Assert.IsFalse(sounds.PlayOpen());
            Assert.IsFalse(sounds.PlayClose());
            Assert.IsEmpty(audio.Posts);
        }

        [Test]
        public void WithoutAudioService_DoesNothing()
        {
            var sounds = Make();
            Assert.IsFalse(sounds.PlayOpen());
            Assert.IsFalse(sounds.PlayClose());
        }

        [Test]
        public void AudioNames_BankAndBothEvents()
        {
            var names = Make().AudioNames("t").ToList();
            CollectionAssert.AreEqual(new[] { AudioNameKind.Bank, AudioNameKind.Event, AudioNameKind.Event }, names.Select(n => n.Kind));
            CollectionAssert.AreEqual(new[] { "Player", "Play_Door_Open", "Play_Door_Close" }, names.Select(n => n.Name));
        }
    }
}
