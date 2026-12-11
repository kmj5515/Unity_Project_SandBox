using System;
using Unity.Netcode;
using UnityEngine;

namespace Demo.Net
{
    /// <summary>
    /// 한 사람의 보이는 상태(<see cref="NetPlayer"/>가 주인 쪽에서 보낸다).
    ///   Present: 게임 씬에 들어와 있는지(타이틀·로딩 중이면 false, 받는 쪽은 아바타를 숨긴다)
    ///   Position·Yaw: 씬 플레이어 발 위치와 바라보는 방향
    ///   Speed: 걷기 정도(0~<see cref="PlayerSync.SpeedSteps"/>)
    ///   Warp: 순간이동할 때마다 1씩 늘린다. 받는 쪽은 바뀌면 보간 없이 옮긴다(문 드나들기, 스폰 자리 잡기).
    /// </summary>
    public struct PlayerPose : INetworkSerializable, IEquatable<PlayerPose>
    {
        public bool Present;
        public Vector3 Position;
        public float Yaw;
        public byte Speed;
        public byte Warp;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Present);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Yaw);
            serializer.SerializeValue(ref Speed);
            serializer.SerializeValue(ref Warp);
        }

        public bool Equals(PlayerPose other) =>
            Present == other.Present && Position == other.Position && Mathf.Approximately(Yaw, other.Yaw)
            && Speed == other.Speed && Warp == other.Warp;

        public override bool Equals(object obj) => obj is PlayerPose other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Present, Position, Yaw, Speed, Warp);
    }
}
