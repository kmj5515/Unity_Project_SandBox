using System;
using System.Collections.Generic;
using System.IO;
using AvatarDress.Demo;
using NUnit.Framework;
using UnityEngine;

namespace AvatarDress.Tests
{
    public sealed class DressOutfitTests
    {
        private TestWorld world;
        private DressCatalog catalog;
        private SlotDefinition top, bottom, hair;
        private List<SlotDefinition> outfitSlots;
        private string dir;

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            top = world.Slot("Top");
            bottom = world.Slot("Bottom");
            hair = world.Slot("Hair");
            catalog = world.Track(ScriptableObject.CreateInstance<DressCatalog>());
            catalog.SetForTest(new List<DressItemDefinition>
            {
                world.Item("tee", top), world.Item("hoodie", top), world.Item("skirt", bottom), world.Item("bob", hair),
            });
            outfitSlots = new List<SlotDefinition> { top, bottom };
            dir = Path.Combine(Path.GetTempPath(), "DressOutfitTests_" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            world.DestroyAll();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }

        private static DressPreset Preset(params string[] ids)
        {
            var preset = new DressPreset();
            foreach (var id in ids) preset.items.Add(new DressPreset.Item { itemId = id, colors = new List<string> { "#112233" } });
            return preset;
        }

        private static List<string> Ids(DressPreset preset)
        {
            var ids = new List<string>();
            foreach (var item in preset.items) ids.Add(item.itemId);
            return ids;
        }

        // ───────────────────────── Merge / Extract ─────────────────────────

        [Test]
        public void Merge_ReplacesOutfitSlots_KeepsHair_AndUnequipsMissingOutfitSlots()
        {
            var current = Preset("hoodie", "skirt", "bob");
            current.appearance.scales.Add(new DressPreset.ScaleValue { id = "head", value = 0.3f });
            var outfit = Preset("tee");

            var merged = DressOutfits.Merge(current, outfit, outfitSlots, catalog);

            CollectionAssert.AreEquivalent(new[] { "bob", "tee" }, Ids(merged), "치마는 코디에 없어 벗는다");
            Assert.AreEqual(0.3f, merged.appearance.scales[0].value, "외형은 지금 것 그대로");
        }

        [Test]
        public void Merge_IgnoresOutfitItemsOutsideOutfitSlots_KeepsUnknownCurrentItems()
        {
            var merged = DressOutfits.Merge(Preset("ghost", "bob"), Preset("tee", "hoodie2", "bob"), outfitSlots, catalog);

            // 지금의 모르는 아이템(ghost)은 남기고, 코디 쪽 머리(bob)는 무시, 코디 쪽 모르는 아이템은 그대로 넘긴다(적용 때 경고).
            CollectionAssert.AreEquivalent(new[] { "ghost", "bob", "tee", "hoodie2" }, Ids(merged));
        }

        [Test]
        public void Merge_CopiesItems_SoEditingResultDoesNotTouchOutfit()
        {
            var outfit = Preset("tee");
            outfit.items[0].pattern = "dot_big";
            outfit.items[0].patternColor = "#FFFFFF";

            var merged = DressOutfits.Merge(Preset(), outfit, outfitSlots, catalog);
            merged.items[0].colors[0] = "#000000";

            Assert.AreEqual("#112233", outfit.items[0].colors[0]);
            Assert.AreEqual("dot_big", merged.items[0].pattern);
            Assert.AreEqual("#FFFFFF", merged.items[0].patternColor);
        }

        [Test]
        public void Extract_KeepsOnlyOutfitSlots_WithoutAppearance()
        {
            var current = Preset("hoodie", "skirt", "bob", "ghost");
            current.appearance.scales.Add(new DressPreset.ScaleValue { id = "head", value = 0.3f });

            var extracted = DressOutfits.Extract(current, outfitSlots, catalog);

            CollectionAssert.AreEquivalent(new[] { "hoodie", "skirt" }, Ids(extracted));
            Assert.IsEmpty(extracted.appearance.scales);
        }

        // ───────────────────────── 파일 저장소 ─────────────────────────

        private DressOutfitFile Store(int capacity = 3) => new(Path.Combine(dir, "outfits.json"), capacity);

        [Test]
        public void File_SetGetClear_SurvivesReload()
        {
            var store = Store();
            Assert.AreEqual(3, store.Capacity);
            Assert.IsFalse(store.TryGet(1, out _, out _), "처음엔 비어 있다");

            var preset = Preset("tee");
            preset.items[0].pattern = "heart";
            Assert.IsTrue(store.Set(1, "내 코디", preset));
            preset.items[0].itemId = "changed";

            var reloaded = Store();
            Assert.IsTrue(reloaded.TryGet(1, out var name, out var back));
            Assert.AreEqual("내 코디", name);
            Assert.AreEqual("tee", back.items[0].itemId, "저장할 때 복사한다");
            Assert.AreEqual("heart", back.items[0].pattern);
            Assert.IsFalse(reloaded.TryGet(0, out _, out _));

            Assert.IsTrue(reloaded.Clear(1));
            Assert.IsFalse(Store().TryGet(1, out _, out _));
        }

        [Test]
        public void File_Photo_SavedPerSlot_AndClearedWithSlot()
        {
            var store = Store();
            var png = new byte[] { 1, 2, 3, 4 };
            Assert.IsNull(store.GetPhoto(0));
            Assert.IsTrue(store.Set(0, "a", Preset("tee")));
            Assert.IsTrue(store.SetPhoto(0, png));
            CollectionAssert.AreEqual(png, Store().GetPhoto(0), "다시 열어도 남아 있다");
            Assert.IsNull(store.GetPhoto(1));

            Assert.IsTrue(store.Clear(0));
            Assert.IsNull(Store().GetPhoto(0), "칸을 지우면 사진도 지운다");
            Assert.IsFalse(store.SetPhoto(3, png));
            Assert.IsFalse(store.SetPhoto(0, null));
        }

        [Test]
        public void File_OutOfRange_ReturnsFalse()
        {
            var store = Store();
            Assert.IsFalse(store.Set(-1, "x", Preset("tee")));
            Assert.IsFalse(store.Set(3, "x", Preset("tee")));
            Assert.IsFalse(store.Set(0, "x", null));
            Assert.IsFalse(store.TryGet(3, out _, out _));
            Assert.IsFalse(store.Clear(5));
        }
    }
}
