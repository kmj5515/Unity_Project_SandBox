using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public class LoadingArtTests
    {
        [Test]
        public void Pick_NeverRepeatsLast()
        {
            var rng = new System.Random(3);
            int last = -1;
            for (int i = 0; i < 200; i++)
            {
                int next = LoadingArt.Pick(5, last, rng);
                Assert.That(next, Is.InRange(0, 4));
                Assert.AreNotEqual(last, next);
                last = next;
            }
        }

        [Test]
        public void Pick_UsesEveryPicture()
        {
            var rng = new System.Random(7);
            var seen = new bool[5];
            int last = -1;
            for (int i = 0; i < 100; i++) seen[last = LoadingArt.Pick(5, last, rng)] = true;
            CollectionAssert.DoesNotContain(seen, false);
        }

        [TestCase(0, -1, -1)]
        [TestCase(1, 0, 0)]
        public void Pick_EdgeCounts(int count, int last, int expected) =>
            Assert.AreEqual(expected, LoadingArt.Pick(count, last, new System.Random(1)));

        [Test]
        public void AllPicturesExist_AndKeep16By9()
        {
            for (int i = 1; i <= LoadingArt.Count; i++)
            {
                var tex = Resources.Load<Texture2D>($"{LoadingArt.Folder}/{LoadingArt.Prefix}{i}");
                Assert.IsNotNull(tex, $"loading_{i}");
                Assert.AreEqual(16f / 9f, (float)tex.width / tex.height, 0.01f, $"loading_{i} 비율(가져오기 설정의 2의 거듭제곱 늘이기를 꺼야 한다)");
            }
        }
    }
}
