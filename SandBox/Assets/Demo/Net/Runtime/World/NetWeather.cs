using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weather;

namespace Demo.Net
{
    /// <summary>
    /// 방의 날씨·계절·시간을 호스트 기준으로 맞춘다. <see cref="NetWorld"/>와 같은 오브젝트에 있다(프리팹 생성기가 붙인다).
    ///   호스트: 씬의 WeatherDirector 상태를 떠서 <see cref="WorldWeatherSync.ShouldSend"/>가 허락할 때 NetworkVariable로 보낸다.
    ///           번개가 치면 참가자에게 그대로 보낸다(<see cref="LightningRpc"/>).
    ///   참가자: WeatherDirector를 따라가기(IsFollower)로 두고, 받을 때마다 Follow로 맞춘다(처음 한 번은 바로, 그다음은 부드럽게).
    ///           스스로 번개를 치지 않고, 관리자 화면은 읽기 전용이 된다.
    /// 게임 씬은 네트워크가 시작된 뒤에 열리고 씬마다 WeatherDirector가 바뀌므로, 씬이 열릴 때와 없을 때 주기적으로 다시 찾는다.
    /// 혼자 할 때는 이 오브젝트가 없으므로 아무것도 하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetWeather : NetworkBehaviour
    {
        /// <summary>WeatherDirector가 없을 때 다시 찾는 간격(초, 실제 시간).</summary>
        public const float SearchInterval = 0.5f;

        private readonly NetworkVariable<NetWeatherState> state = new(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private WeatherDirector director;
        private bool followed;        // 참가자: 지금 director에 한 번이라도 맞췄는지(처음은 바로 맞춘다)
        private int foundFrame;
        private float nextSearch;
        private NetWeatherState lastSent;
        private float lastSentTime;

        /// <summary>마지막으로 받은(호스트는 보낸) 날씨.</summary>
        public NetWeatherState State => state.Value;

        /// <summary>지금 맞추고 있는 씬의 날씨 진행자(없으면 null).</summary>
        public WeatherDirector Director => director != null ? director : null;

        public override void OnNetworkSpawn()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            if (!IsServer) state.OnValueChanged += OnStateChanged;
            nextSearch = 0f;
            TryFindDirector();
        }

        public override void OnNetworkDespawn()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            state.OnValueChanged -= OnStateChanged;
            Release();
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (director == null && !TryFindDirector()) return;
            if (IsServer) Publish();
        }

        // ───── 진행자 찾기 ─────

        // sceneLoaded는 새 씬의 Awake 뒤(WeatherDirector.State가 생긴 뒤), Start 전에 온다.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (director != null) return; // 덧붙인 씬이면 쓰던 것을 그대로 쓴다
            nextSearch = 0f;
            TryFindDirector();
        }

        private bool TryFindDirector()
        {
            if (director == null && !ReferenceEquals(director, null)) Release(); // 씬과 함께 사라졌다
            if (Time.unscaledTime < nextSearch) return false;
            nextSearch = Time.unscaledTime + SearchInterval;

            var found = FindAnyObjectByType<WeatherDirector>();
            if (found == null || found.State == null) return false;

            director = found;
            foundFrame = Time.frameCount;
            followed = false;
            if (IsServer)
            {
                director.IsFollower = false;
                director.Lightning += OnHostLightning;
                lastSent = default; // 새 씬은 처음부터 다시 보낸다
            }
            else
            {
                director.IsFollower = true;
                if (state.Value.IsValid) Follow(state.Value);
            }
            return true;
        }

        private void Release()
        {
            if (ReferenceEquals(director, null)) return;
            director.Lightning -= OnHostLightning;
            if (director != null) director.IsFollower = false; // 방을 나가도 씬이 남으면 다시 혼자 흐른다
            director = null;
            followed = false;
        }

        // ───── 호스트: 보내기 ─────

        private void Publish()
        {
            // 진행자를 찾은 프레임에는 보내지 않는다: 불러온 저장의 날씨는 GameSaveController.Start에서 되돌려진다.
            if (Time.frameCount <= foundFrame) return;

            var current = NetWeatherState.From(director.State.CaptureFrame(), NetworkManager.ServerTime.Time);
            float now = Time.time; // 날씨가 흐르는 시간(Time.deltaTime)과 같은 기준
            if (!WorldWeatherSync.ShouldSend(lastSent, current, now - lastSentTime)) return;
            state.Value = current;
            lastSent = current;
            lastSentTime = now;
        }

        private void OnHostLightning(LightningStrike strike)
        {
            if (IsSpawned && IsServer) LightningRpc(strike.DistanceKm);
        }

        /// <summary>호스트의 번개를 참가자 모두가 같은 거리로 보고 듣는다.</summary>
        [Rpc(SendTo.NotServer)]
        private void LightningRpc(float distanceKm)
        {
            if (director != null) director.PlayLightning(new LightningStrike(distanceKm));
        }

        // ───── 참가자: 따라가기 ─────

        private void OnStateChanged(NetWeatherState previous, NetWeatherState current)
        {
            if (director != null && current.IsValid) Follow(current);
        }

        private void Follow(in NetWeatherState received)
        {
            double age = NetworkManager != null ? NetworkManager.ServerTime.Time - received.Stamp : 0d;
            var frame = WorldWeatherSync.Extrapolate(received.ToFrame(), age);
            director.State.Follow(frame, snap: !followed);
            followed = true;
        }
    }
}
