using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Demo.Net
{
    /// <summary>
    /// 방에 하나 있는 세계. 호스트가 만들고(<see cref="NgoCoopLauncher"/>) 값은 호스트만 쓴다.
    ///   게임 씬 이름: 참가자는 이 값을 받아야 같은 씬을 연다(씬 관리는 Netcode가 아니라 각자 SceneTransition으로 한다).
    ///   날씨·계절·시간: 같은 오브젝트의 <see cref="NetWeather"/>가 호스트 기준으로 맞춘다.
    /// 씬이 바뀌어도 살아 있도록 DontDestroyOnLoad로 둔다. 방이 닫히면 Netcode가 지운다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetWorld : NetworkBehaviour
    {
        /// <summary>지금 방의 세계(없으면 null).</summary>
        public static NetWorld Current { get; private set; }

        /// <summary>세계가 생겼을 때(호스트·참가자 모두).</summary>
        public static event Action<NetWorld> Spawned;

        private readonly NetworkVariable<FixedString128Bytes> sceneName = new(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>호스트가 Spawn 전에 정해 두는 게임 씬 이름.</summary>
        public string InitialScene { get; set; }

        /// <summary>모두가 열 게임 씬. 아직 모르면 빈 문자열.</summary>
        public string SceneName => sceneName.Value.ToString();

        /// <summary>날씨 동기화(프리팹에 없으면 null).</summary>
        public NetWeather Weather => TryGetComponent<NetWeather>(out var weather) ? weather : null;

        public override void OnNetworkSpawn()
        {
            DontDestroyOnLoad(gameObject);
            if (IsServer && !string.IsNullOrEmpty(InitialScene)) sceneName.Value = InitialScene;
            Current = this;
            Spawned?.Invoke(this);
        }

        public override void OnNetworkDespawn()
        {
            if (Current == this) Current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = null;
            Spawned = null;
        }
    }
}
