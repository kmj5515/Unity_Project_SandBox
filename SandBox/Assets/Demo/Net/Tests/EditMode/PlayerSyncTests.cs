using NUnit.Framework;
using UnityEngine;

namespace Demo.Net.Tests
{
    public sealed class PlayerSyncTests
    {
        private static PlayerPose At(Vector3 position, float yaw = 0f, byte speed = 0, byte warp = 0, bool present = true) =>
            new() { Present = present, Position = position, Yaw = yaw, Speed = speed, Warp = warp };

        [Test]
        public void ShouldSend_EnterLeaveAndWarp_Immediately()
        {
            var here = At(Vector3.zero);
            Assert.IsTrue(PlayerSync.ShouldSendPose(At(Vector3.zero, present: false), here, 0f), "게임 씬에 들어옴");
            Assert.IsTrue(PlayerSync.ShouldSendPose(here, At(Vector3.zero, present: false), 0f), "나감");
            Assert.IsTrue(PlayerSync.ShouldSendPose(here, At(Vector3.zero, warp: 1), 0f), "순간이동");
        }

        [Test]
        public void ShouldSend_Movement_ThrottledAndThresholded()
        {
            var here = At(Vector3.zero);
            var moved = At(new Vector3(0.5f, 0f, 0f));
            Assert.IsFalse(PlayerSync.ShouldSendPose(here, moved, PlayerSync.SendInterval * 0.5f), "간격 전에는 모은다");
            Assert.IsTrue(PlayerSync.ShouldSendPose(here, moved, PlayerSync.SendInterval));
            Assert.IsFalse(PlayerSync.ShouldSendPose(here, At(new Vector3(0.001f, 0f, 0f)), 1f), "눈에 안 띄는 움직임");
            Assert.IsTrue(PlayerSync.ShouldSendPose(here, At(Vector3.zero, yaw: 30f), 1f), "돌기");
            Assert.IsFalse(PlayerSync.ShouldSendPose(At(Vector3.zero, yaw: 359.5f), At(Vector3.zero, yaw: 0.2f), 1f), "360도 경계");
            Assert.IsTrue(PlayerSync.ShouldSendPose(here, At(Vector3.zero, speed: 5), 1f), "걷기 시작");
            Assert.IsFalse(PlayerSync.ShouldSendPose(At(Vector3.zero, present: false), At(Vector3.one, present: false), 1f), "씬 밖이면 위치는 안 보낸다");
        }

        [Test]
        public void FollowFactor_FrameRateIndependent()
        {
            Assert.AreEqual(0f, PlayerSync.FollowFactor(0f));
            Assert.AreEqual(0f, PlayerSync.FollowFactor(-1f));
            float two = PlayerSync.FollowFactor(1f / 60f);
            float combined = 1f - (1f - two) * (1f - two);
            Assert.AreEqual(PlayerSync.FollowFactor(2f / 60f), combined, 1e-5f, "두 번 나눠 따라가도 한 번에 따라간 것과 같다");
            Assert.Less(PlayerSync.FollowFactor(10f), 1.0001f);
        }

        [Test]
        public void Pose_Equality()
        {
            Assert.AreEqual(At(Vector3.one, 10f, 3, 1), At(Vector3.one, 10f, 3, 1));
            Assert.AreNotEqual(At(Vector3.one, 10f, 3, 1), At(Vector3.one, 10f, 3, 2));
        }

        [Test]
        public void Slots_HostZero_JoinersFillGaps()
        {
            Assert.AreEqual(1, PlayerSync.FreeSlot(0b0001));
            Assert.AreEqual(2, PlayerSync.FreeSlot(0b0011));
            Assert.AreEqual(1, PlayerSync.FreeSlot(0b0101), "나간 자리를 다시 쓴다");
            Assert.AreEqual(-1, PlayerSync.FreeSlot(0b1111));
            Assert.AreEqual(Vector3.zero, PlayerSync.SpawnOffset(0, 0f));
            Assert.AreNotEqual(PlayerSync.SpawnOffset(1, 0f), PlayerSync.SpawnOffset(2, 0f));
        }
    }
}
