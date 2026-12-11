using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Demo.Net
{
    /// <summary>
    /// Netcode for GameObjects로 같이 하기를 연다. 시작할 때 <see cref="NetSession"/>에 등록된다.
    ///   방 열기: 호스트(서버 + 내 플레이어)로 시작하고 세계(<see cref="NetWorld"/>)를 만들어 게임 씬 이름을 싣는다.
    ///   참가: 주소로 접속해 세계를 받으면(=게임 씬 이름을 알면) 끝난다. 시간 안에 못 받으면 실패.
    ///   승인: 프로토콜 이름이 같고 자리가 남아야(최대 <see cref="NetSession.MaxPlayers"/>명) 들어온다. 거절 이유는 참가자 화면에 뜬다.
    ///   끊김: 같이 하는 중 연결이 끊기면 <see cref="NetSession.ReportDisconnected"/>로 알린다(스스로 나간 경우는 제외).
    /// 씬 관리는 끈다(EnableSceneManagement = false). 씬은 각자 SceneTransition으로 열고, 네트워크 오브젝트는 DontDestroyOnLoad로 씬을 넘는다.
    /// </summary>
    public sealed class NgoCoopLauncher : ICoopLauncher
    {
        /// <summary>접속해서 세계를 받을 때까지 기다리는 시간(초).</summary>
        public const float JoinTimeoutSeconds = 10f;

        private CoopNetwork network;
        private NetworkManager manager;
        private string stopReason;

        /// <summary>지금 쓰는 NetworkManager(아직 안 만들었으면 null). 테스트용.</summary>
        public NetworkManager Manager => manager;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => NetSession.RegisterLauncher(new NgoCoopLauncher());

        public async UniTask<CoopResult> HostAsync(string gameScene, ushort port, CancellationToken token)
        {
            if (string.IsNullOrEmpty(gameScene)) return CoopResult.Fail("열 게임 씬이 없습니다.");
            if (!Ensure(out string error)) return CoopResult.Fail(error);
            StopNow();

            Transport.SetConnectionData(true, "127.0.0.1", port, "0.0.0.0");
            manager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(CoopNetwork.ProtocolVersion);
            stopReason = null;

            bool started;
            try
            {
                started = manager.StartHost();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                started = false;
            }
            if (!started)
            {
                StopNow();
                return CoopResult.Fail($"방을 열지 못했습니다. 포트 {port}를 다른 프로그램이 쓰고 있을 수 있습니다.");
            }

            var world = Object.Instantiate(network.WorldPrefab).GetComponent<NetWorld>();
            world.InitialScene = gameScene;
            Object.DontDestroyOnLoad(world.gameObject);
            world.NetworkObject.Spawn(destroyWithScene: false);

            // 한 프레임 쉬어 내 플레이어 존재가 생기게 둔다.
            await UniTask.Yield(PlayerLoopTiming.Update, CancellationToken.None);
            if (token.IsCancellationRequested)
            {
                StopNow();
                return CoopResult.Fail("취소했습니다.");
            }
            if (!manager.IsListening) return CoopResult.Fail(stopReason ?? "방을 열지 못했습니다.");

            NetSession.SetMode(SessionMode.Host);
            Debug.Log($"[Coop] 방을 열었습니다 (포트 {port}, 씬 {gameScene})");
            return CoopResult.Success(gameScene);
        }

        public async UniTask<CoopResult> JoinAsync(string address, ushort port, CancellationToken token)
        {
            if (!Ensure(out string error)) return CoopResult.Fail(error);
            StopNow();

            string ip = Resolve(address);
            if (ip == null) return CoopResult.Fail($"주소를 찾을 수 없습니다: {address}");

            Transport.SetConnectionData(true, ip, port);
            manager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(CoopNetwork.ProtocolVersion);
            stopReason = null;

            bool started;
            try
            {
                started = manager.StartClient();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                started = false;
            }
            if (!started)
            {
                StopNow();
                return CoopResult.Fail("연결을 시작하지 못했습니다.");
            }

            float deadline = Time.realtimeSinceStartup + JoinTimeoutSeconds;
            while (true)
            {
                if (token.IsCancellationRequested)
                {
                    StopNow();
                    return CoopResult.Fail("취소했습니다.");
                }

                var world = NetWorld.Current;
                if (manager.IsConnectedClient && world != null && !string.IsNullOrEmpty(world.SceneName))
                {
                    NetSession.SetMode(SessionMode.Client);
                    Debug.Log($"[Coop] {ip}:{port} 방에 들어갔습니다 (씬 {world.SceneName})");
                    return CoopResult.Success(world.SceneName);
                }

                if (!manager.IsListening && !manager.ShutdownInProgress)
                    return CoopResult.Fail(stopReason ?? $"{address}:{port}에 연결하지 못했습니다. 방이 열려 있는지 확인해 주세요.");

                if (Time.realtimeSinceStartup > deadline)
                {
                    StopNow();
                    return CoopResult.Fail($"{address}:{port}에서 응답이 없습니다. 주소와 방화벽을 확인해 주세요.");
                }

                await UniTask.Yield(PlayerLoopTiming.Update, CancellationToken.None);
            }
        }

        public void Leave() => StopNow();

        // ───── 내부 ─────

        private UnityTransport Transport => manager.GetComponent<UnityTransport>();

        // Resources의 CoopNetwork 프리팹을 한 번 꺼내 씬을 넘어 살려 둔다.
        private bool Ensure(out string error)
        {
            error = null;
            if (manager != null) return true;

            var prefab = Resources.Load<CoopNetwork>(CoopNetwork.ResourcePath);
            if (prefab == null || prefab.PlayerPrefab == null || prefab.WorldPrefab == null)
            {
                error = "같이 하기 설정(Resources/CoopNetwork)이 없습니다. Tools/Demo/같이 하기 프리팹 만들기를 실행해 주세요.";
                Debug.LogError("[Coop] " + error);
                return false;
            }

            network = Object.Instantiate(prefab);
            network.name = "CoopNetwork";
            Object.DontDestroyOnLoad(network.gameObject);
            manager = network.Manager;

            var config = manager.NetworkConfig;
            config.EnableSceneManagement = false;
            config.ConnectionApproval = true;
            config.PlayerPrefab = network.PlayerPrefab;
            if (!config.Prefabs.Contains(network.PlayerPrefab)) manager.AddNetworkPrefab(network.PlayerPrefab);
            if (!config.Prefabs.Contains(network.WorldPrefab)) manager.AddNetworkPrefab(network.WorldPrefab);

            manager.ConnectionApprovalCallback = Approve;
            manager.OnClientStopped += OnStopped;
            manager.OnServerStopped += OnServerStopped;
            manager.OnTransportFailure += OnTransportFailure;
            return true;
        }

        private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            string protocol = request.Payload != null ? Encoding.UTF8.GetString(request.Payload) : "";
            bool isHostSelf = request.ClientNetworkId == NetworkManager.ServerClientId;
            string reason = ApprovalError(protocol, isHostSelf ? 0 : manager.ConnectedClientsIds.Count);

            response.Approved = reason == null;
            response.Reason = reason;
            response.CreatePlayerObject = reason == null;
            response.Pending = false;
            if (reason != null) Debug.Log($"[Coop] 참가 거절 (클라이언트 {request.ClientNetworkId}): {reason}");
        }

        /// <summary>참가를 받을지. 받으면 null, 아니면 참가자에게 보일 이유.</summary>
        public static string ApprovalError(string protocol, int connectedCount)
        {
            if (protocol != CoopNetwork.ProtocolVersion)
                return "게임 버전이 달라 들어갈 수 없습니다. 같은 빌드로 다시 시도해 주세요.";
            if (connectedCount >= NetSession.MaxPlayers)
                return $"방이 가득 찼습니다 (최대 {NetSession.MaxPlayers}명).";
            return null;
        }

        // 참가자 쪽이 멈췄을 때(호스트가 방을 닫음, 거절, 끊김). 호스트 자신도 서버를 멈추면 함께 온다.
        private void OnStopped(bool wasHost)
        {
            string reason = manager.DisconnectReason;
            stopReason = !string.IsNullOrEmpty(reason) ? reason : null;
            if (wasHost || !NetSession.IsMultiplayer) return; // 스스로 나갔거나 아직 들어가는 중
            NetSession.ReportDisconnected(stopReason ?? "호스트와 연결이 끊겼습니다. 방이 닫혔을 수 있습니다.");
        }

        private void OnServerStopped(bool _)
        {
            if (!NetSession.IsHost) return; // 스스로 닫았다
            NetSession.ReportDisconnected("방이 닫혔습니다.");
        }

        private void OnTransportFailure()
        {
            stopReason = "네트워크 오류로 연결이 끊겼습니다.";
            if (NetSession.IsMultiplayer) NetSession.ReportDisconnected(stopReason);
        }

        private void StopNow()
        {
            if (manager == null) return;
            if (manager.IsListening || manager.IsClient || manager.IsServer) manager.Shutdown(discardMessageQueue: false);
        }

        /// <summary>IP면 그대로, 이름(localhost 등)이면 IPv4 주소로 바꾼다. 못 찾으면 null.</summary>
        public static string Resolve(string address)
        {
            if (string.IsNullOrWhiteSpace(address)) return null;
            address = address.Trim();
            if (IPAddress.TryParse(address, out var parsed)) return parsed.ToString();
            if (string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase)) return "127.0.0.1";
            try
            {
                var found = Dns.GetHostAddresses(address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                return found?.ToString();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
