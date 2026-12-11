using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Weather.UI
{
    /// <summary>
    /// 관리자 화면의 UI Toolkit 부분. WeatherAdminScreen.uxml 트리를 받아 카드·막대를 채우고,
    /// 누르면 WeatherSystem을 바꾸고, Refresh 때 지금 값과 Wwise로 보낸 값을 그린다.
    /// MonoBehaviour와 떨어져 있어 테스트에서 UXML만 불러 바로 확인할 수 있다.
    /// 묶인 날씨가 따라가기(<see cref="WeatherSystem.IsFollower"/>, 같이 하기의 참가자)면 읽기 전용이다:
    /// 계절·날씨·시간·속도·번개 조작을 끄고 안내 문구를 띄운다(값 보기와 사운드 존 표시는 그대로).
    /// </summary>
    public sealed class WeatherAdminView
    {
        /// <summary>읽기 전용일 때 띄우는 안내.</summary>
        public const string ReadOnlyText = "날씨는 방을 연 사람만 바꿀 수 있습니다";

        public static readonly string[] SpeedLabels = { "정지", "1분/초", "10분/초", "1시간/초" };
        public static readonly float[] SpeedValues = { 0f, 1f / 60f, 10f / 60f, 1f };

        /// <summary>RTPC 줄이 "방금 보냄"으로 빛나는 시간(초).</summary>
        public const float SentFlashSeconds = 0.5f;
        /// <summary>번개 알림이 남아 있는 시간(초, 천둥 도착 뒤).</summary>
        public const float LightningToastSeconds = 3f;

        private const string Selected = "wa-selected";

        private readonly VisualElement root;
        private readonly VisualElement panel;
        private readonly Button openButton;
        private readonly Label summary;
        private readonly Label clock;
        private readonly Label lightningToast;
        private readonly Label soundStatus;
        private readonly VisualElement soundStates;
        private readonly VisualElement soundRtpcs;
        private readonly SkyTimeBar timeBar;
        private readonly Button[] seasonCards = new Button[4];
        private readonly Button[] weatherCards = new Button[4];
        private readonly Button[] speedButtons = new Button[SpeedLabels.Length];
        private readonly Meter[] meters;
        private readonly Dictionary<string, Meter> rtpcRows = new();
        private readonly Label seasonChip;
        private readonly Label weatherChip;
        private readonly Button zonesButton;
        private readonly Button lightningButton;
        private readonly Label readOnlyNote;

        private WeatherSystem state;
        private bool readOnly;
        private bool open;
        private float now;
        private LightningStrike? lastStrike;
        private float lastStrikeTime;
        private string lastSummary;
        private string lastStatus;

        private sealed class Meter
        {
            public VisualElement Row;
            public VisualElement Fill;
            public Label Value;
            public float Shown = float.NaN;
            public float SentAt = -100f;
        }

        public WeatherAdminView(VisualElement root)
        {
            this.root = root ?? throw new ArgumentNullException(nameof(root));
            panel = Q<VisualElement>("panel");
            openButton = Q<Button>("open-button");
            summary = Q<Label>("summary");
            clock = Q<Label>("clock");
            lightningToast = Q<Label>("lightning-toast");
            soundStatus = Q<Label>("sound-status");
            soundStates = Q<VisualElement>("sound-states");
            soundRtpcs = Q<VisualElement>("sound-rtpcs");

            openButton.clicked += () => SetOpen(true);
            UiKit.IconButtons.DecorateHud(openButton, UiKit.UiIconKind.Weather, "날씨", "F2", "날씨 관리자 (F2)");
            Q<Button>("close-button").clicked += () => SetOpen(false);
            lightningButton = Q<Button>("lightning-button");
            lightningButton.clicked += Strike;
            zonesButton = Q<Button>("zones-button");
            zonesButton.clicked += ToggleZones;

            var seasonHost = Q<VisualElement>("season-cards");
            for (int i = 0; i < seasonCards.Length; i++)
            {
                var season = (Season)i;
                var card = Card(WeatherLabels.Of(season), () => SelectSeason(season));
                var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
                swatch.AddToClassList("wa-swatch");
                swatch.AddToClassList("wa-swatch--" + season.ToString().ToLowerInvariant());
                card.Insert(0, swatch);
                seasonHost.Add(seasonCards[i] = card);
            }

            var weatherHost = Q<VisualElement>("weather-cards");
            for (int i = 0; i < weatherCards.Length; i++)
            {
                var weather = (WeatherKind)i;
                var card = Card(WeatherLabels.Of(weather), () => SelectWeather(weather));
                card.Insert(0, new WeatherIconElement(weather));
                weatherHost.Add(weatherCards[i] = card);
            }

            timeBar = new SkyTimeBar { name = "time-bar" };
            timeBar.HoursChanged += SetTime;
            Q<VisualElement>("time-bar-host").Add(timeBar);

            var speedHost = Q<VisualElement>("speed-buttons");
            for (int i = 0; i < speedButtons.Length; i++)
            {
                int index = i;
                var button = new Button(() => SetSpeed(index)) { text = SpeedLabels[i] };
                button.AddToClassList("wa-segment");
                speedHost.Add(speedButtons[i] = button);
            }

            var meterHost = Q<VisualElement>("meters");
            meters = new[]
            {
                AddMeter(meterHost, "강수"),
                AddMeter(meterHost, "바람"),
                AddMeter(meterHost, "구름"),
                AddMeter(meterHost, "땅 젖음"),
                AddMeter(meterHost, "적설"),
            };

            seasonChip = Chip(soundStates);
            weatherChip = Chip(soundStates);

            // 읽기 전용 안내(UXML에 두지 않고 여기서 만든다). 본문 맨 위.
            readOnlyNote = new Label(ReadOnlyText) { name = "readonly-note" };
            readOnlyNote.AddToClassList("wa-status");
            readOnlyNote.AddToClassList("wa-warn");
            readOnlyNote.style.display = DisplayStyle.None;
            (root.Q("body") ?? panel).Insert(0, readOnlyNote);

            SetOpen(false);
        }

        public bool IsOpen => open;
        public VisualElement Root => root;

        /// <summary>묶인 날씨가 따라가기라 조작할 수 없는지.</summary>
        public bool IsReadOnly => readOnly;

        public void Bind(WeatherSystem system)
        {
            state = system;
            UpdateReadOnly();
        }

        // 따라가기 여부가 바뀔 때만 버튼을 켜고 끈다(매 프레임 불려도 할당 없음).
        private void UpdateReadOnly()
        {
            bool value = state != null && state.IsFollower;
            if (value == readOnly) return;
            readOnly = value;
            foreach (var card in seasonCards) card.SetEnabled(!value);
            foreach (var card in weatherCards) card.SetEnabled(!value);
            foreach (var button in speedButtons) button.SetEnabled(!value);
            timeBar.SetEnabled(!value);
            lightningButton.SetEnabled(!value);
            readOnlyNote.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private bool Editable => state != null && !state.IsFollower;

        public void SetOpen(bool value)
        {
            open = value;
            if (value) RefreshZonesButton(); // 다른 곳에서 바뀌었을 수 있다
            panel.EnableInClassList("wa-panel--hidden", !value);
            openButton.EnableInClassList("wa-open--hidden", value);
        }

        public void Toggle() => SetOpen(!open);

        public void SetOpenButtonVisible(bool visible) => openButton.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        // ───────── 조작(버튼이 부르는 것과 같음, 테스트도 이걸 부른다) ─────────

        // 읽기 전용이면 아무것도 바꾸지 않는다(버튼이 꺼져 있어도 키·테스트로 불릴 수 있다).

        public void SelectSeason(Season season)
        {
            if (Editable) state.SetSeason(season);
        }

        public void SelectWeather(WeatherKind weather)
        {
            if (Editable) state.SetWeather(weather);
        }

        public void SetTime(float hours)
        {
            if (Editable) state.SetTimeOfDay(hours);
        }

        public void SetSpeed(int index)
        {
            if (!Editable || index < 0 || index >= SpeedValues.Length) return;
            state.HoursPerSecond = SpeedValues[index];
        }

        public void Strike()
        {
            if (Editable) state.StrikeLightning();
        }

        /// <summary>게임 화면의 사운드 존 영역 표시를 켜고 끈다(Audio.AudioZoneDebugDraw).</summary>
        public void ToggleZones()
        {
            Audio.AudioZoneDebugDraw.Visible = !Audio.AudioZoneDebugDraw.Visible;
            RefreshZonesButton();
        }

        private void RefreshZonesButton()
        {
            bool on = Audio.AudioZoneDebugDraw.Visible;
            zonesButton.EnableInClassList(Selected, on);
            zonesButton.text = on ? "사운드 존 영역 표시 중 · 끄기" : "사운드 존 영역 보기";
        }

        /// <summary>번개 알림. WeatherDirector.Lightning에 연결한다.</summary>
        public void OnLightning(LightningStrike strike)
        {
            lastStrike = strike;
            lastStrikeTime = now;
        }

        public static int SpeedIndex(float hoursPerSecond)
        {
            for (int i = 0; i < SpeedValues.Length; i++)
                if (Mathf.Approximately(SpeedValues[i], hoursPerSecond)) return i;
            return -1;
        }

        // ───────── 그리기 ─────────

        /// <param name="audio">소리 연결 전이면 null.</param>
        /// <param name="time">지금 시각(초, unscaled). 알림·강조 시간 계산용.</param>
        public void Refresh(WeatherAudio audio, float time)
        {
            now = time;
            UpdateReadOnly();
            if (state == null) return;

            for (int i = 0; i < seasonCards.Length; i++) seasonCards[i].EnableInClassList(Selected, i == (int)state.Season);
            for (int i = 0; i < weatherCards.Length; i++) weatherCards[i].EnableInClassList(Selected, i == (int)state.Weather);
            int speed = SpeedIndex(state.HoursPerSecond);
            for (int i = 0; i < speedButtons.Length; i++) speedButtons[i].EnableInClassList(Selected, i == speed);

            string clockText = WeatherLabels.Clock(state.TimeOfDay);
            SetText(clock, clockText);
            string text = $"{WeatherLabels.Of(state.Season)} · {WeatherLabels.Of(state.Weather)} · {clockText}";
            if (text != lastSummary) summary.text = lastSummary = text;
            timeBar.SetValue(state.TimeOfDay, state.Season);

            SetMeter(meters[0], state.Precipitation, "0");
            SetMeter(meters[1], state.Wind, "0");
            SetMeter(meters[2], state.Cloudiness, "0");
            SetMeter(meters[3], state.Wetness, "0");
            SetMeter(meters[4], state.SnowCover, "0");

            RefreshLightning(audio);
            RefreshSound(audio);
        }

        private void RefreshLightning(WeatherAudio audio)
        {
            if (lastStrike is not { } strike)
            {
                lightningToast.EnableInClassList("wa-toast--hidden", true);
                return;
            }

            float elapsed = now - lastStrikeTime;
            float untilThunder = strike.ThunderDelaySeconds - elapsed;
            if (untilThunder < -LightningToastSeconds)
            {
                lastStrike = null;
                lightningToast.EnableInClassList("wa-toast--hidden", true);
                return;
            }

            string thunder = untilThunder > 0f ? $"천둥까지 {untilThunder:0.0}초" : audio != null && !audio.Silenced ? "천둥 소리 보냄" : "천둥 도착";
            SetText(lightningToast, $"번개 {strike.DistanceKm:0.0}km  ·  {thunder}");
            lightningToast.EnableInClassList("wa-toast--hidden", false);
            lightningToast.EnableInClassList("wa-toast--arrived", untilThunder <= 0f);
        }

        private void RefreshSound(WeatherAudio audio)
        {
            string status;
            if (audio == null) status = "소리 서비스 연결 전입니다. 씬에 WwiseAudioBootstrap이 없으면 화면만 바뀝니다.";
            else if (audio.Silenced) status = "Weather 뱅크가 없어 소리를 보내지 않습니다. Wwise에서 날씨 소리를 만들고 뱅크를 생성하면 켜집니다.";
            else if (!audio.IsBankReady) status = "Weather 뱅크 로드 중…";
            else status = (audio.IsLoopPlaying ? "날씨 루프 재생 중" : "날씨 루프 없음") +
                          (audio.PendingThunderCount > 0 ? $"  ·  천둥 대기 {audio.PendingThunderCount}" : "");
            if (status != lastStatus)
            {
                soundStatus.text = lastStatus = status;
                soundStatus.EnableInClassList("wa-warn", audio == null || audio.Silenced);
            }

            bool active = audio != null && !audio.Silenced;
            soundStates.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            soundRtpcs.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            if (!active) return;

            var names = audio.Names;
            SetText(seasonChip, $"{names.SeasonState} = {audio.SentSeason ?? "-"}");
            SetText(weatherChip, $"{names.WeatherState} = {audio.SentWeather ?? "-"}");

            foreach (var pair in audio.SentRtpcs)
            {
                if (!rtpcRows.TryGetValue(pair.Key, out var row))
                    rtpcRows[pair.Key] = row = AddMeter(soundRtpcs, pair.Key, "wa-meter--rtpc");
                float range = pair.Key == names.TimeRtpc ? 24f : pair.Key == names.ThunderDistanceRtpc ? Mathf.Max(0.01f, state.Settings.LightningDistanceKm.y) : 100f;
                if (!float.IsNaN(row.Shown) && !Mathf.Approximately(row.Shown, pair.Value)) row.SentAt = now;
                SetMeter(row, pair.Value / range, "0.0", pair.Value);
                row.Row.EnableInClassList("wa-sent", now - row.SentAt < SentFlashSeconds);
            }
        }

        // ───────── 만들기 도우미 ─────────

        private T Q<T>(string name) where T : VisualElement
            => root.Q<T>(name) ?? throw new InvalidOperationException($"[Weather] 관리자 화면 UXML에 '{name}' 요소가 없습니다.");

        private static Button Card(string label, Action onClick)
        {
            var card = new Button(onClick);
            card.AddToClassList("wa-card");
            var text = new Label(label) { pickingMode = PickingMode.Ignore };
            text.AddToClassList("wa-card__label");
            card.Add(text);
            return card;
        }

        private static Meter AddMeter(VisualElement host, string name, string extraClass = null)
        {
            var row = new VisualElement();
            row.AddToClassList("wa-meter");
            if (extraClass != null) row.AddToClassList(extraClass);
            var label = new Label(name);
            label.AddToClassList("wa-meter__name");
            var track = new VisualElement();
            track.AddToClassList("wa-meter__track");
            var fill = new VisualElement();
            fill.AddToClassList("wa-meter__fill");
            track.Add(fill);
            var value = new Label();
            value.AddToClassList("wa-meter__value");
            row.Add(label);
            row.Add(track);
            row.Add(value);
            host.Add(row);
            return new Meter { Row = row, Fill = fill, Value = value };
        }

        private static Label Chip(VisualElement host)
        {
            var chip = new Label();
            chip.AddToClassList("wa-chip");
            host.Add(chip);
            return chip;
        }

        /// <param name="fraction">막대 길이(0~1).</param>
        /// <param name="shown">숫자로 보일 값. 없으면 fraction × 100.</param>
        private static void SetMeter(Meter meter, float fraction, string format, float? shown = null)
        {
            float value = shown ?? fraction * 100f;
            if (!float.IsNaN(meter.Shown) && Mathf.Abs(value - meter.Shown) < 0.05f) return;
            meter.Shown = value;
            meter.Fill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
            meter.Value.text = value.ToString(format);
        }

        private static void SetText(Label label, string text)
        {
            if (label.text != text) label.text = text;
        }
    }
}
