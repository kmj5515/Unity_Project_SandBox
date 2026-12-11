using Unity.Netcode;
using UnityEngine;

namespace Demo.Net
{
    /// <summary>
    /// 같이 하기 네트워크 묶음(Resources/CoopNetwork 프리팹). NetworkManager·UnityTransport와 함께 있고,
    /// 네트워크로 만드는 프리팹(플레이어 존재, 세계)을 들고 있다. 처음 방을 열거나 들어갈 때 <see cref="NgoCoopLauncher"/>가 꺼내 쓴다.
    /// 프리팹은 Tools/Demo/같이 하기 프리팹 만들기가 만든다(직접 고치지 않는다).
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    [DisallowMultipleComponent]
    public sealed class CoopNetwork : MonoBehaviour
    {
        /// <summary>Resources 안 경로.</summary>
        public const string ResourcePath = "CoopNetwork";

        /// <summary>
        /// 연결할 때 서로 맞춰 보는 프로토콜 이름. 동기화하는 값(NetworkVariable·RPC)의 모양이 바뀌면 숫자를 올린다.
        /// 다르면 참가를 거절한다(오래된 빌드끼리 이상하게 섞이지 않게).
        /// </summary>
        public const string ProtocolVersion = "sandbox-coop/1";

        [Tooltip("사람마다 하나씩 생기는 존재(위치·모습 동기화). NetworkObject + NetPlayer")]
        [SerializeField] private GameObject playerPrefab;
        [Tooltip("방에 하나 있는 세계(씬 이름·날씨·시간). NetworkObject + NetWorld")]
        [SerializeField] private GameObject worldPrefab;

        public GameObject PlayerPrefab
        {
            get => playerPrefab;
            set => playerPrefab = value;
        }

        public GameObject WorldPrefab
        {
            get => worldPrefab;
            set => worldPrefab = value;
        }

        public NetworkManager Manager => GetComponent<NetworkManager>();
    }
}
