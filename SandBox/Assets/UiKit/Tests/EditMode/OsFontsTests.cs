using NUnit.Framework;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace UiKit.Tests
{
    public class OsFontsTests
    {
        [Test]
        public void IsUsable_Null_False()
        {
            Assert.IsFalse(OsFonts.IsUsable(null));
        }

        [Test]
        public void Get_ReturnsSameInstance()
        {
            var a = OsFonts.Get();
            if (a == null) Assert.Ignore("OS 한글 글꼴이 없는 환경");
            Assert.AreSame(a, OsFonts.Get());
        }

        [Test]
        public void Get_ProtectsFontMaterialAndAtlases()
        {
            var fa = OsFonts.Get();
            if (fa == null) Assert.Ignore("OS 한글 글꼴이 없는 환경");

            // 글자가 많으면 아틀라스가 여러 장이 되고, 배열 뒤쪽에 빈 칸이 생긴다. 그래도 같은 글꼴을 다시 써야 한다.
            var sb = new System.Text.StringBuilder();
            for (int c = 0xAC00; c < 0xAC00 + 2500; c++) sb.Append((char)c);
            fa.TryAddCharacters(sb.ToString());
            Assert.AreSame(fa, OsFonts.Get());

            Assert.IsTrue(OsFonts.IsUsable(fa));
            Assert.Greater(fa.atlasTextureCount, 1);
            Assert.AreNotEqual(HideFlags.None, fa.hideFlags & HideFlags.DontSave);
            Assert.AreNotEqual(HideFlags.None, fa.material.hideFlags & HideFlags.DontSave);
            for (int i = 0; i < fa.atlasTextureCount; i++)
                Assert.AreNotEqual(HideFlags.None, fa.atlasTextures[i].hideFlags & HideFlags.DontSave, fa.atlasTextures[i].name);
        }
    }
}
