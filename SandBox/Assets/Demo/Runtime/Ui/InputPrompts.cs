using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>버튼 안내를 어느 장치 기준으로 보여 줄지.</summary>
    public enum InputScheme
    {
        KeyboardMouse,
        Xbox,
        PlayStation,
    }

    /// <summary>
    /// 마지막으로 쓴 장치를 따라 버튼 안내("Esc 돌아가기", "[F] 들어가기")를 바꾼다.
    /// 키보드·마우스를 만지면 키보드 글자, 패드 버튼을 누르거나 스틱을 절반 넘게 밀면 패드 글자로 바뀐다.
    /// 센서처럼 저절로 흔들리는 값(noisy)과 작은 스틱 떨림은 무시하므로 손대지 않은 장치 때문에 깜빡이지 않는다.
    /// 플레이스테이션 패드는 □/○, 그 밖의 패드는 Xbox 배치(X/B)로 보여 준다.
    /// </summary>
    public static class InputPrompts
    {
        /// <summary>패드 스틱·트리거가 이만큼 넘게 움직여야 패드로 바꾼다.</summary>
        public const float SwitchThreshold = 0.5f;

        /// <summary>메뉴 안내 라벨 클래스. 글은 "키  행동" 꼴이고 앞의 키만 바꾼다.</summary>
        public const string HintClass = "pm-hint";

        private const string Separator = "  ";

        public static InputScheme Current { get; private set; } = InputScheme.KeyboardMouse;

        /// <summary>장치가 바뀌었을 때(같은 장치로 다시 누를 때는 오지 않는다).</summary>
        public static event Action<InputScheme> Changed;

        private static bool hooked;

        public static string Back(InputScheme scheme) => scheme switch
        {
            InputScheme.Xbox => "B",
            InputScheme.PlayStation => "○",
            _ => "Esc",
        };

        public static string Interact(InputScheme scheme) => scheme switch
        {
            InputScheme.Xbox => "X",
            InputScheme.PlayStation => "□",
            _ => "F",
        };

        public static string Back() => Back(Current);
        public static string Interact() => Interact(Current);

        /// <summary>장치 종류로 안내 방식을 고른다. 키보드·마우스·패드가 아니면(펜, 센서 등) null.</summary>
        public static InputScheme? SchemeOf(InputDevice device) => device switch
        {
            DualShockGamepad => InputScheme.PlayStation,
            Gamepad => InputScheme.Xbox,
            Keyboard or Mouse => InputScheme.KeyboardMouse,
            _ => null,
        };

        /// <summary>안내 방식을 바꾼다(장치 입력이 들어오면 저절로 불린다. 테스트도 쓴다).</summary>
        public static void Use(InputScheme scheme)
        {
            if (scheme == Current) return;
            Current = scheme;
            Changed?.Invoke(scheme);
        }

        /// <summary>"Esc / B  돌아가기" → "B  돌아가기". 구분자가 없으면 글 전체를 행동으로 본다.</summary>
        public static string FormatHint(string text, InputScheme scheme)
        {
            text ??= string.Empty;
            int split = text.LastIndexOf(Separator, StringComparison.Ordinal);
            string action = split >= 0 ? text.Substring(split + Separator.Length) : text;
            return Back(scheme) + Separator + action;
        }

        /// <summary>
        /// root 아래 <see cref="HintClass"/> 라벨의 키를 지금 장치에 맞추고, 장치가 바뀔 때마다 다시 쓴다.
        /// 화면이 패널에서 떨어지면 구독을 끊는다.
        /// </summary>
        public static void BindHints(VisualElement root)
        {
            if (root == null) return;
            var labels = root.Query<Label>(className: HintClass).ToList();
            if (labels.Count == 0) return;

            void Apply(InputScheme scheme)
            {
                foreach (var label in labels) label.text = FormatHint(label.text, scheme);
            }

            Apply(Current);
            Changed += Apply;
            root.RegisterCallback<DetachFromPanelEvent>(_ => Changed -= Apply);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = InputScheme.KeyboardMouse;
            Changed = null;
            if (hooked) InputSystem.onEvent -= OnEvent;
            hooked = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            if (hooked) return;
            hooked = true;
            InputSystem.onEvent += OnEvent;
            if (Gamepad.current != null && Keyboard.current == null) Use(SchemeOf(Gamepad.current) ?? InputScheme.Xbox);
        }

        private static void OnEvent(InputEventPtr eventPtr, InputDevice device)
        {
            if (eventPtr.type != StateEvent.Type && eventPtr.type != DeltaStateEvent.Type) return;
            var scheme = SchemeOf(device);
            if (scheme == null || scheme == Current) return;
            // 버튼은 눌림점, 스틱·마우스는 움직임 크기로 본다. 기본 상태(놓은 버튼·가운데 스틱)는 건너뛴다.
            if (eventPtr.GetFirstButtonPressOrNull(SwitchThreshold, buttonControlsOnly: false) == null) return;
            Use(scheme.Value);
        }
    }
}
