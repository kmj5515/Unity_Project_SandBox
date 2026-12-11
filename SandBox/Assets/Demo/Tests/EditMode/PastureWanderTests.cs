using System.Collections.Generic;
using Demo.Pasture;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public class PastureWanderTests
    {
        private static readonly Vector2 Half = new(7f, 5f);
        private const float Margin = 1.2f;

        private static bool Inside(Vector2 p) =>
            Mathf.Abs(p.x) <= Half.x - Margin + 1e-4f && Mathf.Abs(p.y) <= Half.y - Margin + 1e-4f;

        [Test]
        public void RandomPoint_StaysInsideMargin()
        {
            var rng = new System.Random(1);
            for (int i = 0; i < 500; i++) Assert.IsTrue(Inside(PastureWander.RandomPoint(Half, Margin, rng)));
        }

        [Test]
        public void PickTarget_InsideAndAwayFromOthers()
        {
            var rng = new System.Random(2);
            var others = new List<Vector2> { new(0f, 0f) };
            float sum = 0f;
            for (int i = 0; i < 200; i++)
            {
                var t = PastureWander.PickTarget(Vector2.zero, Half, Margin, others, rng);
                Assert.IsTrue(Inside(t));
                sum += t.magnitude;
            }
            // 가운데 동물을 피하니 평균적으로 가운데에서 떨어진 곳을 고른다.
            Assert.Greater(sum / 200f, 2f);
        }

        [Test]
        public void FleeTarget_MovesAwayFromPlayer()
        {
            var animal = new Vector2(0f, 0f);
            var player = new Vector2(-1f, 0f);
            var t = PastureWander.FleeTarget(animal, player, Half, Margin);
            Assert.Greater((t - player).magnitude, (animal - player).magnitude);
            Assert.IsTrue(Inside(t));
        }

        [Test]
        public void FleeTarget_InCorner_SlidesSideways()
        {
            var corner = new Vector2(Half.x - Margin, Half.y - Margin);
            var player = corner - new Vector2(1f, 1f) * 0.5f;
            var t = PastureWander.FleeTarget(corner, player, Half, Margin);
            Assert.IsTrue(Inside(t));
            Assert.Greater((t - corner).magnitude, 0.5f, "구석에서도 제자리에 서 있지 않는다");
        }

        [Test]
        public void ShouldFlee_OnlyWhenClose()
        {
            Assert.IsTrue(PastureWander.ShouldFlee(Vector2.zero, new Vector2(1f, 0f)));
            Assert.IsFalse(PastureWander.ShouldFlee(Vector2.zero, new Vector2(10f, 0f)));
        }

        [Test]
        public void RestDuration_InRange()
        {
            var rng = new System.Random(3);
            for (int i = 0; i < 100; i++)
            {
                float g = PastureWander.RestDuration(PastureActivity.Graze, rng);
                float d = PastureWander.RestDuration(PastureActivity.Idle, rng);
                Assert.That(g, Is.InRange(4f, 9f));
                Assert.That(d, Is.InRange(2f, 5f));
            }
        }

        [Test]
        public void YawTo_MatchesUnityForward()
        {
            Assert.AreEqual(0f, PastureWander.YawTo(Vector2.zero, new Vector2(0f, 1f)), 1e-3f);   // +Z
            Assert.AreEqual(90f, PastureWander.YawTo(Vector2.zero, new Vector2(1f, 0f)), 1e-3f);  // +X
        }
    }
}
