using Demo.Pasture;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public class VillagerWalkTests
    {
        [Test]
        public void NaturalWalkSpeed_ScalesWithModel()
        {
            Assert.AreEqual(2f, VillagerWalk.NaturalWalkSpeed(1f), 1e-4f);
            Assert.AreEqual(1.5f, VillagerWalk.NaturalWalkSpeed(0.75f), 1e-4f);
        }

        [Test]
        public void AnimatorSpeed_NaturalWalk_IsWalkBlend()
        {
            foreach (var scale in new[] { 0.75f, 0.9f, 1f })
                Assert.AreEqual(VillagerWalk.WalkBlend, VillagerWalk.AnimatorSpeed(VillagerWalk.NaturalWalkSpeed(scale), scale), 1e-4f);
        }

        [Test]
        public void AnimatorSpeed_StandingIsZero_AndClamped()
        {
            Assert.AreEqual(0f, VillagerWalk.AnimatorSpeed(0f, 0.75f));
            Assert.AreEqual(1f, VillagerWalk.AnimatorSpeed(100f, 0.75f));
        }

        [Test]
        public void RestDuration_InRange()
        {
            var rng = new System.Random(3);
            for (int i = 0; i < 200; i++)
            {
                float d = VillagerWalk.RestDuration(rng);
                Assert.That(d, Is.InRange(2f, 5f));
            }
        }

        [Test]
        public void ShouldYield_OnlyWhenClose()
        {
            Assert.IsTrue(VillagerWalk.ShouldYield(Vector2.zero, new Vector2(1f, 0.5f)));
            Assert.IsFalse(VillagerWalk.ShouldYield(Vector2.zero, new Vector2(2f, 0f)));
        }

        [Test]
        public void PickTarget_StaysInsideWanderArea()
        {
            var half = new Vector2(9f, 1.5f);
            var rng = new System.Random(7);
            var from = Vector2.zero;
            for (int i = 0; i < 200; i++)
            {
                var t = PastureWander.PickTarget(from, half, 0.3f, null, rng);
                Assert.That(Mathf.Abs(t.x), Is.LessThanOrEqualTo(half.x - 0.3f + 1e-4f));
                Assert.That(Mathf.Abs(t.y), Is.LessThanOrEqualTo(half.y - 0.3f + 1e-4f));
                from = t;
            }
        }
    }
}
