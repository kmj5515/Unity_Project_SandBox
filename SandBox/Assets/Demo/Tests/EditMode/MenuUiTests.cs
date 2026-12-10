using System.Collections.Generic;
using System.Linq;
using Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace Demo.Tests
{
    public sealed class DisplaySettingsTests
    {
        private static DisplaySettings.Size S(int w, int h) => new(w, h);

        [Test]
        public void BuildResolutions_DedupesSortsAndAddsCurrent()
        {
            var list = DisplaySettings.BuildResolutions(
                new[] { S(1920, 1080), S(1280, 720), S(1920, 1080), S(0, 0), S(2560, 1440) },
                S(1600, 900));
            CollectionAssert.AreEqual(new[] { S(1280, 720), S(1600, 900), S(1920, 1080), S(2560, 1440) }, list);
            Assert.AreEqual(1, DisplaySettings.IndexOf(list, S(1600, 900)));
            Assert.AreEqual(-1, DisplaySettings.IndexOf(list, S(800, 600)));
        }

        [TestCase(0, 3, -1, 0)]
        [TestCase(0, 3, 1, 1)]
        [TestCase(2, 3, 1, 2)]
        [TestCase(1, 3, 5, 2)]
        [TestCase(0, 0, 1, 0)]
        public void Step_ClampsAtEnds(int index, int count, int dir, int expected) =>
            Assert.AreEqual(expected, DisplaySettings.Step(index, count, dir));

        [Test]
        public void QualityName_MapsProjectLevels()
        {
            var names = new[] { "Mobile", "PC", "Ultra" };
            Assert.AreEqual("낮음", DisplaySettings.QualityName(names, 0));
            Assert.AreEqual("높음", DisplaySettings.QualityName(names, 1));
            Assert.AreEqual("Ultra", DisplaySettings.QualityName(names, 2));
            Assert.AreEqual("—", DisplaySettings.QualityName(names, 3));
        }

        [Test]
        public void Size_FormatsWithTimesSign() => Assert.AreEqual("1920 × 1080", S(1920, 1080).ToString());
    }

    public sealed class SettingsPanelTests
    {
        private sealed class MemoryStore : IVolumeStore
        {
            public readonly Dictionary<VolumeChannel, int> Values = new();
            public bool TryLoad(VolumeChannel channel, out int value) => Values.TryGetValue(channel, out value);
            public void Save(VolumeChannel channel, int value) => Values[channel] = value;
            public void Flush() { }
        }

        private static VisualElement Instantiate(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.IsNotNull(asset, path);
            return asset.Instantiate();
        }

        [Test]
        public void VolumeChange_UpdatesSliderAndLabel()
        {
            // 슬라이더 → 볼륨 방향은 ChangeEvent가 패널에 붙은 트리에서만 와서 EditMode로는 볼 수 없다.
            var root = Instantiate("Assets/Demo/UI/Settings.uxml");
            var volume = new VolumeSettings(new MemoryStore());
            using var panel = new SettingsPanel(root, volume, null);
            panel.Refresh();
            Assert.AreEqual(VolumeSettings.Max, root.Q<SliderInt>("volume-sfx").highValue);

            volume.Set(VolumeChannel.Master, 25);
            Assert.AreEqual(25, root.Q<SliderInt>("volume-master").value);
            Assert.AreEqual("25%", root.Q<Label>("volume-master-value").text);

            // 화면 설정 없이 만들면 화면 구역을 숨긴다.
            Assert.AreEqual(DisplayStyle.None, root.Q("display-section").style.display.value);
        }

        [Test]
        public void Dispose_StopsFollowingVolume()
        {
            var root = Instantiate("Assets/Demo/UI/Settings.uxml");
            var volume = new VolumeSettings(new MemoryStore());
            var panel = new SettingsPanel(root, volume, null);
            panel.Refresh();
            panel.Dispose();
            volume.Set(VolumeChannel.Master, 10);
            Assert.AreNotEqual("10%", root.Q<Label>("volume-master-value").text);
        }

        [TestCase("Assets/Demo/UI/PauseMenu.uxml")]
        [TestCase("Assets/Demo/UI/Title.uxml")]
        public void MenuUxml_ContainsSettingsTemplate(string path)
        {
            var root = Instantiate(path);
            var settingsPanel = root.Q("settings-panel");
            Assert.IsNotNull(settingsPanel);
            foreach (var channel in VolumeSettings.Channels)
                Assert.IsNotNull(settingsPanel.Q<SliderInt>(SettingsPanel.ElementName(channel)), channel.ToString());
            foreach (var key in new[] { "resolution", "mode", "vsync", "quality" })
            {
                Assert.IsNotNull(settingsPanel.Q<Button>($"display-{key}-prev"), key);
                Assert.IsNotNull(settingsPanel.Q<Button>($"display-{key}-next"), key);
            }
            Assert.IsTrue(root.Q<Button>("settings-back-button").ClassListContains(UiSoundHooks.BackClass));
        }
    }

    public sealed class MenuViewTests
    {
        private static VisualElement Instantiate(string path) =>
            AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path).Instantiate();

        [Test]
        public void PauseView_SwitchesPanels()
        {
            var view = new PauseMenuView(Instantiate("Assets/Demo/UI/PauseMenu.uxml"));
            view.SetOpen(true);
            Assert.AreEqual(PauseMenuView.Panel.Main, view.Current);
            view.ShowSettings();
            Assert.AreEqual(PauseMenuView.Panel.Settings, view.Current);
            Assert.IsFalse(view.SettingsRoot.ClassListContains("pm-panel--hidden"));
            view.ShowSave(new[] { new SaveSlotListView.Row("slot1", null) });
            Assert.AreEqual(PauseMenuView.Panel.Save, view.Current);
            view.ShowMain();
            Assert.AreEqual(PauseMenuView.Panel.Main, view.Current);
        }

        [Test]
        public void TitleView_ContinueHiddenWithoutSave_MessageInfoStyle()
        {
            var root = Instantiate("Assets/Demo/UI/Title.uxml");
            var view = new TitleMenuView(root);
            view.SetContinue(null);
            Assert.IsFalse(view.HasContinue);
            view.SetContinue("자동 저장 · …");
            Assert.IsTrue(view.HasContinue);

            view.SetMessage("안내", info: true);
            var message = root.Q<Label>("message");
            Assert.IsTrue(message.ClassListContains("title-message--info"));
            view.Show(TitleMenuView.Panel.Load);
            Assert.AreEqual(DisplayStyle.None, message.style.display.value); // 화면을 바꾸면 문구는 지운다
        }
    }

    public sealed class UiSoundHooksTests
    {
        [Test]
        public void SoundFor_ButtonAndBackClassAndNonButton()
        {
            var confirm = new Button();
            var back = new Button();
            back.AddToClassList(UiSoundHooks.BackClass);
            var label = new Label();
            confirm.Add(label);

            Assert.AreEqual(UiSound.Confirm, UiSoundHooks.SoundFor(confirm));
            Assert.AreEqual(UiSound.Confirm, UiSoundHooks.SoundFor(label)); // 버튼 안의 라벨을 눌러도 버튼 소리
            Assert.AreEqual(UiSound.Back, UiSoundHooks.SoundFor(back));
            Assert.IsNull(UiSoundHooks.SoundFor(new VisualElement()));

            confirm.SetEnabled(false);
            Assert.IsNull(UiSoundHooks.SoundFor(confirm));
        }

        [Test]
        public void NameCheckReferences_FromComponents()
        {
            var go = new UnityEngine.GameObject("t");
            try
            {
                var names = go.AddComponent<UiSounds>().AudioNames("src").Select(r => r.Name).ToArray();
                CollectionAssert.AreEquivalent(new[] { "UI", "Play_UI_Move", "Play_UI_Confirm", "Play_UI_Back" }, names);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
