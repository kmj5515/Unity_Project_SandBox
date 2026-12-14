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

        [Test]
        public void ScreenChange_RevertsAfterTimeout()
        {
            var display = new DisplaySettings();
            bool original = display.Fullscreen;
            display.ToggleFullscreen();
            Assert.IsTrue(display.HasPendingScreenChange);
            Assert.AreEqual(!original, display.Fullscreen);
            Assert.AreEqual(DisplaySettings.ConfirmSeconds, display.PendingSecondsLeft);

            Assert.IsFalse(display.TickPending(DisplaySettings.ConfirmSeconds - 1f));
            Assert.IsTrue(display.TickPending(1.5f), "시간이 다 되면 되돌린다");
            Assert.AreEqual(original, display.Fullscreen);
            Assert.IsFalse(display.HasPendingScreenChange);
            Assert.IsFalse(display.TickPending(1f), "대기 중이 아니면 아무것도 하지 않는다");
        }

        [Test]
        public void ScreenChange_RepeatedChangesRevertToFirstAndResetTimer()
        {
            var display = new DisplaySettings();
            bool original = display.Fullscreen;
            display.ToggleFullscreen();
            display.TickPending(6f);
            display.ToggleFullscreen(); // 다시 바꾸면 시간은 새로 세고, 되돌아갈 곳은 처음 화면
            Assert.AreEqual(DisplaySettings.ConfirmSeconds, display.PendingSecondsLeft);
            display.ToggleFullscreen();
            display.RevertScreen();
            Assert.AreEqual(original, display.Fullscreen);
        }

        [Test]
        public void ScreenChange_KeepClearsPending()
        {
            var display = new DisplaySettings();
            bool original = display.Fullscreen;
            display.ToggleFullscreen();
            display.KeepScreen();
            Assert.IsFalse(display.HasPendingScreenChange);
            Assert.IsFalse(display.TickPending(100f));
            Assert.AreEqual(!original, display.Fullscreen);
            display.RevertScreen(); // 유지한 뒤에는 되돌리지 않는다
            Assert.AreEqual(!original, display.Fullscreen);
            display.ToggleFullscreen();
            display.KeepScreen(); // 테스트가 바꾼 상태를 원래대로
        }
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

        [Test]
        public void PendingScreenChange_ShowsConfirm_DisposeReverts()
        {
            var root = Instantiate("Assets/Demo/UI/Settings.uxml");
            var display = new DisplaySettings();
            bool original = display.Fullscreen;
            var panel = new SettingsPanel(root, new VolumeSettings(new MemoryStore()), display);
            panel.Refresh();
            var confirm = root.Q("display-confirm");
            Assert.IsNotNull(confirm);
            Assert.AreEqual(DisplayStyle.None, confirm.style.display.value);

            display.ToggleFullscreen();
            panel.Refresh(); // 화면 버튼은 클릭 이벤트가 패널에서만 와서 직접 다시 그린다
            Assert.AreEqual(DisplayStyle.Flex, confirm.style.display.value);
            StringAssert.Contains($"{(int)DisplaySettings.ConfirmSeconds}초", root.Q<Label>("display-confirm-text").text);
            Assert.IsNotNull(root.Q<Button>("display-keep"));
            Assert.IsNotNull(root.Q<Button>("display-revert"));

            panel.Dispose(); // 확인하지 않고 화면이 사라지면 되돌린다
            Assert.IsFalse(display.HasPendingScreenChange);
            Assert.AreEqual(original, display.Fullscreen);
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
        public void TitleView_CoopPanel_HostJoinBusyAndBack()
        {
            var root = Instantiate("Assets/Demo/UI/Title.uxml");
            var view = new TitleMenuView(root);
            string joined = null;
            view.JoinClicked += a => joined = a;

            view.ShowCoop(null);
            Assert.AreEqual(TitleMenuView.Panel.Coop, view.Current);
            Assert.AreEqual(DisplayStyle.None, root.Q<Button>("coop-host-continue").style.display.value, "저장이 없으면 이어서 열기를 숨긴다");
            Assert.AreEqual("127.0.0.1", view.CoopAddress, "같은 PC 시험이 기본");
            Assert.IsTrue(root.Q<Button>("coop-back-button").ClassListContains(UiSoundHooks.BackClass));

            view.ShowCoop("자동 저장 · 1분");
            Assert.AreEqual(DisplayStyle.Flex, root.Q<Button>("coop-host-continue").style.display.value);
            Assert.AreEqual("자동 저장 · 1분", root.Q<Label>("coop-host-continue-detail").text);

            view.CoopAddress = " 10.0.0.2:8000 ";
            Assert.AreEqual("10.0.0.2:8000", view.CoopAddress);

            view.SetCoopBusy(true);
            Assert.IsFalse(root.Q<Button>("coop-join").enabledSelf);
            Assert.IsFalse(root.Q<Button>("coop-host-new").enabledSelf);
            Assert.IsTrue(root.Q<Button>("coop-back-button").enabledSelf, "돌아가기(취소)는 늘 된다");
            view.SetCoopStatus("연결하지 못했습니다.", error: true);
            var status = root.Q<Label>("coop-status");
            Assert.AreEqual(DisplayStyle.Flex, status.style.display.value);
            Assert.IsTrue(status.ClassListContains("coop-status--error"));

            view.SetCoopAvailable(false);
            Assert.AreEqual(DisplayStyle.None, root.Q<Button>("coop-button").style.display.value);
            Assert.IsNull(joined);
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

        [Test]
        public void TitleView_CreditsPanel_SwitchesAndHasBack()
        {
            var root = Instantiate("Assets/Demo/UI/Title.uxml");
            var view = new TitleMenuView(root);
            var main = root.Q("main-panel");
            var credits = root.Q("credits-panel");
            Assert.IsNotNull(credits);
            Assert.IsTrue(credits.ClassListContains("pm-panel--hidden"));

            // 설정·크레딧은 목록이 아니라 오른쪽 아래 아이콘 버튼. 종료는 목록 맨 아래에 남는다.
            var corner = root.Q("title-corner");
            var creditsButton = root.Q<Button>("credits-button");
            var settingsButton = root.Q<Button>("settings-button");
            Assert.AreSame(corner, creditsButton.parent);
            Assert.AreSame(corner, settingsButton.parent);
            Assert.IsTrue(creditsButton.ClassListContains("ui-hud-button"));
            Assert.IsTrue(settingsButton.ClassListContains("ui-hud-button"));
            Assert.AreEqual("크레딧", creditsButton.tooltip);
            Assert.AreEqual("설정", settingsButton.tooltip);
            Assert.AreEqual(main.childCount - 1, main.IndexOf(root.Q<Button>("quit-button")));
            Assert.IsFalse(corner.ClassListContains(TitleMenuView.CornerHiddenClass));

            view.ShowCredits();
            Assert.AreEqual(TitleMenuView.Panel.Credits, view.Current);
            Assert.IsFalse(credits.ClassListContains("pm-panel--hidden"));
            Assert.IsTrue(main.ClassListContains("pm-panel--hidden"));
            Assert.IsTrue(corner.ClassListContains(TitleMenuView.CornerHiddenClass), "다른 화면에서는 구석 버튼을 숨긴다");
            Assert.IsNotNull(view.CreditsScroll);
            var entries = view.CreditsScroll.Query(className: TitleMenuView.CreditsEntryClass).ToList();
            Assert.IsNotEmpty(entries);
            Assert.IsTrue(entries.All(e => e.focusable), "패드로 옮겨 다닐 수 있어야 한다");

            var back = root.Q<Button>("credits-back-button");
            Assert.IsNotNull(back);
            Assert.IsTrue(back.ClassListContains(UiSoundHooks.BackClass));
            Assert.IsTrue(credits.Query<Label>(className: InputPrompts.HintClass).ToList().Any(l => l.text == "Esc / B  돌아가기"));

            view.Show(TitleMenuView.Panel.Main);
            Assert.AreEqual(TitleMenuView.Panel.Main, view.Current);
            Assert.IsTrue(credits.ClassListContains("pm-panel--hidden"));
            Assert.IsFalse(main.ClassListContains("pm-panel--hidden"));
            Assert.IsFalse(corner.ClassListContains(TitleMenuView.CornerHiddenClass));
        }

        [Test]
        public void TitleCredits_ListsSoundSources()
        {
            var credits = Instantiate("Assets/Demo/UI/Title.uxml").Q("credits-panel");
            string text = string.Join("\n", credits.Query<Label>().ToList().Select(l => l.text));
            // 출처는 HelloWorld_WwiseProject/Originals/SFX/CREDITS.txt 기준
            foreach (var expected in new[]
                     {
                         "Kenney \"Impact Sounds\" 1.0", // 잔디·길 발소리
                         "by TinyWorlds", "by mikeask", // 나무 바닥
                         "Corsica_S", "Iwan Gabovitch", // 눈
                         "by rubberduck", // 젖은 땅
                         "\"Forest Ambience\"", "by Spring Spring", "by Ylmir", "by SketchMan3", "by IgnasD", "by WuxiaScrub",
                         "CC0 1.0", "Audiokinetic", "UniTask",
                     })
                StringAssert.Contains(expected, text);
            Assert.AreEqual("개발", credits.Q<Label>("credits-developer-name").text);
        }

        [Test]
        public void TitleUxml_HasBackdropBehindMenu()
        {
            var root = Instantiate("Assets/Demo/UI/Title.uxml").Q("root");
            var backdrop = root.Q<TitleBackdrop>("backdrop");
            Assert.IsNotNull(backdrop);
            Assert.AreEqual(0, root.IndexOf(backdrop), "맨 앞 자식이어야 메뉴 뒤에 그려진다");
            Assert.IsTrue(backdrop.ClassListContains(TitleBackdrop.UssClass));
            Assert.AreEqual(PickingMode.Ignore, backdrop.pickingMode);
            Assert.IsNotEmpty(backdrop.Children().ToList());
            Assert.IsTrue(backdrop.Query<VisualElement>().ToList().All(e => e.pickingMode == PickingMode.Ignore), "배경은 입력을 막지 않는다");
            Assert.IsTrue(backdrop.Animated);
        }

        [Test]
        public void TitleBackdrop_CanStopAnimation()
        {
            var backdrop = new TitleBackdrop { Animated = false };
            Assert.IsFalse(backdrop.Animated);
            backdrop.Animated = true;
            Assert.IsTrue(backdrop.Animated);
        }
    }

    public sealed class InputPromptsTests
    {
        private InputScheme saved;

        [SetUp]
        public void SetUp() => saved = InputPrompts.Current;

        [TearDown]
        public void TearDown() => InputPrompts.Use(saved);

        [TestCase(InputScheme.KeyboardMouse, "Esc", "E")]
        [TestCase(InputScheme.Xbox, "B", "X")]
        [TestCase(InputScheme.PlayStation, "○", "□")]
        public void Glyphs(InputScheme scheme, string back, string interact)
        {
            Assert.AreEqual(back, InputPrompts.Back(scheme));
            Assert.AreEqual(interact, InputPrompts.Interact(scheme));
        }

        [Test]
        public void FormatHint_ReplacesOnlyKey()
        {
            Assert.AreEqual("B  돌아가기", InputPrompts.FormatHint("Esc / B  돌아가기", InputScheme.Xbox));
            Assert.AreEqual("Esc  돌아가기", InputPrompts.FormatHint("B  돌아가기", InputScheme.KeyboardMouse));
            Assert.AreEqual("○  계속하기", InputPrompts.FormatHint("계속하기", InputScheme.PlayStation));
        }

        [Test]
        public void BindHints_FollowsSchemeUntilDetached()
        {
            InputPrompts.Use(InputScheme.KeyboardMouse);
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Demo/UI/PauseMenu.uxml").Instantiate();
            InputPrompts.BindHints(root);
            var hints = root.Query<Label>(className: InputPrompts.HintClass).ToList();
            Assert.IsNotEmpty(hints);
            Assert.IsTrue(hints.All(h => h.text.StartsWith("Esc  ")), string.Join(", ", hints.Select(h => h.text)));

            int heard = 0;
            void Count(InputScheme _) => heard++;
            InputPrompts.Changed += Count;
            InputPrompts.Use(InputScheme.Xbox);
            InputPrompts.Use(InputScheme.Xbox); // 같은 장치면 알리지 않는다
            InputPrompts.Changed -= Count;
            Assert.AreEqual(1, heard);
            Assert.IsTrue(hints.All(h => h.text.StartsWith("B  ")));
            Assert.AreEqual("B  계속하기", hints[0].text);
        }
    }

    public sealed class NetSessionTests
    {
        [TestCase("", "127.0.0.1", NetSession.DefaultPort)]
        [TestCase("  192.168.0.5  ", "192.168.0.5", NetSession.DefaultPort)]
        [TestCase("192.168.0.5:8000", "192.168.0.5", 8000)]
        [TestCase("localhost:7000", "localhost", 7000)]
        [TestCase("[::1]:7001", "::1", 7001)]
        [TestCase("[::1]", "::1", NetSession.DefaultPort)]
        [TestCase("fe80::1", "fe80::1", NetSession.DefaultPort)]
        public void TryParseAddress_Valid(string text, string host, int port)
        {
            Assert.IsTrue(NetSession.TryParseAddress(text, out var h, out var p, out var error), error);
            Assert.AreEqual(host, h);
            Assert.AreEqual(port, p);
        }

        [TestCase("1.2.3.4:0")]
        [TestCase("1.2.3.4:70000")]
        [TestCase("1.2.3.4:abc")]
        [TestCase(":7777")]
        [TestCase("[::1")]
        [TestCase("[::1]x")]
        [TestCase("my host")]
        public void TryParseAddress_Invalid(string text)
        {
            Assert.IsFalse(NetSession.TryParseAddress(text, out _, out _, out var error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void CommandLine_ParsesCoopArgsAmongUnityArgs()
        {
            var host = CoopCommandLine.Parse(new[] { "SandBox.exe", "-batchmode", "-coopHost", "-gameScene", "CoopTest", "-coopQuitAfter", "12.5", "-logFile", "x.log" });
            Assert.AreEqual(CoopCommandLine.StartAction.Host, host.Kind);
            Assert.AreEqual("CoopTest", host.GameScene);
            Assert.AreEqual(12.5f, host.QuitAfterSeconds);

            var join = CoopCommandLine.Parse(new[] { "SandBox.exe", "-coopJoin", "10.0.0.2:8000" });
            Assert.AreEqual(CoopCommandLine.StartAction.Join, join.Kind);
            Assert.AreEqual("10.0.0.2:8000", join.Address);

            var joinDefault = CoopCommandLine.Parse(new[] { "SandBox.exe", "-coopJoin", "-logFile", "y.log" });
            Assert.AreEqual(NetSession.DefaultAddress, joinDefault.Address, "주소가 없으면 이 PC");

            var none = CoopCommandLine.Parse(new[] { "SandBox.exe" });
            Assert.AreEqual(CoopCommandLine.StartAction.None, none.Kind);
            Assert.IsNull(none.GameScene);
            Assert.AreEqual(0f, none.QuitAfterSeconds);
        }

        [Test]
        public void CoopCommandLine_IsPlayModeClone_OnlyForVirtualProjects()
        {
            Assert.IsTrue(CoopCommandLine.IsPlayModeClone("C:/Proj/SandBox/Library/VP/mppm0d73cc34/Assets"));
            Assert.IsTrue(CoopCommandLine.IsPlayModeClone(@"C:\Proj\SandBox\Library\VP\mppm0d73cc34\Assets"));
            Assert.IsFalse(CoopCommandLine.IsPlayModeClone("C:/Proj/SandBox/Assets"));
            Assert.IsFalse(CoopCommandLine.IsPlayModeClone(null));
        }

        [Test]
        public void SingleMode_CanSave_LeaveIsNoOp()
        {
            Assert.AreEqual(SessionMode.Single, NetSession.Mode);
            Assert.IsTrue(NetSession.CanSaveWorld);
            NetSession.Leave();
            Assert.AreEqual(SessionMode.Single, NetSession.Mode);
        }

        [Test]
        public void ClientMode_CannotSave_DisconnectReportsAndResets()
        {
            string heard = null;
            void OnDisconnected(string r) => heard = r;
            NetSession.Disconnected += OnDisconnected;
            try
            {
                NetSession.SetMode(SessionMode.Client);
                Assert.IsFalse(NetSession.CanSaveWorld);
                Assert.IsTrue(NetSession.IsMultiplayer);
                NetSession.ReportDisconnected("방이 닫혔습니다.");
                Assert.AreEqual(SessionMode.Single, NetSession.Mode);
                Assert.AreEqual("방이 닫혔습니다.", heard);
                Assert.AreEqual("방이 닫혔습니다.", NetSession.LastDisconnectReason);
            }
            finally
            {
                NetSession.Disconnected -= OnDisconnected;
                NetSession.SetMode(SessionMode.Single);
                NetSession.LastDisconnectReason = null;
            }
        }

        [Test]
        public void GamePause_InMultiplayer_DoesNotStopTime()
        {
            var owner = new object();
            float before = UnityEngine.Time.timeScale;
            NetSession.SetMode(SessionMode.Host);
            try
            {
                GamePause.Pause(owner);
                Assert.IsTrue(GamePause.IsPaused, "입력은 막힌다");
                Assert.AreEqual(before, UnityEngine.Time.timeScale, "세계 시간은 그대로");
            }
            finally
            {
                GamePause.Resume(owner);
                NetSession.SetMode(SessionMode.Single);
            }
            Assert.AreEqual(before, UnityEngine.Time.timeScale);
        }
    }

    public sealed class LoadingGateTests
    {
        [TearDown]
        public void TearDown() => LoadingGate.Clear();

        [Test]
        public void HoldRelease_CountsDistinctHolders()
        {
            LoadingGate.Clear();
            var a = new object();
            var b = new object();
            Assert.IsFalse(LoadingGate.IsHeld);
            LoadingGate.Hold(a);
            LoadingGate.Hold(a); // 같은 주체는 한 번
            LoadingGate.Hold(b);
            Assert.AreEqual(2, LoadingGate.Count);
            LoadingGate.Release(a);
            Assert.IsTrue(LoadingGate.IsHeld);
            LoadingGate.Release(b);
            LoadingGate.Release(b); // 두 번 풀어도 괜찮다
            Assert.IsFalse(LoadingGate.IsHeld);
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
