using System;
using System.Collections.Generic;
using Audio;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>PauseMenu.uxml 트리를 감싼다. 값은 들고 있지 않고 버튼·슬라이더 입력을 이벤트로 내보낸다.</summary>
    public sealed class PauseMenuView
    {
        private const string HiddenClass = "pm-overlay--hidden";

        private readonly VisualElement overlay;
        private readonly Button resumeButton;
        private readonly Dictionary<VolumeChannel, (SliderInt slider, Label value)> rows = new();

        public event Action ResumeClicked;
        public event Action ResetClicked;
        public event Action QuitClicked;
        public event Action<VolumeChannel, int> VolumeEdited;

        public PauseMenuView(VisualElement root)
        {
            overlay = root.Q("overlay") ?? root;
            resumeButton = root.Q<Button>("resume-button");
            if (resumeButton != null) resumeButton.clicked += () => ResumeClicked?.Invoke();
            var reset = root.Q<Button>("reset-button");
            if (reset != null) reset.clicked += () => ResetClicked?.Invoke();
            var quit = root.Q<Button>("quit-button");
            if (quit != null) quit.clicked += () => QuitClicked?.Invoke();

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

        public bool IsOpen => !overlay.ClassListContains(HiddenClass);

        public void SetOpen(bool open)
        {
            overlay.EnableInClassList(HiddenClass, !open);
            // 열면 '계속하기'에 포커스를 둬서 키보드·패드로 바로 고를 수 있게 한다.
            if (open) resumeButton?.Focus();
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
    }
}
