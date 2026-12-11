using Demo.Pasture;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Demo.Net
{
    /// <summary>돌아다니는 것 하나의 상태(보내는 형태). 위치 cm 단위 정수, 방향 2도 단위.</summary>
    public struct AmbientFrame : INetworkSerializeByMemcpy
    {
        public int X;
        public int Y;
        public int Z;
        public byte Yaw;
        public byte Anim;

        public static AmbientFrame From(in AmbientState s) => new()
        {
            X = Mathf.RoundToInt(s.Position.x * 100f),
            Y = Mathf.RoundToInt(s.Position.y * 100f),
            Z = Mathf.RoundToInt(s.Position.z * 100f),
            Yaw = (byte)(Mathf.RoundToInt(Mathf.Repeat(s.Yaw, 360f) / 360f * 256f) & 0xFF),
            Anim = s.Anim,
        };

        public AmbientState ToState() => new()
        {
            Position = new Vector3(X / 100f, Y / 100f, Z / 100f),
            Yaw = Yaw / 256f * 360f,
            Anim = Anim,
        };
    }

    /// <summary>
    /// 마을 사람(돌아다니는 NPC)·목장 동물 위치를 호스트 기준으로 맞춘다. <see cref="NetWorld"/>와 같은 오브젝트에 있다(프리팹 생성기가 붙인다).
    ///   호스트: <see cref="AmbientSync.Ordered"/>의 상태를 <see cref="SendInterval"/>초마다 참가자에게 보낸다(놓쳐도 되는 전송).
    ///   참가자: <see cref="AmbientSync.IsFollower"/>를 켜서 각자 판단을 멈추고, 받은 상태를 순서대로 넘긴다.
    /// 씬 이름과 개수가 같을 때만 적용한다(아직 다른 씬이면 무시).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetAmbient : NetworkBehaviour
    {
        public const float SendInterval = 0.2f;

        private float nextSend;
        private AmbientFrame[] buffer = new AmbientFrame[0];

        /// <summary>참가자: 마지막으로 받은 개수(진단용).</summary>
        public int LastReceivedCount { get; private set; }

        public override void OnNetworkSpawn()
        {
            AmbientSync.IsFollower = !IsServer;
        }

        public override void OnNetworkDespawn()
        {
            AmbientSync.IsFollower = false; // 방을 나가면 다시 혼자 움직인다
        }

        private void LateUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + SendInterval;

            var actors = AmbientSync.Ordered;
            if (actors.Count == 0) return;
            if (buffer.Length != actors.Count) buffer = new AmbientFrame[actors.Count];
            for (int i = 0; i < actors.Count; i++) buffer[i] = AmbientFrame.From(actors[i].Capture());
            AmbientRpc(SceneManager.GetActiveScene().name, buffer);
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        private void AmbientRpc(string sceneName, AmbientFrame[] frames)
        {
            LastReceivedCount = frames?.Length ?? 0;
            if (frames == null || sceneName != SceneManager.GetActiveScene().name) return;
            var actors = AmbientSync.Ordered;
            if (actors.Count != frames.Length) return; // 씬이 아직 다 안 열렸거나 구성이 다르다
            for (int i = 0; i < frames.Length; i++) actors[i].Follow(frames[i].ToState());
        }
    }
}
