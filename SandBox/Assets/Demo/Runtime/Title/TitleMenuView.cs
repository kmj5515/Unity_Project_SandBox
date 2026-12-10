using System;
using System.Collections.Generic;
using Audio;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// Title.uxml 트리를 감싼다. 패널은 넷: 기본(이어하기·새 게임·불러오기·설정·종료), 불러오기, 설정, 불러오는 중.
    /// 값은 들고 있지 않고 버튼·슬라이더 입력을 이벤트로 내보낸다.
    /// </summary>
    public sealed class TitleMenuView
    {
        public enum Panel
        {
            Main,
            Load,
            Settings,
            Loading,
        }

        private const string HiddenClass = "pm-panel--hidden";

        private readonly VisualElement root;
        private readonly Dictionary<Panel, VisualElement> panels = new();
        private readonly Dictionary<VolumeChannel, (SliderInt slider, Label value)> volumeRows = new();
        private readonly Button continueButton;
        private readonly Button newButton;
        private readonly Label continueDetail;
        private readonly Label message;
        private readonly Label loadingText;
        private readonly VisualElement loadingFill;

        public event Action ContinueClicked;
        public event Action NewGameClicked;
        public event Action LoadClicked;
        public event Action SettingsClicked;
        public event Action QuitClicked;
        public event Action BackClicked;
        public event Action ResetVolumeClicked;
        public event Action<VolumeChannel, int> VolumeEdited;

        public TitleMenuView(VisualElement root)
        {
            this.root = root ?? throw new ArgumentNullException(nameof(root));
            panels[Panel.Main] = root.Q("main-panel");
            panels[Panel.Load] = root.Q("load-panel");
            panels[Panel.Settings] = root.Q("settings-panel");
            panels[Panel.Loading] = root.Q("loading-panel");

            continueButton = root.Q<Button>("continue-button");
            newButton = root.Q<Button>("new-button");
            continueDetail = root.Q<Label>("continue-detail");
            message = root.Q<Label>("message");
            loadingText = root.Q<Label>("loading-text");
            loadingFill = root.Q("loading-fill");

            Bind("continue-button", () => ContinueClicked?.Invoke());
            Bind("new-button", () => NewGameClicked?.Invoke());
            Bind("load-button", () => LoadClicked?.Invoke());
            Bind("settings-button", () => SettingsClicked?.Invoke());
            Bind("quit-button", () => QuitClicked?.Invoke());
            Bind("load-back-button", () => BackClicked?.Invoke());
            Bind("settings-back-button", () => BackClicked?.Invoke());
            Bind("reset-button", () => ResetVolumeClicked?.Invoke());

            var slots = root.Q("load-slots");
            if (slots != null) Slots = new SaveSlotListView(slots, SaveSlotListView.Mode.Load);

            foreach (var channel in VolumeSettings.Channels)
            {
                var name = PauseMenuView.ElementName(channel);
                var slider = root.Q<SliderInt>(name);
                if (slider == null) continue;
                slider.lowValue = VolumeSettings.Min;
                slider.highValue = VolumeSettings.Max;
                var ch = channel;
                slider.RegisterValueChangedCallback(e => VolumeEdited?.Invoke(ch, e.newValue));
                volumeRows[channel] = (slider, root.Q<Label>(name + "-value"));
            }

            Show(Panel.Main);
        }

        /// <summary>불러오기 슬롯 목록. UXML에 load-slots가 없으면 null.</summary>
        public SaveSlotListView Slots { get; }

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

        public void ShowSettings()
        {
            Show(Panel.Settings);
            if (volumeRows.TryGetValue(VolumeChannel.Master, out var row)) row.slider.Focus();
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

        /// <summary>메뉴 아래 안내·오류 문구. null이면 숨긴다.</summary>
        public void SetMessage(string text)
        {
            if (message == null) return;
            message.text = text ?? "";
            message.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void SetLoading(float progress01, string text = null)
        {
            if (loadingFill != null) loadingFill.style.width = Length.Percent(Math.Clamp(progress01, 0f, 1f) * 100f);
            if (loadingText != null && text != null) loadingText.text = text;
        }

        public void ShowVolume(VolumeChannel channel, int value)
        {
            if (!volumeRows.TryGetValue(channel, out var row)) return;
            row.slider.SetValueWithoutNotify(value);
            if (row.value != null) row.value.text = $"{value}%";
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
