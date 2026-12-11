using Demo.Pasture;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Net.Tests
{
    public sealed class AmbientFrameTests
    {
        [TestCase(31.5f, 0.02f, 27.74f, 90f, (byte)112)]
        [TestCase(-5.5f, 0f, 40.5f, 359f, (byte)3)]
        [TestCase(0f, 0f, 0f, -30f, (byte)0)]
        public void RoundTrip_KeepsPositionYawAnim(float x, float y, float z, float yaw, byte anim)
        {
            var s = new AmbientState { Position = new Vector3(x, y, z), Yaw = yaw, Anim = anim };
            var back = AmbientFrame.From(s).ToState();
            Assert.That(Vector3.Distance(s.Position, back.Position), Is.LessThan(0.01f), "1cm 안");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, back.Yaw)), Is.LessThan(1.5f), "1.5도 안");
            Assert.AreEqual(anim, back.Anim);
        }
    }
}
