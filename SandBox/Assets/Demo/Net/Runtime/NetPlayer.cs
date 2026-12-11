using Unity.Netcode;
using UnityEngine;

namespace Demo.Net
{
    /// <summary>
    /// 같이 하기에서 사람마다 하나씩 생기는 존재. 접속하면 Netcode가 만든다(NetworkConfig.PlayerPrefab).
    /// 자기 PC의 씬 플레이어(PlayerMover)는 그대로 두고, 이 오브젝트가 그 위치·모습을 다른 사람에게 옮긴다.
    /// 씬이 바뀌어도 살아 있도록 DontDestroyOnLoad로 둔다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetPlayer : NetworkBehaviour
    {
        public override void OnNetworkSpawn()
        {
            DontDestroyOnLoad(gameObject);
        }
    }
}
