using UIStack;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo.Pasture
{
    /// <summary>
    /// 화면 아래 대화창. UI 스택의 GameMenu 레이어 화면이다(열린 동안 캐릭터 이동·카메라를 막고, 게임은 계속 흐른다).
    /// E·Space·Enter(패드 A·X)나 클릭으로 다음 줄, 마지막 줄에서 누르면 닫힌다. Esc(패드 B)는 바로 닫는다.
    /// 요소는 코드로 만든다(DoorPrompt와 같은 방식).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcDialogueView : ToolkitActivatableView
    {
        public const string RootName = "npc-dialogue";

        [Tooltip("한글 폰트 에셋. 비우면 OS 글꼴")]
        [SerializeField] private FontAsset font;

        private VisualElement screen;
        private Label nameLabel;
        private Label textLabel;
        private Label hintLabel;
        private InputAction advance;
        private NpcConversation conversation;
        private NpcTalker speaker;
        private int openedFrame = -1;

        protected override string DefaultLayerName => "GameMenu";
        protected override string RootElementName => RootName;

        /// <summary>지금 보이는 대사(테스트·확인용).</summary>
        public string CurrentText => textLabel?.text;
        public NpcTalker Speaker => speaker;

        private void Awake()
        {
            SetInputConfig(UIInputConfig.Menu);
            SetPausesGame(false);
            advance = new InputAction("DialogueNext", InputActionType.Button);
            advance.AddBinding("<Keyboard>/e");
            advance.AddBinding("<Keyboard>/space");
            advance.AddBinding("<Keyboard>/enter");
            advance.AddBinding("<Gamepad>/buttonSouth");
            advance.AddBinding("<Gamepad>/buttonWest");
        }

        protected override void OnEnable()
        {
            Build();
            advance.Enable();
            InputPrompts.Changed += OnSchemeChanged;
            base.OnEnable();
        }

        private void OnDisable()
        {
            advance.Disable();
            InputPrompts.Changed -= OnSchemeChanged;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            advance?.Dispose();
        }

        /// <summary>대화를 연다. speaker가 이미 말하는 중이면 아무것도 하지 않는다.</summary>
        public bool Show(NpcTalker who, NpcConversation lines)
        {
            if (who == null || lines == null || IsOpen) return false;
            if (!lines.Begin()) return false;
            speaker = who;
            conversation = lines;
            openedFrame = Time.frameCount;
            Refresh();
            if (!Open())
            {
                lines.End();
                speaker = null;
                return false;
            }
            return true;
        }

        /// <summary>다음 줄. 마지막 줄이었으면 닫는다.</summary>
        public void Next()
        {
            if (conversation == null) return;
            if (conversation.Advance()) Refresh();
            else Close();
        }

        protected override void Update()
        {
            base.Update();
            // 연 프레임의 E는 대화를 여는 데 썼다.
            if (IsOpen && HasInputFocus && Time.frameCount != openedFrame && advance.WasPressedThisFrame()) Next();
        }

        protected override bool HandleBack()
        {
            Close();
            return true;
        }

        protected override void OnClosed()
        {
            conversation?.End();
            conversation = null;
            var who = speaker;
            speaker = null;
            if (who != null) who.OnDialogueClosed();
        }

        private void Refresh()
        {
            if (textLabel == null || conversation == null || speaker == null) return;
            nameLabel.text = speaker.DisplayName;
            textLabel.text = conversation.Current;
            UpdateHint(InputPrompts.Current);
        }

        private void OnSchemeChanged(InputScheme scheme) => UpdateHint(scheme);

        private void UpdateHint(InputScheme scheme)
        {
            if (hintLabel == null) return;
            bool last = conversation == null || conversation.IsLastPage;
            hintLabel.text = $"{InputPrompts.Interact(scheme)}  {(last ? "닫기" : "다음")}";
        }

        private void Build()
        {
            var root = Document != null ? Document.rootVisualElement : null;
            if (root == null) return;
            root.Q(RootName)?.RemoveFromHierarchy();
            root.pickingMode = PickingMode.Ignore;
            UiFonts.Apply(root, font, null);

            screen = new VisualElement { name = RootName };
            screen.style.position = Position.Absolute;
            screen.style.left = screen.style.right = screen.style.top = screen.style.bottom = 0;
            screen.style.justifyContent = Justify.FlexEnd;
            screen.style.alignItems = Align.Center;
            screen.style.paddingBottom = Length.Percent(6);
            screen.style.display = DisplayStyle.None;
            screen.RegisterCallback<PointerDownEvent>(_ =>
            {
                if (IsOpen && HasInputFocus) Next();
            });

            var box = new VisualElement();
            box.style.width = Length.Percent(56);
            box.style.minWidth = 640;
            box.style.maxWidth = 1100;
            box.style.backgroundColor = new Color(0.08f, 0.09f, 0.13f, 0.92f);
            box.style.borderTopWidth = box.style.borderBottomWidth = box.style.borderLeftWidth = box.style.borderRightWidth = 3;
            var border = new Color(1f, 0.85f, 0.55f, 0.9f);
            box.style.borderTopColor = box.style.borderBottomColor = box.style.borderLeftColor = box.style.borderRightColor = border;
            SetRadius(box, 24);
            box.style.paddingLeft = box.style.paddingRight = 34;
            box.style.paddingTop = 30;
            box.style.paddingBottom = 18;

            // 이름표: 상자 위쪽 테두리에 걸친 노란 알약
            nameLabel = new Label { pickingMode = PickingMode.Ignore };
            nameLabel.style.position = Position.Absolute;
            nameLabel.style.top = -22;
            nameLabel.style.left = 28;
            nameLabel.style.fontSize = 24;
            nameLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            nameLabel.style.color = new Color(0.16f, 0.12f, 0.08f);
            nameLabel.style.backgroundColor = new Color(1f, 0.8f, 0.35f);
            nameLabel.style.paddingLeft = nameLabel.style.paddingRight = 18;
            nameLabel.style.paddingTop = nameLabel.style.paddingBottom = 4;
            SetRadius(nameLabel, 18);

            textLabel = new Label { pickingMode = PickingMode.Ignore };
            textLabel.style.fontSize = 28;
            textLabel.style.color = new Color(0.96f, 0.96f, 0.98f);
            textLabel.style.whiteSpace = WhiteSpace.Normal;
            textLabel.style.minHeight = 76;

            hintLabel = new Label { pickingMode = PickingMode.Ignore };
            hintLabel.style.alignSelf = Align.FlexEnd;
            hintLabel.style.fontSize = 18;
            hintLabel.style.color = new Color(0.75f, 0.77f, 0.84f);
            hintLabel.style.marginTop = 6;

            box.Add(nameLabel);
            box.Add(textLabel);
            box.Add(hintLabel);
            screen.Add(box);
            root.Add(screen);
            Refresh();
        }

        private static void SetRadius(VisualElement e, float r) =>
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius =
                e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
    }
}
