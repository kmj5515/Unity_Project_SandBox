using System;
using System.Collections.Generic;
using Audio;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// Settings.uxml(소리 + 화면) 한 덩어리를 볼륨·화면 설정에 잇는다. 타이틀 '설정'과 일시정지 '설정'이 함께 쓴다.
    /// 볼륨 값이 다른 곳에서 바뀌어도 따라가도록 VolumeSettings.Changed를 구독하므로 다 쓰면 Dispose한다.
    /// 화면 행은 단계 버튼(◀ ▶) 두 개와 값 라벨이다. 이름: display-{resolution|mode|vsync|quality}-{prev|next|value}
    /// </summary>
    public sealed class SettingsPanel : IDisposable
    {
        private readonly VisualElement root;
        private readonly VolumeSettings volume;
        private readonly DisplaySettings display;
        private readonly Dictionary<VolumeChannel, (SliderInt slider, Label value)> volumeRows = new();

        public SettingsPanel(VisualElement root, VolumeSettings volume, DisplaySettings display)
        {
            this.root = root ?? throw new ArgumentNullException(nameof(root));
            this.volume = volume ?? throw new ArgumentNullException(nameof(volume));
            this.display = display;

            foreach (var channel in VolumeSettings.Channels)
            {
                string name = ElementName(channel);
                var slider = root.Q<SliderInt>(name);
                if (slider == null) continue;
                slider.lowValue = VolumeSettings.Min;
                slider.highValue = VolumeSettings.Max;
                var ch = channel;
                slider.RegisterValueChangedCallback(e => volume.Set(ch, e.newValue));
                volumeRows[channel] = (slider, root.Q<Label>(name + "-value"));
            }
            var reset = root.Q<Button>("reset-button");
            if (reset != null) reset.clicked += volume.ResetToDefaults;
            volume.Changed += ShowVolume;

            if (display == null)
            {
                var section = root.Q("display-section");
                if (section != null) section.style.display = DisplayStyle.None;
                return;
            }
            BindStep("resolution", display.StepResolution);
            BindStep("mode", _ => display.ToggleFullscreen());
            BindStep("vsync", _ => display.ToggleVSync());
            BindStep("quality", display.StepQuality);
        }

        /// <summary>지금 값으로 다시 그린다(화면을 열 때).</summary>
        public void Refresh()
        {
            foreach (var channel in VolumeSettings.Channels) ShowVolume(channel, volume.Get(channel));
            if (display == null) return;
            display.Refresh();
            ShowDisplay();
        }

        public void FocusFirst()
        {
            if (volumeRows.TryGetValue(VolumeChannel.Master, out var row)) row.slider.Focus();
        }

        public void Dispose() => volume.Changed -= ShowVolume;

        /// <summary>UXML 요소 이름. 값 표시 라벨은 뒤에 "-value"를 붙인다.</summary>
        public static string ElementName(VolumeChannel channel) => channel switch
        {
            VolumeChannel.Master => "volume-master",
            VolumeChannel.Ambience => "volume-ambience",
            VolumeChannel.Sfx => "volume-sfx",
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };

        private void ShowVolume(VolumeChannel channel, int value)
        {
            if (!volumeRows.TryGetValue(channel, out var row)) return;
            row.slider.SetValueWithoutNotify(value);
            if (row.value != null) row.value.text = $"{value}%";
        }

        private void ShowDisplay()
        {
            SetText("resolution", display.ResolutionLabel);
            SetText("mode", display.ModeLabel);
            SetText("vsync", display.VSyncLabel);
            SetText("quality", display.QualityLabel);
        }

        private void BindStep(string key, Action<int> step)
        {
            var prev = root.Q<Button>($"display-{key}-prev");
            var next = root.Q<Button>($"display-{key}-next");
            if (prev != null) prev.clicked += () => { step(-1); ShowDisplay(); };
            if (next != null) next.clicked += () => { step(+1); ShowDisplay(); };
        }

        private void SetText(string key, string text)
        {
            var label = root.Q<Label>($"display-{key}-value");
            if (label != null) label.text = text;
        }
    }
}
