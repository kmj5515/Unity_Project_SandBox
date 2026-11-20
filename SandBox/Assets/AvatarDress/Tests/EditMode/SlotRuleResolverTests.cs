using System.Collections.Generic;
using NUnit.Framework;

namespace AvatarDress.Tests
{
    public sealed class SlotRuleResolverTests
    {
        private TestWorld world;
        private SlotDefinition top, bottom, onePiece, hat, bodyUpper, bodyLower;
        private SlotRuleSet rules;

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            top = world.Slot("Top");
            bottom = world.Slot("Bottom");
            onePiece = world.Slot("OnePiece");
            hat = world.Slot("Hat");
            bodyUpper = world.Slot("Body_Upper");
            bodyLower = world.Slot("Body_Lower");

            rules = world.Rules(
                new SlotRuleSet.SlotRule
                {
                    Slot = onePiece,
                    Displaces = new List<SlotDefinition> { top, bottom },
                    HidesBaseParts = new List<SlotDefinition> { bodyUpper, bodyLower },
                },
                new SlotRuleSet.SlotRule { Slot = top, HidesBaseParts = new List<SlotDefinition> { bodyUpper } },
                new SlotRuleSet.SlotRule { Slot = bottom, HidesBaseParts = new List<SlotDefinition> { bodyLower } });
        }

        [TearDown]
        public void TearDown() => world.DestroyAll();

        [Test]
        public void GetDisplaced_SameSlot_IsDisplaced()
        {
            var result = SlotRuleResolver.GetDisplaced(rules, top, new[] { top, hat });
            CollectionAssert.AreEquivalent(new[] { top }, result);
        }

        [Test]
        public void GetDisplaced_OnePiece_DisplacesTopAndBottom()
        {
            var result = SlotRuleResolver.GetDisplaced(rules, onePiece, new[] { top, bottom, hat });
            CollectionAssert.AreEquivalent(new[] { top, bottom }, result);
        }

        [Test]
        public void GetDisplaced_IsSymmetric_TopDisplacesOnePiece()
        {
            var result = SlotRuleResolver.GetDisplaced(rules, top, new[] { onePiece, hat });
            CollectionAssert.AreEquivalent(new[] { onePiece }, result);
        }

        [Test]
        public void GetDisplaced_UnrelatedSlot_ReturnsEmpty()
        {
            var result = SlotRuleResolver.GetDisplaced(rules, hat, new[] { top, bottom });
            CollectionAssert.IsEmpty(result);
        }

        [Test]
        public void GetDisplaced_NullRules_OnlySameSlot()
        {
            var result = SlotRuleResolver.GetDisplaced(null, onePiece, new[] { top, onePiece });
            CollectionAssert.AreEquivalent(new[] { onePiece }, result);
        }

        [Test]
        public void Conflicts_IsSymmetric()
        {
            Assert.IsTrue(SlotRuleResolver.Conflicts(rules, onePiece, top));
            Assert.IsTrue(SlotRuleResolver.Conflicts(rules, top, onePiece));
            Assert.IsTrue(SlotRuleResolver.Conflicts(rules, hat, hat));
            Assert.IsFalse(SlotRuleResolver.Conflicts(rules, top, bottom));
        }

        [Test]
        public void GetHiddenBaseParts_IsUnionOfOccupiedRules()
        {
            var result = SlotRuleResolver.GetHiddenBaseParts(rules, new[] { top, hat });
            CollectionAssert.AreEquivalent(new[] { bodyUpper }, result);

            result = SlotRuleResolver.GetHiddenBaseParts(rules, new[] { onePiece });
            CollectionAssert.AreEquivalent(new[] { bodyUpper, bodyLower }, result);
        }

        [Test]
        public void GetHiddenBaseParts_NothingOccupied_ReturnsEmpty()
        {
            CollectionAssert.IsEmpty(SlotRuleResolver.GetHiddenBaseParts(rules, new SlotDefinition[0]));
        }

        [Test]
        public void GetHiddenBaseParts_Items_UnionOfSlotRuleAndItemList()
        {
            var arm = world.Slot("Base_Arm");
            var hoodie = world.Item("hoodie", top);
            hoodie.SetHidesBasePartsForTest(arm);
            var tshirt = world.Item("tshirt", top);
            var cap = world.Item("cap", hat);

            CollectionAssert.AreEquivalent(new[] { bodyUpper, arm },
                SlotRuleResolver.GetHiddenBaseParts(rules, new[] { hoodie, cap }), "슬롯 규칙 + 아이템 숨김");
            CollectionAssert.AreEquivalent(new[] { bodyUpper },
                SlotRuleResolver.GetHiddenBaseParts(rules, new[] { tshirt, cap }), "같은 슬롯이라도 아이템에 없으면 안 숨김");
        }

        [Test]
        public void GetHiddenBaseParts_Items_NullRulesStillUsesItemList()
        {
            var arm = world.Slot("Base_Arm");
            var hoodie = world.Item("hoodie", top);
            hoodie.SetHidesBasePartsForTest(arm, null);

            CollectionAssert.AreEquivalent(new[] { arm },
                SlotRuleResolver.GetHiddenBaseParts(null, new[] { hoodie, null }));
        }
    }
}
