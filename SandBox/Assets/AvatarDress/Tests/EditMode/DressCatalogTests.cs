using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace AvatarDress.Tests
{
    public sealed class DressCatalogTests
    {
        private TestWorld world;
        private SlotDefinition top, hat;
        private DressItemDefinition hoodie, tshirt, cap;
        private DressCatalog catalog;

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            top = world.Slot("Top");
            hat = world.Slot("Hat");
            hoodie = world.Item("chibi.top.hoodie", top);
            cap = world.Item("chibi.hat.cap", hat);
            tshirt = world.Item("chibi.top.tshirt", top);

            catalog = world.Track(ScriptableObject.CreateInstance<DressCatalog>());
            catalog.SetForTest(new List<DressItemDefinition> { hoodie, null, cap, tshirt });
        }

        [TearDown]
        public void TearDown() => world.DestroyAll();

        [Test]
        public void GetItems_ReturnsSlotItemsInListOrder()
        {
            var result = new List<DressItemDefinition> { cap };
            catalog.GetItems(top, result);
            CollectionAssert.AreEqual(new[] { hoodie, tshirt }, result, "결과는 먼저 비우고, 빈 칸은 건너뛴다");

            catalog.GetItems(null, result);
            Assert.IsEmpty(result);
        }

        [Test]
        public void Find_ByItemId()
        {
            Assert.AreSame(cap, catalog.Find("chibi.hat.cap"));
            Assert.IsNull(catalog.Find("chibi.hat.none"));
            Assert.IsNull(catalog.Find(null));
        }
    }
}
