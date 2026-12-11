using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Random = System.Random;

namespace AvatarDress.Tests
{
    public sealed class DressRandomizerTests
    {
        private TestWorld world;
        private DressCatalog catalog;
        private DressRandomRules rules;
        private DressColorPalette palette;
        private SlotDefinition top, hat, socks;
        private readonly List<Color> itemColors = new() { Color.red, Color.green, Color.blue };
        private readonly List<Color> skinColors = new() { new Color32(0xFF, 0xE0, 0xD2, 0xFF), new Color32(0x96, 0x66, 0x48, 0xFF) };

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            top = world.Slot("Top");
            hat = world.Slot("Hat");
            socks = world.Slot("Socks"); // 카탈로그에 아이템이 없는 슬롯

            var tee = world.Item("tee", top);
            tee.SetColorChannelsForTest(new DressColorChannel { Name = "a" }, new DressColorChannel { Name = "b" });
            catalog = world.Track(ScriptableObject.CreateInstance<DressCatalog>());
            catalog.SetForTest(new List<DressItemDefinition> { tee, world.Item("hoodie", top), world.Item("cap", hat), world.Item("beanie", hat) });

            rules = world.Track(ScriptableObject.CreateInstance<DressRandomRules>());
            palette = world.Track(ScriptableObject.CreateInstance<DressColorPalette>());
            palette.SetForTest(itemColors, skinColors);
        }

        [TearDown]
        public void TearDown() => world.DestroyAll();

        private void Rules(float hatChance, bool randomColors = false)
        {
            rules.SetForTest(new List<DressRandomRules.SlotChance>
            {
                new() { Slot = top, Chance = 1f },
                new() { Slot = hat, Chance = hatChance },
                new() { Slot = socks, Chance = 1f },
            }, randomColors, new Vector2(0.2f, 0.8f));
        }

        private DressPreset.Item Find(DressPreset preset, SlotDefinition slot)
        {
            foreach (var item in preset.items)
            {
                if (catalog.Find(item.itemId).Slot == slot) return item;
            }
            return null;
        }

        [Test]
        public void PatternChance_One_PatternsOnlySupportedItems_ZeroNever()
        {
            Rules(0f);
            catalog.Find("tee").SetSupportsPatternForTest(true);
            rules.SetPatternChanceForTest(1f);
            int patterned = 0;
            for (int seed = 0; seed < 40; seed++)
            {
                var item = Find(DressRandomizer.CreateOutfit(catalog, rules, palette, new Random(seed)), top);
                if (item.itemId == "tee")
                {
                    Assert.IsNotNull(DressPatterns.Find(item.pattern), "아는 무늬여야 한다: " + item.pattern);
                    Assert.IsTrue(DressPreset.TryParseHex(item.patternColor, out var c));
                    Assert.Contains(c, itemColors);
                    patterned++;
                }
                else Assert.IsTrue(string.IsNullOrEmpty(item.pattern), "무늬를 못 쓰는 아이템");
            }
            Assert.Greater(patterned, 0);

            rules.SetPatternChanceForTest(0f);
            for (int seed = 0; seed < 40; seed++)
            {
                var item = Find(DressRandomizer.CreateOutfit(catalog, rules, palette, new Random(seed)), top);
                Assert.IsTrue(string.IsNullOrEmpty(item.pattern));
            }
        }

        [Test]
        public void SameSeed_GivesSameOutfit()
        {
            Rules(0.5f, randomColors: true);
            for (int seed = 0; seed < 20; seed++)
            {
                var a = DressRandomizer.CreateOutfit(catalog, rules, palette, new Random(seed)).ToJson();
                var b = DressRandomizer.CreateOutfit(catalog, rules, palette, new Random(seed)).ToJson();
                Assert.AreEqual(a, b);
            }
        }

        [Test]
        public void RequiredSlot_AlwaysFilled_ZeroChance_NeverFilled_EmptySlot_Skipped()
        {
            Rules(0f);
            for (int seed = 0; seed < 50; seed++)
            {
                var preset = DressRandomizer.CreateOutfit(catalog, rules, palette, new Random(seed));
                Assert.IsNotNull(Find(preset, top));
                Assert.IsNull(Find(preset, hat));
                Assert.AreEqual(1, preset.items.Count, "아이템이 없는 슬롯은 건너뛴다");
            }
        }

        [Test]
        public void OptionalSlot_IsSometimesFilled_AndPicksVaryingItems()
        {
            Rules(0.5f);
            int withHat = 0;
            var tops = new HashSet<string>();
            for (int seed = 0; seed < 200; seed++)
            {
                var preset = DressRandomizer.CreateOutfit(catalog, rules, palette, new Random(seed));
                if (Find(preset, hat) != null) withHat++;
                tops.Add(Find(preset, top).itemId);
            }
            Assert.That(withHat, Is.InRange(60, 140));
            Assert.AreEqual(2, tops.Count);
        }

        [Test]
        public void Colors_EmptyByDefault_FromPaletteWhenEnabled()
        {
            Rules(0f);
            for (int seed = 0; seed < 30; seed++)
            {
                var preset = DressRandomizer.CreateOutfit(catalog, rules, palette, new Random(seed));
                CollectionAssert.IsEmpty(Find(preset, top).colors);
            }

            Rules(0f, randomColors: true);
            var allowed = itemColors.ConvertAll(DressPreset.ToHex);
            for (int seed = 0; seed < 30; seed++)
            {
                var item = Find(DressRandomizer.CreateOutfit(catalog, rules, palette, new Random(seed)), top);
                int expected = item.itemId == "tee" ? 2 : 0;
                Assert.AreEqual(expected, item.colors.Count);
                foreach (var hex in item.colors) CollectionAssert.Contains(allowed, hex);
            }
        }

        [Test]
        public void RandomAppearance_UsesSkinPaletteAndScaleRange()
        {
            Rules(0f);
            var go = world.Track(new GameObject("Avatar"));
            var appearance = go.AddComponent<AvatarAppearance>();
            appearance.ConfigureForTest(
                new List<AvatarAppearance.ColorParameter> { new() { Id = "skin", Name = "피부" } },
                new List<AvatarAppearance.ScaleParameter> { new() { Id = "height", Name = "키" }, new() { Id = "head", Name = "머리" } });

            var allowed = skinColors.ConvertAll(DressPreset.ToHex);
            for (int seed = 0; seed < 50; seed++)
            {
                var preset = new DressPreset();
                DressRandomizer.AddRandomAppearance(preset, appearance, rules, palette, new Random(seed));
                Assert.AreEqual(1, preset.appearance.colors.Count);
                CollectionAssert.Contains(allowed, preset.appearance.colors[0].color);
                Assert.AreEqual(2, preset.appearance.scales.Count);
                foreach (var s in preset.appearance.scales) Assert.That(s.value, Is.InRange(0.2f, 0.8f));
            }
        }
    }
}
