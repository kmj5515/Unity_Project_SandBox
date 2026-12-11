using System;
using Audio;
using UnityEngine;

namespace Weather
{
    /// <summary>
    /// 씬에 하나 두는 날씨 진행자. WeatherSystem을 들고 매 프레임 흘리고, 소리 서비스가 연결되면 WeatherAudio로 Wwise에 옮긴다.
    /// 화면 연출(WeatherVisuals)과 관리자 화면(WeatherAdminPanel)은 State를 읽고 고칠 뿐이다.
    /// 소리 서비스는 WwiseAudioBootstrap이 Start에서 IAudioClient로 찾아 연결한다(없으면 소리 없이 화면만 돈다).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [DisallowMultipleComponent]
    public sealed class WeatherDirector : MonoBehaviour, IAudioClient
    {
        [Header("시작 상태")]
        [SerializeField] private Season initialSeason = Season.Spring;
        [SerializeField] private WeatherKind initialWeather = WeatherKind.Clear;
        [Range(0f, 24f)] [SerializeField] private float initialTimeOfDay = 10f;
        [Tooltip("실제 1초에 흐르는 게임 시간(시). 0이면 시간이 멈춘다. 0.0167 = 1분/초.")]
        [Min(0f)] [SerializeField] private float hoursPerSecond;

        [SerializeField] private WeatherSettings settings = new();
        [SerializeField] private WeatherAudioNames audioNames = new();

        /// <summary>Wwise에 보낼 이름들(이름 검사용).</summary>
        public WeatherAudioNames AudioNames => audioNames;

        public WeatherSystem State { get; private set; }

        /// <summary>소리 연결 전이면 null.</summary>
        public WeatherAudio Audio { get; private set; }

        /// <summary>번개가 쳤을 때(화면 번쩍임용). State.Lightning과 같지만 State가 다시 만들어져도 유지된다.</summary>
        public event Action<LightningStrike> Lightning;

        /// <summary>
        /// 다른 곳(같이 하기의 호스트)이 정한 날씨를 따라가는지(<see cref="WeatherSystem.IsFollower"/>).
        /// 켜면 번개를 스스로 치지 않고 관리자 화면은 읽기 전용이 된다. State가 아직 없으면 false.
        /// </summary>
        public bool IsFollower
        {
            get => State != null && State.IsFollower;
            set
            {
                if (State != null) State.IsFollower = value;
            }
        }

        /// <summary>정해진 번개를 그대로 친다(소리·번쩍임 포함, 예약 없음). 따라가기에서 받은 번개를 보여 줄 때.</summary>
        public void PlayLightning(LightningStrike strike) => State?.PlayLightning(strike);

        private void Awake()
        {
            State = new WeatherSystem(settings, initialSeason, initialWeather, initialTimeOfDay, Environment.TickCount)
            {
                HoursPerSecond = hoursPerSecond,
            };
            State.Lightning += OnLightning;
        }

        public void Initialize(IAudioService audioService, SoundBankManager bankManager)
        {
            if (audioService == null) return;
            Audio?.Dispose();
            Audio = new WeatherAudio(audioService, bankManager, audioNames, gameObject);
        }

        private void Update()
        {
            if (State == null) return;
            float dt = Time.deltaTime;
            State.Tick(dt);
            Audio?.Update(State, dt);
        }

        private void OnDestroy()
        {
            if (State != null) State.Lightning -= OnLightning;
            Audio?.Dispose();
            Audio = null;
        }

        private void OnLightning(LightningStrike strike)
        {
            Audio?.OnLightning(strike);
            Lightning?.Invoke(strike);
        }
    }
}
