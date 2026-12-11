using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AvatarDress.Tests
{
    public sealed class DressPresetTests
    {
        private TestWorld world;
        private FakeAssetProvider provider;
        private DressController controller;
        private AvatarAppearance appearance;
        private DressCatalog catalog;
        private SlotDefinition top, bottom;
        private DressItemDefinition shirt, hoodie, pants;
        private Transform head;

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            provider = new FakeAssetProvider();
            top = world.Slot("Top");
            bottom = world.Slot("Bottom");

            var avatar = world.Track(new GameObject("Avatar"));
            var skeleton = world.Skeleton("Root", "Hips/Spine/Head");
            skeleton.SetParent(avatar.transform, false);
            head = skeleton.Find("Hips/Spine/Head");

            avatar.AddComponent<AvatarRig>().ConfigureForTest(skeleton);
            controller = avatar.AddComponent<DressController>();
            controller.Initialize(provider, world.Rules());

            var skin = new GameObject("Skin").AddComponent<MeshRenderer>();
            skin.transform.SetParent(avatar.transform, false);
            appearance = avatar.AddComponent<AvatarAppearance>();
            appearance.ConfigureForTest(
                new List<AvatarAppearance.ColorParameter>
                {
                    new() { Id = "skin", Name = "피부", DefaultColor = Color.white, Renderers = { skin } },
                },
                new List<AvatarAppearance.ScaleParameter>
                {
                    new() { Id = "head", Name = "머리", Bones = { head }, MinScale = Vector3.one * 0.5f, MaxScale = Vector3.one * 1.5f },
                });

            shirt = Colored("shirt", top, Color.white, Color.black);
            hoodie = Colored("hoodie", top, Color.gray);
            pants = Colored("pants", bottom, Color.blue);
            catalog = world.Track(ScriptableObject.CreateInstance<DressCatalog>());
            catalog.SetForTest(new List<DressItemDefinition> { shirt, hoodie, pants });
        }

        [TearDown]
        public void TearDown() => world.DestroyAll();

        private DressItemDefinition Colored(string id, SlotDefinition slot, params Color[] defaults)
        {
            var item = world.Item(id, slot);
            var channels = new DressColorChannel[defaults.Length];
            for (int i = 0; i < defaults.Length; i++) channels[i] = new DressColorChannel { Name = "c" + i, DefaultColor = defaults[i] };
            item.SetColorChannelsForTest(channels);
            return item;
        }

        private GameObject Prefab(string name) => world.Piece(name, "Hips", "Hips/Spine").gameObject;

        /// <summary>대기 중인 로드 요청을 모두 완료시킨다.</summary>
        private void CompleteAll()
        {
            foreach (var r in provider.Requests)
            {
                if (!r.IsCancellationRequested) r.Complete(Prefab("Piece_" + r.Key));
            }
        }

        private async UniTask Equip(DressItemDefinition item)
        {
            var task = controller.EquipAsync(item);
            CompleteAll();
            await task;
        }

        private static DressPreset.Item PresetItem(string id, params string[] colors) =>
            new() { itemId = id, colors = new List<string>(colors) };

        // ───────────────────────── JSON ─────────────────────────

        [Test]
        public void Json_RoundTrip_KeepsItemsColorsAndAppearance()
        {
            var preset = new DressPreset();
            preset.items.Add(PresetItem("shirt", "#FF0000", "#00FF00"));
            preset.appearance.colors.Add(new DressPreset.ColorValue { id = "skin", color = "#996633" });
            preset.appearance.scales.Add(new DressPreset.ScaleValue { id = "head", value = 0.25f });

            var json = preset.ToJson();
            StringAssert.Contains("\"itemId\":\"shirt\"", json);
            StringAssert.Contains("#FF0000", json);

            Assert.IsTrue(DressPreset.TryParse(json, out var back));
            Assert.AreEqual(DressPreset.CurrentVersion, back.version);
            Assert.AreEqual("shirt", back.items[0].itemId);
            CollectionAssert.AreEqual(new[] { "#FF0000", "#00FF00" }, back.items[0].colors);
            Assert.AreEqual("#996633", back.appearance.colors[0].color);
            Assert.AreEqual(0.25f, back.appearance.scales[0].value);
        }

        [Test]
        public void TryParse_RejectsEmptyAndBrokenJson()
        {
            Assert.IsFalse(DressPreset.TryParse(null, out _));
            Assert.IsFalse(DressPreset.TryParse("  ", out _));
            Assert.IsFalse(DressPreset.TryParse("not json", out _));
        }

        [Test]
        public void TryParse_FillsMissingFields()
        {
            Assert.IsTrue(DressPreset.TryParse("{\"version\":1}", out var preset));
            Assert.IsNotNull(preset.items);
            Assert.IsNotNull(preset.appearance.colors);
            Assert.IsNotNull(preset.appearance.scales);
        }

        [Test]
        public void Hex_RoundTrip_AcceptsWithoutHash()
        {
            Assert.AreEqual("#FF8000", DressPreset.ToHex(new Color32(0xFF, 0x80, 0x00, 0xFF)));
            Assert.IsTrue(DressPreset.TryParseHex("00FF00", out var c));
            Assert.AreEqual(Color.green, c);
            Assert.IsFalse(DressPreset.TryParseHex("#GG0000", out _));
        }

        // ───────────────────────── Capture / Apply ─────────────────────────

        [UnityTest]
        public IEnumerator Capture_RecordsEquippedItemsColorsAndAppearance() => UniTask.ToCoroutine(async () =>
        {
            await Equip(shirt);
            controller.SetColor(top, 1, Color.red);
            appearance.SetColor("skin", Color.yellow);
            appearance.SetValue("head", 0.75f);

            var preset = DressPresets.Capture(controller, appearance);

            Assert.AreEqual(1, preset.items.Count);
            Assert.AreEqual("shirt", preset.items[0].itemId);
            CollectionAssert.AreEqual(new[] { "#FFFFFF", "#FF0000" }, preset.items[0].colors);
            Assert.AreEqual("#FFEB04", preset.appearance.colors[0].color); // Color.yellow = (1, 0.92, 0.016)
            Assert.AreEqual(0.75f, preset.appearance.scales[0].value);
        });

        [UnityTest]
        public IEnumerator Apply_EquipsItems_UnequipsOthers_AndSetsColors() => UniTask.ToCoroutine(async () =>
        {
            await Equip(pants);
            var preset = new DressPreset();
            preset.items.Add(PresetItem("shirt", "#FF0000"));

            var task = DressPresets.ApplyAsync(preset, catalog, controller);
            CompleteAll();
            var result = await task;

            Assert.AreEqual(1, result.Applied);
            Assert.IsFalse(controller.TryGetEquipped(bottom, out _), "프리셋에 없는 슬롯은 벗긴다");
            Assert.IsTrue(controller.TryGetEquipped(top, out var eq));
            Assert.AreSame(shirt, eq.Definition);
            Assert.AreEqual(Color.red, eq.Colors[0]);
            Assert.AreEqual(Color.black, eq.Colors[1], "색이 빠진 채널은 기본색");
        });

        [UnityTest]
        public IEnumerator Apply_RequiredSlotMissingFromPreset_KeepsCurrentItem() => UniTask.ToCoroutine(async () =>
        {
            bottom.SetRequiredForTest(true); // 머리카락처럼 비울 수 없는 슬롯 역할
            await Equip(pants);
            var preset = new DressPreset();
            preset.items.Add(PresetItem("shirt"));

            var task = DressPresets.ApplyAsync(preset, catalog, controller);
            CompleteAll();
            await task;

            Assert.IsTrue(controller.TryGetEquipped(bottom, out var eq), "비울 수 없는 슬롯은 프리셋에 없어도 벗기지 않는다");
            Assert.AreSame(pants, eq.Definition);
            Assert.IsTrue(controller.TryGetEquipped(top, out _));
        });

        [UnityTest]
        public IEnumerator Apply_AlreadyEquipped_OverwritesChangedColors() => UniTask.ToCoroutine(async () =>
        {
            await Equip(shirt);
            controller.SetColor(top, 0, Color.green);
            controller.SetColor(top, 1, Color.green);
            var preset = new DressPreset();
            preset.items.Add(PresetItem("shirt", "#0000FF"));

            var result = await DressPresets.ApplyAsync(preset, catalog, controller);

            Assert.AreEqual(1, result.Applied);
            controller.TryGetEquipped(top, out var eq);
            Assert.AreEqual(Color.blue, eq.Colors[0]);
            Assert.AreEqual(Color.black, eq.Colors[1]);
            Assert.AreEqual(1, provider.Requests.Count, "이미 입은 아이템은 다시 로드하지 않는다");
        });

        [UnityTest]
        public IEnumerator Apply_MissingItem_WarnsAndSkips() => UniTask.ToCoroutine(async () =>
        {
            var preset = new DressPreset();
            preset.items.Add(PresetItem("ghost"));
            preset.items.Add(PresetItem("pants"));

            LogAssert.Expect(LogType.Warning, new Regex("ghost"));
            var task = DressPresets.ApplyAsync(preset, catalog, controller);
            CompleteAll();
            var result = await task;

            Assert.AreEqual(1, result.Applied);
            CollectionAssert.AreEqual(new[] { "ghost" }, result.MissingItemIds);
            Assert.IsTrue(controller.TryGetEquipped(bottom, out _));
        });

        [UnityTest]
        public IEnumerator Apply_LoadFailure_CountsAsFailed() => UniTask.ToCoroutine(async () =>
        {
            var preset = new DressPreset();
            preset.items.Add(PresetItem("shirt"));

            var task = DressPresets.ApplyAsync(preset, catalog, controller);
            provider.Requests[0].Fail();
            LogAssert.Expect(LogType.Exception, new Regex("fake load failure"));
            var result = await task;

            Assert.AreEqual(0, result.Applied);
            Assert.AreEqual(1, result.Failed);
        });

        [UnityTest]
        public IEnumerator Apply_Appearance_ResetsThenSetsValues() => UniTask.ToCoroutine(async () =>
        {
            appearance.SetValue("head", 1f);
            var preset = new DressPreset();
            preset.appearance.colors.Add(new DressPreset.ColorValue { id = "skin", color = "#FF0000" });
            preset.appearance.colors.Add(new DressPreset.ColorValue { id = "tail", color = "#FF0000" });

            LogAssert.Expect(LogType.Warning, new Regex("tail"));
            await DressPresets.ApplyAsync(preset, catalog, controller, appearance);

            appearance.TryGetColor("skin", out var skin);
            Assert.AreEqual(Color.red, skin);
            appearance.TryGetValue("head", out var value);
            Assert.AreEqual(0.5f, value, "프리셋에 없는 값은 기본값");
        });

        [UnityTest]
        public IEnumerator Apply_WithoutAppearance_LeavesAppearanceAlone() => UniTask.ToCoroutine(async () =>
        {
            appearance.SetValue("head", 1f);
            var preset = new DressPreset();
            preset.appearance.scales.Add(new DressPreset.ScaleValue { id = "head", value = 0f });

            await DressPresets.ApplyAsync(preset, catalog, controller);

            appearance.TryGetValue("head", out var value);
            Assert.AreEqual(1f, value);
        });

        [UnityTest]
        public IEnumerator CaptureThenApply_RestoresSnapshot() => UniTask.ToCoroutine(async () =>
        {
            await Equip(shirt);
            controller.SetColor(top, 0, Color.red);
            appearance.SetValue("head", 0.2f);
            var json = DressPresets.Capture(controller, appearance).ToJson();

            await Equip(hoodie);
            await Equip(pants);
            appearance.SetValue("head", 0.9f);

            Assert.IsTrue(DressPreset.TryParse(json, out var snapshot));
            var task = DressPresets.ApplyAsync(snapshot, catalog, controller, appearance);
            CompleteAll();
            await task;

            controller.TryGetEquipped(top, out var eq);
            Assert.AreSame(shirt, eq.Definition);
            Assert.AreEqual(Color.red, eq.Colors[0]);
            Assert.IsFalse(controller.TryGetEquipped(bottom, out _));
            appearance.TryGetValue("head", out var value);
            Assert.AreEqual(0.2f, value, 0.0001f);
        });

        // ───────────────────────── 무늬 ─────────────────────────

        [UnityTest]
        public IEnumerator SetPattern_RejectsEmptySlotAndUnsupportedItem() => UniTask.ToCoroutine(async () =>
        {
            var dots = DressPatterns.Find("dot_big");
            Assert.IsFalse(controller.SetPattern(top, dots, Color.red), "빈 슬롯");

            await Equip(hoodie);
            Assert.IsFalse(controller.SetPattern(top, dots, Color.red), "무늬를 못 쓰는 아이템");
            Assert.IsTrue(controller.SetPattern(top, null, Color.white), "지우기는 항상 된다");

            shirt.SetSupportsPatternForTest(true);
            await Equip(shirt);
            Assert.IsTrue(controller.SetPattern(top, dots, Color.red));
            Assert.IsTrue(controller.TryGetPattern(top, out var pattern, out var color));
            Assert.AreSame(dots, pattern);
            Assert.AreEqual(Color.red, color);
        });

        [UnityTest]
        public IEnumerator Pattern_CaptureJsonApply_RoundTrips() => UniTask.ToCoroutine(async () =>
        {
            shirt.SetSupportsPatternForTest(true);
            await Equip(shirt);
            controller.SetPattern(top, DressPatterns.Find("heart"), Color.red);

            var json = DressPresets.Capture(controller, appearance).ToJson();
            StringAssert.Contains("\"pattern\":\"heart\"", json);
            StringAssert.Contains("\"patternColor\":\"#FF0000\"", json);

            controller.SetPattern(top, null, Color.white);
            Assert.IsTrue(DressPreset.TryParse(json, out var preset));
            await DressPresets.ApplyAsync(preset, catalog, controller);

            controller.TryGetPattern(top, out var pattern, out var color);
            Assert.AreEqual("heart", pattern?.Id);
            Assert.AreEqual(Color.red, color);
        });

        [UnityTest]
        public IEnumerator Apply_WithoutPattern_ClearsPatternOfWornItem() => UniTask.ToCoroutine(async () =>
        {
            shirt.SetSupportsPatternForTest(true);
            await Equip(shirt);
            controller.SetPattern(top, DressPatterns.Find("gingham"), Color.blue);
            var preset = new DressPreset();
            preset.items.Add(PresetItem("shirt"));

            await DressPresets.ApplyAsync(preset, catalog, controller);

            controller.TryGetPattern(top, out var pattern, out _);
            Assert.IsNull(pattern);
        });

        [UnityTest]
        public IEnumerator Apply_UnknownPattern_WarnsAndLeavesNoPattern() => UniTask.ToCoroutine(async () =>
        {
            shirt.SetSupportsPatternForTest(true);
            var preset = new DressPreset();
            var item = PresetItem("shirt");
            item.pattern = "plaid";
            preset.items.Add(item);

            LogAssert.Expect(LogType.Warning, new Regex("plaid"));
            var task = DressPresets.ApplyAsync(preset, catalog, controller);
            CompleteAll();
            await task;

            controller.TryGetPattern(top, out var pattern, out _);
            Assert.IsNull(pattern);
        });

        [Test]
        public void SupportsPattern_RequiresColorChannels()
        {
            var plain = world.Item("plain", top);
            plain.SetSupportsPatternForTest(true);
            Assert.IsFalse(plain.SupportsPattern, "색 채널이 없으면 무늬도 못 쓴다");
            shirt.SetSupportsPatternForTest(true);
            Assert.IsTrue(shirt.SupportsPattern);
        }
    }
}
