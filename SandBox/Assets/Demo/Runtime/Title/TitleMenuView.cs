using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// Title.uxml 트리를 감싼다. 패널은 셋: 기본(이어하기·새 게임·불러오기·설정·종료), 불러오기, 설정(Settings.uxml, SettingsPanel이 연결).
    /// 값은 들고 있지 않고 버튼 입력을 이벤트로 내보낸다.
    /// </summary>
    public sealed class TitleMenuView
    {
        public enum Panel
        {
            Main,
            Load,
            Settings,
        }

        private const string HiddenClass = "pm-panel--hidden";
        private const string MessageInfoClass = "title-message--info";

        private readonly VisualElement root;
        private readonly Dictionary<Panel, VisualElement> panels = new();
        private readonly Button continueButton;
        private readonly Button newButton;
        private readonly Label continueDetail;
        private readonly Label message;

        public event Action ContinueClicked;
        public event Action NewGameClicked;
        public event Action LoadClicked;
        public event Action SettingsClicked;
        public event Action QuitClicked;
        public event Action BackClicked;

        public TitleMenuView(VisualElement root)
        {
            this.root = root ?? throw new ArgumentNullException(nameof(root));
            panels[Panel.Main] = root.Q("main-panel");
            panels[Panel.Load] = root.Q("load-panel");
            panels[Panel.Settings] = root.Q("settings-panel");

            continueButton = root.Q<Button>("continue-button");
            newButton = root.Q<Button>("new-button");
            continueDetail = root.Q<Label>("continue-detail");
            message = root.Q<Label>("message");

            Bind("continue-button", () => ContinueClicked?.Invoke());
            Bind("new-button", () => NewGameClicked?.Invoke());
            Bind("load-button", () => LoadClicked?.Invoke());
            Bind("settings-button", () => SettingsClicked?.Invoke());
            Bind("quit-button", () => QuitClicked?.Invoke());
            Bind("load-back-button", () => BackClicked?.Invoke());
            Bind("settings-back-button", () => BackClicked?.Invoke());

            var slots = root.Q("load-slots");
            if (slots != null) Slots = new SaveSlotListView(slots, SaveSlotListView.Mode.Load);

            Show(Panel.Main);
        }

        /// <summary>불러오기 슬롯 목록. UXML에 load-slots가 없으면 null.</summary>
        public SaveSlotListView Slots { get; }

        /// <summary>설정 패널(SettingsPanel에 넘긴다). 없으면 null.</summary>
        public VisualElement SettingsRoot => panels[Panel.Settings];

        public Panel Current { get; private set; }

        public bool HasContinue => continueButton != null && continueButton.style.display != DisplayStyle.None;

        public void Show(Panel panel)
        {
            Current = panel;
            foreach (var pair in panels)
                pair.Value?.EnableInClassList(HiddenClass, pair.Key != panel);
            SetMessage(null);
            if (panel == Panel.Main) FocusMain();
        }

        public void ShowLoad(IEnumerable<SaveSlotListView.Row> rows)
        {
            if (Slots == null) return;
            Slots.Show(rows);
            Show(Panel.Load);
            Slots.FocusFirst();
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

        private void Bind(string name, Action action)
        {
            var button = root.Q<Button>(name);
            if (button != null) button.clicked += action;
        }
    }
}
