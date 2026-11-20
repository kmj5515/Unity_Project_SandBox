using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace AvatarDress.Tests
{
    public sealed class DressTabLayoutTests
    {
        private TestWorld world;
        private SlotDefinition hat, top, hair, eyes, baseArm;
        private DressTabLayout layout;

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            hat = world.Slot("Hat");
            top = world.Slot("Top");
            hair = world.Slot("Hair");
            eyes = world.Slot("Eyes");
            baseArm = world.Slot("Base_Arm");

            layout = world.Track(ScriptableObject.CreateInstance<DressTabLayout>());
            layout.SetForTest(new List<DressTabLayout.Group>
            {
                new() { Name = "Outfits", Tabs = { new() { Slot = hat }, new() { Slot = top } } },
                new() { Name = "Appearance", Tabs = { new() { Slot = hair }, null, new() { Slot = eyes } } },
            });
        }

        [TearDown]
        public void TearDown() => world.DestroyAll();

        [Test]
        public void TryFind_ReturnsGroupAndTabIndex()
        {
            Assert.IsTrue(layout.TryFind(top, out int group, out int tab));
            Assert.AreEqual((0, 1), (group, tab));

            Assert.IsTrue(layout.TryFind(eyes, out group, out tab), "빈 칸은 건너뛰고 찾는다");
            Assert.AreEqual((1, 2), (group, tab));
        }

        [Test]
        public void SlotNotInLayout_IsNotShown()
        {
            Assert.IsFalse(layout.TryFind(baseArm, out int group, out int tab));
            Assert.AreEqual((-1, -1), (group, tab));
            Assert.IsFalse(layout.IsShown(null));
            Assert.IsTrue(layout.IsShown(hat));
        }
    }
}
