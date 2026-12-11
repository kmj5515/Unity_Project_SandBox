using System;
using UnityEngine.UIElements;

namespace UiKit
{
    /// <summary>
    /// 버튼을 "아이콘 + 짧은 글자" 모양으로 바꾼다. 모양은 IconButton.uss의 클래스로 정한다.
    ///   가로(기본): [아이콘 글자] — 아래 바, 그룹 버튼
    ///   세로(<paramref name="stacked"/>): 아이콘 위, 글자 아래 — 탭
    /// 글자는 툴팁에도 넣어 아이콘만 보일 때(좁은 화면)도 뜻을 알 수 있게 한다.
    /// </summary>
    public static class IconButtons
    {
        public const string ButtonClass = "ui-icon-button";
        public const string StackedClass = "ui-icon-button--stacked";
        public const string IconClass = "ui-icon-button__icon";
        public const string LabelClass = "ui-icon-button__label";

        /// <summary>이미 있는 버튼(UXML 등)을 아이콘 버튼으로 꾸민다. 버튼 글자는 label로 옮긴다(null이면 지금 글자).</summary>
        public static Button Decorate(Button button, UiIconKind icon, string label = null, bool stacked = false)
        {
            if (button == null) return null;
            label ??= button.text;
            button.text = "";
            button.tooltip = label;
            button.AddToClassList(ButtonClass);
            button.EnableInClassList(StackedClass, stacked);

            button.Q<UiIconElement>(className: IconClass)?.RemoveFromHierarchy();
            button.Q<Label>(className: LabelClass)?.RemoveFromHierarchy();

            var iconElement = new UiIconElement(icon);
            iconElement.AddToClassList(IconClass);
            button.Add(iconElement);
            if (!string.IsNullOrEmpty(label))
            {
                var text = new Label(label) { pickingMode = PickingMode.Ignore };
                text.AddToClassList(LabelClass);
                button.Add(text);
            }
            return button;
        }

        public const string HudClass = "ui-hud-button";
        public const string HudKeyClass = "ui-hud-button__key";

        /// <summary>
        /// 게임 화면 구석의 정사각형 버튼: 아이콘 위, 짧은 이름(두 글자쯤) 아래, 단축키는 오른쪽 위에 작게.
        /// 자리(구석)는 각 화면의 클래스가 정한다. tooltip이 없으면 label.
        /// </summary>
        public static Button DecorateHud(Button button, UiIconKind icon, string label, string key = null, string tooltip = null)
        {
            if (button == null) return null;
            Decorate(button, icon, label, stacked: true);
            button.AddToClassList(HudClass);
            button.tooltip = string.IsNullOrEmpty(tooltip) ? label : tooltip;

            button.Q<Label>(className: HudKeyClass)?.RemoveFromHierarchy();
            if (!string.IsNullOrEmpty(key))
            {
                var keyLabel = new Label(key) { pickingMode = PickingMode.Ignore };
                keyLabel.AddToClassList(HudKeyClass);
                button.Add(keyLabel);
            }
            return button;
        }

        /// <summary>HUD 버튼의 단축키 글자(없으면 null).</summary>
        public static string KeyOf(Button button) => button?.Q<Label>(className: HudKeyClass)?.text;

        /// <summary>새 아이콘 버튼.</summary>
        public static Button Create(UiIconKind icon, string label, Action onClick, bool stacked = false) =>
            Decorate(new Button(onClick), icon, label, stacked);

        /// <summary>문자열(데이터) → 아이콘. 모르거나 비었으면 fallback.</summary>
        public static UiIconKind Parse(string id, UiIconKind fallback = UiIconKind.None) =>
            !string.IsNullOrWhiteSpace(id) && Enum.TryParse(id.Trim(), ignoreCase: true, out UiIconKind kind) ? kind : fallback;

        /// <summary>꾸민 버튼의 글자(없으면 null).</summary>
        public static string LabelOf(Button button) => button?.Q<Label>(className: LabelClass)?.text;
    }
}
