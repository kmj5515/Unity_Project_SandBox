using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace AvatarDress.Tests
{
    public sealed class AvatarAppearanceTests
    {
        private TestWorld world;
        private AvatarAppearance appearance;
        private MeshRenderer skinRenderer;
        private Transform headBone;

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            var root = world.Skeleton("Avatar", "Root/Head");
            headBone = root.Find("Root/Head");
            headBone.localScale = new Vector3(2f, 2f, 2f); // 원래 스케일이 1 이 아니어도 그 기준으로 곱하는지

            skinRenderer = new GameObject("Skin").AddComponent<MeshRenderer>();
            skinRenderer.transform.SetParent(root, false);

            appearance = root.gameObject.AddComponent<AvatarAppearance>();
            appearance.ConfigureForTest(
                new List<AvatarAppearance.ColorParameter>
                {
                    new() { Id = "skin", Name = "피부", DefaultColor = Color.red, Channel = 1, Renderers = { skinRenderer } },
                },
                new List<AvatarAppearance.ScaleParameter>
                {
                    new() { Id = "head", Name = "머리", Bones = { headBone }, MinScale = Vector3.one * 0.5f, MaxScale = Vector3.one * 1.5f, DefaultValue = 0.5f },
                });
        }

        [TearDown]
        public void TearDown() => world.DestroyAll();

        private Color BlockColor(int channel)
        {
            var block = new MaterialPropertyBlock();
            skinRenderer.GetPropertyBlock(block);
            return block.GetColor(DressColors.PropertyId(channel));
        }

        [Test]
        public void Defaults_AreAppliedOnFirstUse()
        {
            Assert.IsTrue(appearance.TryGetColor("skin", out var color));
            Assert.AreEqual(Color.red, color);
            Assert.AreEqual(Color.red, BlockColor(1));
            Assert.IsTrue(appearance.TryGetValue("head", out var value));
            Assert.AreEqual(0.5f, value);
            Assert.AreEqual(new Vector3(2f, 2f, 2f), headBone.localScale);
        }

        [Test]
        public void SetColor_WritesPropertyBlockChannel()
        {
            Assert.IsTrue(appearance.SetColor("skin", Color.blue));
            Assert.AreEqual(Color.blue, BlockColor(1));
            appearance.TryGetColor("skin", out var color);
            Assert.AreEqual(Color.blue, color);
        }

        [Test]
        public void SetValue_ScalesFromOriginalAndClamps()
        {
            appearance.SetValue("head", 1f);
            Assert.AreEqual(new Vector3(3f, 3f, 3f), headBone.localScale);
            appearance.SetValue("head", 0f);
            Assert.AreEqual(new Vector3(1f, 1f, 1f), headBone.localScale); // 누적되지 않고 원래 스케일 기준

            appearance.SetValue("head", 5f);
            appearance.TryGetValue("head", out var value);
            Assert.AreEqual(1f, value);
        }

        [Test]
        public void UnknownId_ReturnsFalse()
        {
            Assert.IsFalse(appearance.SetColor("nope", Color.white));
            Assert.IsFalse(appearance.SetValue("skin", 1f)); // 색 Id 로 크기를 바꿀 수 없다
            Assert.IsFalse(appearance.TryGetColor(null, out _));
        }

        [Test]
        public void ResetAll_RestoresDefaultsAndNotifies()
        {
            appearance.SetColor("skin", Color.blue);
            appearance.SetValue("head", 1f);
            var changed = new List<string>();
            appearance.Changed += changed.Add;

            appearance.ResetAll();

            Assert.AreEqual(Color.red, BlockColor(1));
            Assert.AreEqual(new Vector3(2f, 2f, 2f), headBone.localScale);
            CollectionAssert.AreEquivalent(new[] { "skin", "head" }, changed);
        }
    }
}
