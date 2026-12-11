using System.Collections.Generic;
using Demo.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public class AppIconBuilderTests
    {
        private const int Size = 128;

        private static Color32 At(Color32[] px, int x, int y) => px[y * Size + x];

        [Test]
        public void Draw_ReturnsSizeSquaredPixels()
        {
            Assert.That(AppIconBuilder.Draw(Size), Has.Length.EqualTo(Size * Size));
        }

        [Test]
        public void Corners_AreTransparent_CenterIsOpaque()
        {
            var px = AppIconBuilder.Draw(Size);
            int last = Size - 1;

            // 둥근 사각 배지라 네 모서리는 비어 있다
            Assert.That(At(px, 0, 0).a, Is.EqualTo(0));
            Assert.That(At(px, last, 0).a, Is.EqualTo(0));
            Assert.That(At(px, 0, last).a, Is.EqualTo(0));
            Assert.That(At(px, last, last).a, Is.EqualTo(0));
            Assert.That(At(px, 4, 4).a, Is.EqualTo(0), "모서리가 둥글지 않음");

            Assert.That(At(px, Size / 2, Size / 2).a, Is.EqualTo(255));
            Assert.That(At(px, Size / 2, 8).a, Is.EqualTo(255), "변 가운데는 배지 안");
        }

        [Test]
        public void Image_HasManyColors_AndSoftEdges()
        {
            var px = AppIconBuilder.Draw(Size);
            var colors = new HashSet<int>();
            bool partialAlpha = false;
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (c.a == 255) colors.Add((c.r << 16) | (c.g << 8) | c.b);
                if (c.a > 0 && c.a < 255) partialAlpha = true;
            }

            Assert.That(colors.Count, Is.GreaterThan(50), "단색이거나 너무 단조로움");
            Assert.That(partialAlpha, Is.True, "배지 가장자리에 안티앨리어싱이 없음");
        }

        [Test]
        public void CreateTexture_MatchesDraw()
        {
            var tex = AppIconBuilder.CreateTexture(64);
            try
            {
                Assert.That(tex.width, Is.EqualTo(64));
                Assert.That(tex.height, Is.EqualTo(64));
                Assert.That(tex.mipmapCount, Is.EqualTo(1));
                Assert.That(tex.GetPixels32(), Is.EqualTo(AppIconBuilder.Draw(64)));
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }
    }
}
