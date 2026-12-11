using System;
using System.Collections.Generic;
using Audio;
using Audio.Validation;
using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>
    /// 동물마다 언제 울지 정하는 시계. 사운드 엔진을 모르는 순수 로직이라 테스트로 확인한다.
    ///   한 번 울면 다음 울음까지 [min, max]초 중 무작위로 기다린다.
    ///   처음엔 [0, max]초 중 무작위라 한꺼번에 울지 않고, 처음 몇 초 안에 누군가는 운다.
    ///   방금 다른 동물이 울었으면(minGap초 안) 울 차례가 와도 조금 미룬다(겹쳐서 울지 않게).
    /// </summary>
    public sealed class BleatSchedule
    {
        private readonly System.Random rng;
        private readonly List<float> timers = new();
        private float sinceLast = float.PositiveInfinity;

        public BleatSchedule(float minInterval, float maxInterval, float minGap, int seed)
        {
            MinInterval = Mathf.Max(0.1f, Mathf.Min(minInterval, maxInterval));
            MaxInterval = Mathf.Max(MinInterval, maxInterval);
            MinGap = Mathf.Max(0f, minGap);
            rng = new System.Random(seed);
        }

        public float MinInterval { get; }
        public float MaxInterval { get; }
        public float MinGap { get; }
        public int Count => timers.Count;

        /// <summary>i번 동물이 울 때까지 남은 초.</summary>
        public float TimeLeft(int i) => timers[i];

        /// <summary>시간을 흘리고 이번에 울 동물 번호를 due에 넣는다(한 번에 최대 하나). 동물 수가 바뀌면 맞춰 늘리고 줄인다.</summary>
        public void Tick(float deltaTime, int count, List<int> due)
        {
            due.Clear();
            while (timers.Count < count) timers.Add(Range(0f, MaxInterval));
            if (timers.Count > count) timers.RemoveRange(count, timers.Count - count);
            if (deltaTime <= 0f) return;

            sinceLast += deltaTime;
            for (int i = 0; i < timers.Count; i++)
            {
                timers[i] -= deltaTime;
                if (timers[i] > 0f) continue;
                if (due.Count > 0 || sinceLast < MinGap)
                {
                    // 다른 울음과 겹친다: 잠깐 미룬다.
                    timers[i] = Range(MinGap * 0.5f, MinGap * 1.5f) + 0.1f;
                    continue;
                }
                due.Add(i);
                sinceLast = 0f;
                timers[i] = Range(MinInterval, MaxInterval);
            }
        }

        private float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
    }

    /// <summary>
    /// 목장 소리. 울타리(<see cref="PastureArea"/>) 하나에 하나 붙어서 안의 양·염소가 가끔 따로따로 울게 한다.
    /// 소리는 동물 위치에서 나는 3D 이벤트(Wwise Pasture 뱅크의 Play_Sheep_Baa, 25 m 감쇠)다.
    /// 울기 직전에 그 동물 기준 RTPC Bleat_Pitch(반음)를 보낸다: 염소(이름에 "Goat")는 더 높게, 양은 0.
    /// PastureArea가 Awake에서 스스로 붙이고, Wwise 부트스트랩이 Start에서 Initialize한다.
    /// 오디오 서비스가 없거나 뱅크가 아직 없으면(Wwise에서 생성 전) 로그 한 줄 뒤 조용히 아무것도 하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PastureSounds : MonoBehaviour, IAudioClient
    {
        public const string DefaultBank = "Pasture";
        public const string DefaultBleatEvent = "Play_Sheep_Baa";
        public const string DefaultPitchRtpc = "Bleat_Pitch";
        public const float DefaultGoatSemitones = 4f;

        [SerializeField] private string bank = DefaultBank;
        [SerializeField] private string bleatEvent = DefaultBleatEvent;
        [Tooltip("울음 높이 RTPC(반음, -12~12). 비우면 보내지 않는다.")]
        [SerializeField] private string pitchRtpc = DefaultPitchRtpc;
        [Tooltip("염소(오브젝트 이름에 Goat) 울음 높이(반음)")]
        [SerializeField, Range(-12f, 12f)] private float goatSemitones = DefaultGoatSemitones;
        [Tooltip("양 울음 높이(반음)")]
        [SerializeField, Range(-12f, 12f)] private float sheepSemitones;
        [Tooltip("한 마리가 울고 다시 울 때까지 걸리는 시간(초) 범위")]
        [SerializeField, Min(0.5f)] private float minInterval = 6f;
        [SerializeField, Min(0.5f)] private float maxInterval = 15f;
        [Tooltip("다른 동물이 운 뒤 이 시간(초) 안에는 울지 않는다")]
        [SerializeField, Min(0f)] private float minGap = 1.2f;
        [Tooltip("0이면 실행할 때마다 다르게 운다.")]
        [SerializeField] private int seed;

        private IAudioService audioService;
        private ISoundBankHandle handle;
        private BleatSchedule schedule;
        private PastureArea area;
        private bool silenced;
        private readonly List<int> due = new();
        private readonly List<GameObject> emitters = new();

        /// <summary>뱅크를 못 올려 소리를 끈 상태.</summary>
        public bool IsSilenced => silenced;
        public string BleatEvent => bleatEvent;
        public string PitchRtpc => pitchRtpc;
        public BleatSchedule Schedule => schedule ??= new BleatSchedule(minInterval, maxInterval, minGap,
            seed != 0 ? seed : Environment.TickCount ^ GetInstanceID());

        public void Configure(float newMinInterval, float newMaxInterval, float newMinGap, int newSeed)
        {
            minInterval = newMinInterval;
            maxInterval = newMaxInterval;
            minGap = newMinGap;
            seed = newSeed;
            schedule = null;
        }

        public void Initialize(IAudioService service, SoundBankManager bankManager)
        {
            audioService = service;
            silenced = false;
            handle?.Dispose();
            handle = null;
            if (service == null || bankManager == null || string.IsNullOrEmpty(bank)) return;
            try
            {
                handle = bankManager.Acquire(bank);
            }
            catch (Exception e)
            {
                silenced = true;
                Debug.Log($"[PastureSounds] '{bank}' 뱅크가 없어 목장 소리를 끕니다(Wwise에서 사운드뱅크를 생성하면 납니다). {e.Message}", this);
            }
        }

        private void Update()
        {
            if (audioService == null || silenced) return;
            if (area == null) area = GetComponent<PastureArea>();
            if (area == null) return;
            emitters.Clear();
            foreach (var a in area.Animals)
                if (a != null) emitters.Add(a.gameObject);
            Tick(Time.deltaTime, emitters);
        }

        /// <summary>시간을 흘리고 차례가 된 동물 위치에서 울음을 낸다. 몇 번 냈는지 돌려준다.</summary>
        public int Tick(float deltaTime, IReadOnlyList<GameObject> animals)
        {
            if (audioService == null || silenced || animals == null || string.IsNullOrEmpty(bleatEvent)) return 0;
            if (handle != null && !handle.IsReady) return 0; // 뱅크 로딩 중
            Schedule.Tick(deltaTime, animals.Count, due);
            int posted = 0;
            foreach (int i in due)
            {
                var animal = animals[i];
                if (animal == null || !animal.activeInHierarchy) continue;
                if (!string.IsNullOrEmpty(pitchRtpc)) audioService.SetRtpc(pitchRtpc, SemitonesFor(animal), animal);
                audioService.PostEvent(bleatEvent, animal);
                posted++;
            }
            return posted;
        }

        /// <summary>그 동물의 울음 높이(반음). 이름에 "Goat"가 있으면 염소.</summary>
        public float SemitonesFor(GameObject animal) => IsGoat(animal) ? goatSemitones : sheepSemitones;

        public static bool IsGoat(GameObject animal) =>
            animal != null && animal.name.IndexOf("Goat", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>이름 검사용(뱅크, 이벤트, RTPC).</summary>
        public IEnumerable<AudioNameReference> AudioNames(string source)
        {
            if (!string.IsNullOrEmpty(bank)) yield return new AudioNameReference(AudioNameKind.Bank, bank, source);
            if (!string.IsNullOrEmpty(bleatEvent)) yield return new AudioNameReference(AudioNameKind.Event, bleatEvent, source);
            if (!string.IsNullOrEmpty(pitchRtpc)) yield return new AudioNameReference(AudioNameKind.Rtpc, pitchRtpc, source);
        }

        private void OnDestroy()
        {
            handle?.Dispose();
            handle = null;
        }

        /// <summary>go에 없으면 붙인다. 씬 로드 중(Awake) 붙이면 Wwise 부트스트랩이 Start에서 초기화해 준다.</summary>
        public static PastureSounds Ensure(GameObject go) =>
            go.TryGetComponent<PastureSounds>(out var sounds) ? sounds : go.AddComponent<PastureSounds>();
    }
}
