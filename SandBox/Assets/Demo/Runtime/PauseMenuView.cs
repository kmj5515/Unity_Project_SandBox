using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// PauseMenu.uxml 트리를 감싼다. 값은 들고 있지 않고 버튼 입력을 이벤트로 내보낸다.
    /// 패널은 셋: 기본(계속·저장·설정·타이틀로·종료), 저장 슬롯 선택, 설정(Settings.uxml, SettingsPanel이 연결).
    /// 알림(toast)은 메뉴가 닫혀 있어도 보인다.
    /// </summary>
    public sealed class PauseMenuView
    {
        public enum Panel
        {
            Main,
            Save,
            Settings,
        }

        private const string HiddenClass = "pm-overlay--hidden";
        private const string PanelHiddenClass = "pm-panel--hidden";
        private const string ToastHiddenClass = "pm-toast--hidden";
        private const string ToastErrorClass = "pm-toast--error";
        private const long ToastMs = 2200;

        private readonly VisualElement root;
        private readonly VisualElement overlay;
        private readonly Dictionary<Panel, VisualElement> panels = new();
        private readonly Button resumeButton;
        private readonly Label toast;
        private IVisualElementScheduledItem toastHide;

        public event Action ResumeClicked;
        public event Action QuitClicked;
        public event Action SaveClicked;
        public event Action SettingsClicked;
        public event Action TitleClicked;

        public PauseMenuView(VisualElement root)
        {
            this.root = root ?? throw new ArgumentNullException(nameof(root));
            overlay = root.Q("overlay") ?? root;
            panels[Panel.Main] = root.Q("panel");
            panels[Panel.Save] = root.Q("save-panel");
            panels[Panel.Settings] = root.Q("settings-panel");
            toast = root.Q<Label>("toast");

            resumeButton = root.Q<Button>("resume-button");
            if (resumeButton != null) resumeButton.clicked += () => ResumeClicked?.Invoke();
            Bind("quit-button", () => QuitClicked?.Invoke());
            Bind("save-button", () => SaveClicked?.Invoke());
            Bind("settings-button", () => SettingsClicked?.Invoke());
            Bind("title-button", () => TitleClicked?.Invoke());
            Bind("save-back-button", ShowMain);
            Bind("settings-back-button", ShowMain);

            var slotContainer = root.Q("save-slots");
            if (slotContainer != null) Slots = new SaveSlotListView(slotContainer, SaveSlotListView.Mode.Save);
        }

        /// <summary>저장 슬롯 목록. UXML에 save-slots가 없으면 null(저장 버튼도 숨긴다).</summary>
        public SaveSlotListView Slots { get; }

        /// <summary>설정 패널의 내용이 들어 있는 요소(SettingsPanel에 넘긴다). 없으면 null.</summary>
        public VisualElement SettingsRoot => panels[Panel.Settings];

        public Panel Current { get; private set; }

        public bool IsOpen => !overlay.ClassListContains(HiddenClass);

        public void SetOpen(bool open)
        {
            overlay.EnableInClassList(HiddenClass, !open);
            // 닫을 때 포커스를 풀어 둔다. 남아 있으면 걷는 키(WASD = UI 이동)·패드 A가 숨은 버튼에 전달된다.
            if (!open) root.focusController?.focusedElement?.Blur();
            ShowMain();
        }

        /// <summary>기본 패널로. 열면 '계속하기'에 포커스를 둬서 키보드·패드로 바로 고를 수 있게 한다.</summary>
        public void ShowMain()
        {
            Show(Panel.Main);
            if (IsOpen) resumeButton?.Focus();
        }

        public void ShowSave(IEnumerable<SaveSlotListView.Row> slotRows)
        {
            if (Slots == null || panels[Panel.Save] == null) return;
            Slots.Show(slotRows);
            Show(Panel.Save);
            Slots.FocusFirst();
        }

        public void ShowSettings()
        {
            if (panels[Panel.Settings] != null) Show(Panel.Settings);
        }

        /// <summary>저장·설정·타이틀로 버튼을 보일지(저장 담당이 없거나 타이틀 씬이 빌드에 없으면 숨긴다).</summary>
        public void SetAvailable(bool save, bool title)
        {
            SetDisplay("save-button", save && Slots != null);
            SetDisplay("settings-button", panels[Panel.Settings] != null);
            SetDisplay("title-button", title);
        }

        public void ShowToast(string text, bool error = false)
        {
            if (toast == null) return;
            toast.text = text;
            toast.EnableInClassList(ToastErrorClass, error);
            toast.RemoveFromClassList(ToastHiddenClass);
            toastHide?.Pause();
            toastHide = toast.schedule.Execute(() => toast.AddToClassList(ToastHiddenClass)).StartingIn(ToastMs);
        }

        private void Show(Panel panel)
        {
            Current = panel;
            foreach (var pair in panels)
                pair.Value?.EnableInClassList(PanelHiddenClass, pair.Key != panel);
        }

        private void SetDisplay(string name, bool visible)
        {
            var element = root.Q(name);
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Bind(string name, Action action)
        {
            var button = root.Q<Button>(name);
            if (button != null) button.clicked += action;
        }
    }
}
