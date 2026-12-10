using System;
using System.Collections.Generic;
using Audio;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// PauseMenu.uxml 트리를 감싼다. 값은 들고 있지 않고 버튼·슬라이더 입력을 이벤트로 내보낸다.
    /// 패널은 둘이다: 기본(계속·저장·볼륨·타이틀로·종료)과 저장 슬롯 선택. 알림(toast)은 메뉴가 닫혀 있어도 보인다.
    /// </summary>
    public sealed class PauseMenuView
    {
        private const string HiddenClass = "pm-overlay--hidden";
        private const string PanelHiddenClass = "pm-panel--hidden";
        private const string ToastHiddenClass = "pm-toast--hidden";
        private const string ToastErrorClass = "pm-toast--error";
        private const long ToastMs = 2200;

        private readonly VisualElement overlay;
        private readonly VisualElement mainPanel;
        private readonly VisualElement savePanel;
        private readonly Button resumeButton;
        private readonly Label toast;
        private readonly Dictionary<VolumeChannel, (SliderInt slider, Label value)> rows = new();
        private IVisualElementScheduledItem toastHide;

        public event Action ResumeClicked;
        public event Action ResetClicked;
        public event Action QuitClicked;
        public event Action SaveClicked;
        public event Action TitleClicked;
        public event Action<VolumeChannel, int> VolumeEdited;

        private readonly VisualElement root;

        public PauseMenuView(VisualElement root)
        {
            this.root = root;
            overlay = root.Q("overlay") ?? root;
            mainPanel = root.Q("panel");
            savePanel = root.Q("save-panel");
            toast = root.Q<Label>("toast");

            resumeButton = root.Q<Button>("resume-button");
            if (resumeButton != null) resumeButton.clicked += () => ResumeClicked?.Invoke();
            Bind(root, "reset-button", () => ResetClicked?.Invoke());
            Bind(root, "quit-button", () => QuitClicked?.Invoke());
            Bind(root, "save-button", () => SaveClicked?.Invoke());
            Bind(root, "title-button", () => TitleClicked?.Invoke());
            Bind(root, "save-back-button", ShowMain);

            var slotContainer = root.Q("save-slots");
            if (slotContainer != null) Slots = new SaveSlotListView(slotContainer, SaveSlotListView.Mode.Save);

            foreach (var channel in VolumeSettings.Channels)
            {
                var name = ElementName(channel);
                var slider = root.Q<SliderInt>(name);
                if (slider == null) continue;
                slider.lowValue = VolumeSettings.Min;
                slider.highValue = VolumeSettings.Max;
                var label = root.Q<Label>(name + "-value");
                var ch = channel;
                slider.RegisterValueChangedCallback(e => VolumeEdited?.Invoke(ch, e.newValue));
                rows[channel] = (slider, label);
            }
        }

        /// <summary>저장 슬롯 목록. UXML에 save-slots가 없으면 null(저장 버튼도 숨긴다).</summary>
        public SaveSlotListView Slots { get; }

        public bool IsOpen => !overlay.ClassListContains(HiddenClass);
        public bool IsSaveOpen => savePanel != null && !savePanel.ClassListContains(PanelHiddenClass);

        public void SetOpen(bool open)
        {
            overlay.EnableInClassList(HiddenClass, !open);
            ShowMain();
        }

        /// <summary>기본 패널로. 열면 '계속하기'에 포커스를 둬서 키보드·패드로 바로 고를 수 있게 한다.</summary>
        public void ShowMain()
        {
            savePanel?.AddToClassList(PanelHiddenClass);
            mainPanel?.RemoveFromClassList(PanelHiddenClass);
            if (IsOpen) resumeButton?.Focus();
        }

        public void ShowSave(IEnumerable<SaveSlotListView.Row> slotRows)
        {
            if (Slots == null || savePanel == null) return;
            Slots.Show(slotRows);
            mainPanel?.AddToClassList(PanelHiddenClass);
            savePanel.RemoveFromClassList(PanelHiddenClass);
            Slots.FocusFirst();
        }

        /// <summary>저장·타이틀로 버튼을 보일지(저장 담당이 없거나 타이틀 씬이 빌드에 없으면 숨긴다).</summary>
        public void SetAvailable(bool save, bool title)
        {
            SetDisplay("save-button", save && Slots != null);
            SetDisplay("title-button", title);
        }

        private void SetDisplay(string name, bool visible)
        {
            var element = root.Q(name);
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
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

        public void ShowVolume(VolumeChannel channel, int value)
        {
            if (!rows.TryGetValue(channel, out var row)) return;
            row.slider.SetValueWithoutNotify(value);
            if (row.value != null) row.value.text = $"{value}%";
        }

        /// <summary>UXML 요소 이름. 값 표시 라벨은 뒤에 "-value"를 붙인다.</summary>
        public static string ElementName(VolumeChannel channel) => channel switch
        {
            VolumeChannel.Master => "volume-master",
            VolumeChannel.Ambience => "volume-ambience",
            VolumeChannel.Sfx => "volume-sfx",
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };

        private static void Bind(VisualElement root, string name, Action action)
        {
            var button = root.Q<Button>(name);
            if (button != null) button.clicked += action;
        }
    }
}
