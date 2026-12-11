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
    public sealed class PastureSoundsTests
    {
        private sealed class RecordingAudio : IAudioService
        {
            public readonly List<(string Event, GameObject Emitter)> Posts = new();
            /// <summary>보낸 순서대로: RTPC는 "rtpc:이름=값", 이벤트는 "post:이름"(대상 오브젝트와 함께).</summary>
            public readonly List<(string What, GameObject Target)> Calls = new();
            public AudioPlayback PostEvent(string eventName, GameObject emitter)
            {
                Posts.Add((eventName, emitter));
                Calls.Add(("post:" + eventName, emitter));
                return new AudioPlayback((uint)Posts.Count);
            }
            public void Stop(AudioPlayback playback, int fadeOutMs = 0) { }
            public void StopAll(GameObject emitter) { }
            public void SetSwitch(string group, string value, GameObject emitter) { }
            public void SetState(string group, string value) { }
            public void SetRtpc(string name, float value, GameObject emitter = null) =>
                Calls.Add(($"rtpc:{name}={value:0.##}", emitter));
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

        private GameObject Make(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go;
        }

        private List<GameObject> Animals(int n) => Enumerable.Range(0, n).Select(i => Make("Sheep " + i)).ToList();

        [Test]
        public void Schedule_EachAnimalWaitsWithinInterval_AndNeverTwoAtOnce()
        {
            var schedule = new BleatSchedule(6f, 15f, 1.2f, 42);
            var due = new List<int>();
            var last = new Dictionary<int, float>();
            var gaps = new List<float>();
            float time = 0f, lastAny = float.NegativeInfinity;
            const float dt = 0.05f;
            for (int step = 0; step < 20 * 60 * 10; step++) // 10분
            {
                time += dt;
                schedule.Tick(dt, 5, due);
                Assert.LessOrEqual(due.Count, 1, "한 번에 둘 이상 울면 안 된다");
                foreach (int i in due)
                {
                    Assert.GreaterOrEqual(time - lastAny, 1.2f - 1e-3f, "다른 울음과 너무 가깝다");
                    lastAny = time;
                    if (last.TryGetValue(i, out float t)) gaps.Add(time - t);
                    last[i] = time;
                }
            }
            Assert.AreEqual(5, last.Count, "다섯 마리 모두 한 번은 운다");
            Assert.That(gaps, Is.Not.Empty);
            // 겹침을 피하느라 조금 미뤄질 수는 있지만 최소 간격보다 빨리 울지는 않는다.
            Assert.GreaterOrEqual(gaps.Min(), 6f - dt);
            Assert.LessOrEqual(gaps.Average(), 15f);
        }

        [Test]
        public void Schedule_FirstBleatsAreStaggered()
        {
            var schedule = new BleatSchedule(6f, 15f, 0f, 7);
            schedule.Tick(0f, 6, new List<int>());
            var firsts = Enumerable.Range(0, 6).Select(schedule.TimeLeft).ToList();
            Assert.That(firsts, Has.All.InRange(0f, 15f));
            Assert.Greater(firsts.Max() - firsts.Min(), 1f, "처음부터 다 같이 울면 안 된다");
        }

        [Test]
        public void Schedule_FollowsAnimalCount()
        {
            var schedule = new BleatSchedule(6f, 15f, 1f, 1);
            var due = new List<int>();
            schedule.Tick(0.1f, 4, due);
            Assert.AreEqual(4, schedule.Count);
            schedule.Tick(0.1f, 2, due);
            Assert.AreEqual(2, schedule.Count);
            Assert.That(due, Has.All.LessThan(2));
        }

        [Test]
        public void Sounds_PostEventAtAnimal()
        {
            var audio = new RecordingAudio();
            var sounds = Make("Pasture").AddComponent<PastureSounds>();
            sounds.Configure(6f, 15f, 1.2f, 3);
            sounds.Initialize(audio, null);
            var animals = Animals(3);
            for (int i = 0; i < 60 * 20; i++) sounds.Tick(1f / 60f, animals); // 20초
            Assert.That(audio.Posts, Is.Not.Empty);
            Assert.That(audio.Posts.Select(p => p.Event), Has.All.EqualTo(PastureSounds.DefaultBleatEvent));
            Assert.That(audio.Posts.Select(p => p.Emitter), Has.All.Matches<GameObject>(animals.Contains));
        }

        [Test]
        public void Sounds_GoatIsHigher_PitchSentToThatAnimalFirst()
        {
            var audio = new RecordingAudio();
            var sounds = Make("Pasture").AddComponent<PastureSounds>();
            sounds.Configure(1f, 2f, 0f, 11);
            sounds.Initialize(audio, null);
            var sheep = Make("SK_Sheep_white");
            var goat = Make("SK_Goat_white");
            var animals = new List<GameObject> { sheep, goat };
            for (int i = 0; i < 200; i++) sounds.Tick(0.1f, animals);

            Assert.That(audio.Posts.Select(p => p.Emitter), Has.Member(sheep).And.Member(goat));
            for (int i = 0; i < audio.Calls.Count; i++)
            {
                if (!audio.Calls[i].What.StartsWith("post:")) continue;
                Assert.Greater(i, 0, "울기 전에 높이를 먼저 보낸다");
                var target = audio.Calls[i].Target;
                string expected = target == goat ? "rtpc:Bleat_Pitch=4" : "rtpc:Bleat_Pitch=0";
                Assert.AreEqual((expected, target), audio.Calls[i - 1], "바로 앞에 그 동물 기준 높이");
            }
        }

        [TestCase("SK_Goat_white", true)]
        [TestCase("goat (1)", true)]
        [TestCase("SK_Sheep_cream", false)]
        public void IsGoat_ByName(string name, bool expected) => Assert.AreEqual(expected, PastureSounds.IsGoat(Make(name)));

        [Test]
        public void AudioNames_IncludePitchRtpc()
        {
            var sounds = Make("Pasture").AddComponent<PastureSounds>();
            var names = sounds.AudioNames("test").ToList();
            Assert.That(names.Select(n => (n.Kind, n.Name)), Has.Member((AudioNameKind.Rtpc, PastureSounds.DefaultPitchRtpc)));
        }

        [Test]
        public void Sounds_MissingBank_IsSilent()
        {
            var audio = new RecordingAudio();
            using var banks = new SoundBankManager(new Backend());
            var sounds = Make("Pasture").AddComponent<PastureSounds>();
            sounds.Initialize(audio, banks);
            Assert.IsTrue(sounds.IsSilenced);
            Assert.AreEqual(0, sounds.Tick(60f, Animals(3)));
            Assert.That(audio.Posts, Is.Empty);
        }

        [Test]
        public void Sounds_WaitsForBankToLoad()
        {
            var audio = new RecordingAudio();
            var backend = new Backend { Ready = false };
            backend.Known.Add(PastureSounds.DefaultBank);
            using var banks = new SoundBankManager(backend);
            var sounds = Make("Pasture").AddComponent<PastureSounds>();
            sounds.Configure(1f, 2f, 0f, 5);
            sounds.Initialize(audio, banks);
            var animals = Animals(2);
            for (int i = 0; i < 100; i++) sounds.Tick(0.1f, animals);
            Assert.That(audio.Posts, Is.Empty, "뱅크가 올라오기 전엔 울지 않는다");

            backend.Ready = true;
            for (int i = 0; i < 100; i++) sounds.Tick(0.1f, animals);
            Assert.That(audio.Posts, Is.Not.Empty);
        }

        [Test]
        public void Sounds_NoAudioService_DoesNothing()
        {
            var sounds = Make("Pasture").AddComponent<PastureSounds>();
            Assert.AreEqual(0, sounds.Tick(60f, Animals(2)));
        }

        [Test]
        public void Sounds_InactiveAnimal_StaysQuiet()
        {
            var audio = new RecordingAudio();
            var sounds = Make("Pasture").AddComponent<PastureSounds>();
            sounds.Configure(1f, 2f, 0f, 9);
            sounds.Initialize(audio, null);
            var animals = Animals(1);
            animals[0].SetActive(false);
            for (int i = 0; i < 100; i++) sounds.Tick(0.1f, animals);
            Assert.That(audio.Posts, Is.Empty);
        }
    }
}
