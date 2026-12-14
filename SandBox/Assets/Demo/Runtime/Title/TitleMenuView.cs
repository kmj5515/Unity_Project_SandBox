using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// Title.uxml 트리를 감싼다. 패널은 다섯: 기본(이어하기·새 게임·불러오기·같이 하기·설정·크레딧·종료), 불러오기,
    /// 같이 하기(방 열기·참가), 설정(Settings.uxml, SettingsPanel이 연결), 크레딧.
    /// 값은 들고 있지 않고 버튼 입력을 이벤트로 내보낸다.
    /// 크레딧 항목(credits-entry)은 패드·키보드로 옮겨 다닐 수 있고, 포커스가 가면 목록이 그 항목까지 스크롤된다.
    /// </summary>
    public sealed class TitleMenuView
    {
        public enum Panel
        {
            Main,
            Load,
            Settings,
            Credits,
            Coop,
        }

        public const string CreditsEntryClass = "credits-entry";
        public const string CreditsHeadingClass = "credits-heading";

        private const string HiddenClass = "pm-panel--hidden";
        private const string MessageInfoClass = "title-message--info";
        public const string CornerHiddenClass = "title-corner--hidden";

        private readonly VisualElement root;
        private readonly Dictionary<Panel, VisualElement> panels = new();
        private readonly Button continueButton;
        private readonly Button newButton;
        private readonly Button creditsButton;
        private readonly Button settingsButton;
        private readonly VisualElement corner;
        private readonly Label continueDetail;
        private readonly Label message;
        private readonly ScrollView creditsScroll;
        private readonly Button coopButton;
        private readonly Button hostContinueButton;
        private readonly Label hostContinueDetail;
        private readonly TextField coopAddress;
        private readonly Label coopStatus;
        private readonly List<Button> coopActions = new();

        public event Action ContinueClicked;
        public event Action NewGameClicked;
        public event Action LoadClicked;
        public event Action SettingsClicked;
        public event Action CreditsClicked;
        public event Action QuitClicked;
        public event Action BackClicked;
        public event Action CoopClicked;
        public event Action HostContinueClicked;
        public event Action HostNewClicked;

        /// <summary>참가를 눌렀을 때(주소 칸의 글).</summary>
        public event Action<string> JoinClicked;

        public TitleMenuView(VisualElement root)
        {
            this.root = root ?? throw new ArgumentNullException(nameof(root));
            panels[Panel.Main] = root.Q("main-panel");
            panels[Panel.Load] = root.Q("load-panel");
            panels[Panel.Settings] = root.Q("settings-panel");
            panels[Panel.Credits] = root.Q("credits-panel");
            panels[Panel.Coop] = root.Q("coop-panel");

            continueButton = root.Q<Button>("continue-button");
            newButton = root.Q<Button>("new-button");
            creditsButton = root.Q<Button>("credits-button");
            settingsButton = root.Q<Button>("settings-button");
            corner = root.Q("title-corner");
            UiKit.IconButtons.DecorateHud(settingsButton, UiKit.UiIconKind.Gear, "설정");
            UiKit.IconButtons.DecorateHud(creditsButton, UiKit.UiIconKind.Info, "크레딧");
            continueDetail = root.Q<Label>("continue-detail");
            message = root.Q<Label>("message");

            Bind("continue-button", () => ContinueClicked?.Invoke());
            Bind("new-button", () => NewGameClicked?.Invoke());
            Bind("load-button", () => LoadClicked?.Invoke());
            Bind("settings-button", () => SettingsClicked?.Invoke());
            Bind("credits-button", () => CreditsClicked?.Invoke());
            Bind("quit-button", () => QuitClicked?.Invoke());
            Bind("load-back-button", () => BackClicked?.Invoke());
            Bind("settings-back-button", () => BackClicked?.Invoke());
            Bind("credits-back-button", () => BackClicked?.Invoke());
            Bind("coop-button", () => CoopClicked?.Invoke());
            Bind("coop-host-continue", () => HostContinueClicked?.Invoke());
            Bind("coop-host-new", () => HostNewClicked?.Invoke());
            Bind("coop-join", () => JoinClicked?.Invoke(CoopAddress));
            Bind("coop-back-button", () => BackClicked?.Invoke());

            coopButton = root.Q<Button>("coop-button");
            hostContinueButton = root.Q<Button>("coop-host-continue");
            hostContinueDetail = root.Q<Label>("coop-host-continue-detail");
            coopAddress = root.Q<TextField>("coop-address");
            coopStatus = root.Q<Label>("coop-status");
            foreach (var name in new[] { "coop-host-continue", "coop-host-new", "coop-join" })
            {
                var button = root.Q<Button>(name);
                if (button != null) coopActions.Add(button);
            }
            // 주소 칸에서 Enter = 참가
            coopAddress?.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                if (CoopBusy) return;
                JoinClicked?.Invoke(CoopAddress);
                e.StopPropagation();
            }, TrickleDown.TrickleDown);

            var slots = root.Q("load-slots");
            if (slots != null) Slots = new SaveSlotListView(slots, SaveSlotListView.Mode.Load);

            creditsScroll = root.Q<ScrollView>("credits-scroll");
            creditsScroll?.RegisterCallback<FocusInEvent>(OnCreditsFocus);

            Show(Panel.Main);
        }

        /// <summary>불러오기 슬롯 목록. UXML에 load-slots가 없으면 null.</summary>
        public SaveSlotListView Slots { get; }

        /// <summary>설정 패널(SettingsPanel에 넘긴다). 없으면 null.</summary>
        public VisualElement SettingsRoot => panels[Panel.Settings];

        public Panel Current { get; private set; }

        public bool HasContinue => continueButton != null && continueButton.style.display != DisplayStyle.None;

        /// <summary>같이 하기 주소 칸의 글(앞뒤 공백 제외).</summary>
        public string CoopAddress
        {
            get => coopAddress?.value?.Trim() ?? "";
            set { if (coopAddress != null) coopAddress.value = value ?? ""; }
        }

        /// <summary>방을 열거나 들어가는 중(버튼을 막아 둔다).</summary>
        public bool CoopBusy { get; private set; }

        /// <summary>크레딧 목록. UXML에 credits-scroll이 없으면 null.</summary>
        public ScrollView CreditsScroll => creditsScroll;

        public void Show(Panel panel)
        {
            var previous = Current;
            Current = panel;
            foreach (var pair in panels)
                pair.Value?.EnableInClassList(HiddenClass, pair.Key != panel);
            SetMessage(null);
            corner?.EnableInClassList(CornerHiddenClass, panel != Panel.Main); // 구석 버튼은 메인에서만
            if (panel != Panel.Main) return;
            // 크레딧·설정·같이 하기에서 돌아오면 그 버튼에 포커스(패드로 다시 열기 쉽게)
            if (previous == Panel.Credits && creditsButton != null) creditsButton.Focus();
            else if (previous == Panel.Settings && settingsButton != null) settingsButton.Focus();
            else if (previous == Panel.Coop && coopButton != null) coopButton.Focus();
            else FocusMain();
        }

        public void ShowLoad(IEnumerable<SaveSlotListView.Row> rows)
        {
            if (Slots == null) return;
            Slots.Show(rows);
            Show(Panel.Load);
            Slots.FocusFirst();
        }

        /// <summary>크레딧을 맨 위부터 보여 주고 첫 항목에 포커스.</summary>
        public void ShowCredits()
        {
            if (panels[Panel.Credits] == null) return;
            Show(Panel.Credits);
            if (creditsScroll == null) return;
            creditsScroll.scrollOffset = Vector2.zero;
            creditsScroll.Q(className: CreditsEntryClass)?.Focus();
        }

        /// <summary>같이 하기 화면. hostContinueSummary가 null이면 '이어서 방 열기'를 숨긴다.</summary>
        public void ShowCoop(string hostContinueSummary)
        {
            if (panels[Panel.Coop] == null) return;
            if (hostContinueButton != null)
                hostContinueButton.style.display = hostContinueSummary != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (hostContinueDetail != null) hostContinueDetail.text = hostContinueSummary ?? "";
            SetCoopBusy(false);
            SetCoopStatus(null);
            Show(Panel.Coop);
            if (hostContinueSummary != null) hostContinueButton.Focus();
            else root.Q<Button>("coop-host-new")?.Focus();
        }

        /// <summary>같이 하기 메뉴를 보일지(네트워크 구현이 없으면 숨긴다).</summary>
        public void SetCoopAvailable(bool available)
        {
            if (coopButton != null) coopButton.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>같이 하기 화면의 진행·오류 문구. null이면 숨긴다.</summary>
        public void SetCoopStatus(string text, bool error = false)
        {
            if (coopStatus == null) return;
            coopStatus.text = text ?? "";
            coopStatus.EnableInClassList("coop-status--error", error);
            coopStatus.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>여는·들어가는 동안 방 열기·참가 버튼과 주소 칸을 막는다. 돌아가기(취소)는 둔다.</summary>
        public void SetCoopBusy(bool busy)
        {
            CoopBusy = busy;
            foreach (var button in coopActions) button.SetEnabled(!busy);
            coopAddress?.SetEnabled(!busy);
        }

        /// <summary>이어하기 버튼. summary가 null이면 숨긴다.</summary>
        public void SetContinue(string summary)
        {
            if (continueButton == null) return;
            continueButton.style.display = summary != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (continueDetail != null) continueDetail.text = summary ?? "";
        }

        public void SetLoadEnabled(bool enabled) => root.Q<Button>("load-button")?.SetEnabled(enabled);

        public void SetVersion(string text)
        {
            var label = root.Q<Label>("version");
            if (label != null) label.text = text;
        }

        /// <summary>메뉴 아래 문구. null이면 숨긴다. info면 안내(파란색), 아니면 오류(경고색).</summary>
        public void SetMessage(string text, bool info = false)
        {
            if (message == null) return;
            message.text = text ?? "";
            message.EnableInClassList(MessageInfoClass, info);
            message.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void FocusMain()
        {
            if (HasContinue) continueButton.Focus();
            else newButton?.Focus();
        }

        // 포커스가 간 항목이 보이게 스크롤. 구역 첫 항목이면 제목도 같이 보이게 제목부터 맞춘다.
        private void OnCreditsFocus(FocusInEvent evt)
        {
            if (evt.target is not VisualElement entry || !entry.ClassListContains(CreditsEntryClass)) return;
            // 막 열려 아직 배치 전이면 건너뛴다(열 때는 맨 위라 첫 항목이 이미 보인다)
            float viewport = creditsScroll.contentViewport.layout.height;
            if (float.IsNaN(viewport) || viewport <= 0f) return;
            var parent = entry.parent;
            int index = parent?.IndexOf(entry) ?? -1;
            if (index > 0 && parent[index - 1].ClassListContains(CreditsHeadingClass)) creditsScroll.ScrollTo(parent[index - 1]);
            creditsScroll.ScrollTo(entry);
        }

        private void Bind(string name, Action action)
        {
            var button = root.Q<Button>(name);
            if (button != null) button.clicked += action;
        }
    }
}
