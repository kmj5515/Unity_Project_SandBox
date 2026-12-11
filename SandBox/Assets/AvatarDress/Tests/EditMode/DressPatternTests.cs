using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace AvatarDress.Tests
{
    public sealed class DressPatternTests
    {
        [Test]
        public void All_HasUniqueIds_AndFindReturnsEach()
        {
            var ids = new HashSet<string>();
            foreach (var p in DressPatterns.All)
            {
                Assert.IsTrue(ids.Add(p.Id), "중복 id: " + p.Id);
                Assert.AreSame(p, DressPatterns.Find(p.Id));
                Assert.AreNotEqual(DressPatternShape.None, p.Shape);
                Assert.Greater(p.Density, 0f);
            }
        }

        [Test]
        public void Find_UnknownOrEmpty_ReturnsNull()
        {
            Assert.IsNull(DressPatterns.Find(null));
            Assert.IsNull(DressPatterns.Find(""));
            Assert.IsNull(DressPatterns.Find("plaid"));
        }

        [Test]
        public void ShaderValue_PacksShapeDensitySize()
        {
            var p = DressPatterns.Find("dot_big");
            Assert.AreEqual(new Vector4((float)DressPatternShape.Dot, p.Density, p.Size, 0f), p.ShaderValue);
        }

        /// <summary>칸 좌표(무늬 한 칸 = 1)를 미터로 바꿔 Coverage 를 부른다.</summary>
        private static float At(string id, float cellX, float cellY)
        {
            var p = DressPatterns.Find(id);
            return DressPatterns.Coverage(p, new Vector2(cellX, cellY) / p.Density);
        }

        [Test]
        public void Stripe_CoversMiddleOfCell_NotEdge()
        {
            Assert.AreEqual(1f, At("stripe_wide", 0.3f, 0.5f));
            Assert.AreEqual(0f, At("stripe_wide", 0.3f, 0.02f));
        }

        [Test]
        public void Gingham_OverlapIsFull_SingleBandIsHalf()
        {
            Assert.AreEqual(1f, At("gingham", 0.5f, 0.5f));
            Assert.AreEqual(0.5f, At("gingham", 0.5f, 0.02f));
            Assert.AreEqual(0f, At("gingham", 0.02f, 0.02f));
        }

        [Test]
        public void Dot_CenterCovered_CornerNot_OddRowsShifted()
        {
            Assert.AreEqual(1f, At("dot_big", 0.5f, 0.5f));
            Assert.AreEqual(0f, At("dot_big", 0.02f, 0.02f));
            // 홀수 줄은 반 칸 밀려서 칸 경계(x=0)에 점 중심이 온다.
            Assert.AreEqual(1f, At("dot_big", 0f, 1.5f));
            Assert.AreEqual(0f, At("dot_big", 0.5f, 1.5f));
        }

        [Test]
        public void Flower_HasHoleInCenter_PetalsCovered()
        {
            Assert.AreEqual(0f, At("flower_big", 0.5f, 0.5f), "꽃술 자리는 비운다");
            Assert.AreEqual(1f, At("flower_big", 0.5f, 0.5f + 0.2f), "꽃잎(위쪽 방향)");
        }

        [Test]
        public void Heart_CoversLobesAndPoint_NotCorner()
        {
            Assert.AreEqual(1f, At("heart", 0.5f - 0.08f, 0.5f + 0.1f));
            Assert.AreEqual(1f, At("heart", 0.5f, 0.5f - 0.1f));
            Assert.AreEqual(0f, At("heart", 0.02f, 0.02f));
        }

        [Test]
        public void Coverage_NullPattern_IsZero()
        {
            Assert.AreEqual(0f, DressPatterns.Coverage(null, Vector2.one));
        }
    }
}
