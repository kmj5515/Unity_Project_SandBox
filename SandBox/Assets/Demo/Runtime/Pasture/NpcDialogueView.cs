using UIStack;
using UiKit;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo.Pasture
{
    /// <summary>
    /// 화면 아래 대화창. UI 스택의 GameMenu 레이어 화면이다(열린 동안 캐릭터 이동·카메라를 막고, 게임은 계속 흐른다).
    /// 대사는 한 글자씩 나온다(charsPerSecond). 나오는 중에 누르면 그 줄을 한 번에 다 보여 준다.
    /// E·Space·Enter(패드 A·X)나 클릭으로 다음 줄, 마지막 줄에서 누르면 닫힌다. Esc(패드 B)는 바로 닫는다.
    /// 요소는 코드로 만든다(DoorPrompt와 같은 방식). 글자가 나올 때 소리는 <see cref="NpcVoice"/>(없으면 붙인다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcDialogueView : ToolkitActivatableView
    {
        public const string RootName = "npc-dialogue";

        [Tooltip("한글 폰트 에셋. 비우면 OS 글꼴")]
        [SerializeField] private FontAsset font;
        [Tooltip("1초에 나오는 글자 수. 0이면 한 번에 다 보여 준다.")]
        [SerializeField, Min(0f)] private float charsPerSecond = 40f;

        private VisualElement screen;
        private Label nameLabel;
        private Label textLabel;
        private Label hintLabel;
        private InputAction advance;
        private NpcConversation conversation;
        private NpcTalker speaker;
        private int openedFrame = -1;
        private string fullText = "";
        private float revealed;      // 지금까지 보여 준 글자 수(소수)
        private int shownChars = -1; // 라벨에 마지막으로 그린 글자 수
        private bool finishedByAdvance;
        private NpcVoice voice;

        protected override string DefaultLayerName => "GameMenu";
        protected override string RootElementName => RootName;

        /// <summary>지금 줄의 대사 전체(아직 다 안 나왔어도. 테스트·확인용).</summary>
        public string CurrentText => textLabel == null ? null : fullText;

        /// <summary>지금 줄이 아직 나오는 중인지.</summary>
        public bool IsTyping => IsOpen && Visible(fullText) < fullText.Length;

        private int Visible(string text) => charsPerSecond <= 0f ? text.Length : Mathf.Min(text.Length, Mathf.FloorToInt(revealed));
        public NpcTalker Speaker => speaker;

        private void Awake()
        {
            SetInputConfig(UIInputConfig.Menu);
            SetPausesGame(false);
            advance = new InputAction("DialogueNext", InputActionType.Button);
            advance.AddBinding("<Keyboard>/f");
            advance.AddBinding("<Keyboard>/space");
            advance.AddBinding("<Keyboard>/enter");
            advance.AddBinding("<Gamepad>/buttonSouth");
            advance.AddBinding("<Gamepad>/buttonWest");
            // 씬 로드 중(Awake)에 붙이면 Wwise 부트스트랩이 Start에서 초기화한다.
            if (!TryGetComponent(out voice)) voice = gameObject.AddComponent<NpcVoice>();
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
        public bool Show(NpcTalker who, NpcConversation lines) => Show(who, lines, null, null);

        /// <summary>앞말(날씨 인사)·끝말(옷장 권유)을 붙여 대화를 연다.</summary>
        public bool Show(NpcTalker who, NpcConversation lines, string lead, string tail)
        {
            if (who == null || lines == null || IsOpen) return false;
            if (!lines.Begin(lead, tail)) return false;
            finishedByAdvance = false;
            speaker = who;
            conversation = lines;
            openedFrame = Time.frameCount;
            revealed = 0f;
            Refresh();
            if (!Open())
            {
                lines.End();
                speaker = null;
                return false;
            }
            return true;
        }

        /// <summary>다음 줄. 글자가 아직 나오는 중이면 그 줄을 다 보여 주기만 한다. 마지막 줄이었으면 닫는다.</summary>
        public void Next()
        {
            if (conversation == null) return;
            if (IsTyping)
            {
                revealed = fullText.Length;
                DrawText();
                return;
            }
            bool last = conversation.IsLastPage;
            if (conversation.Advance())
            {
                revealed = 0f;
                Refresh();
            }
            else
            {
                finishedByAdvance = last;
                Close();
            }
        }

        protected override void Update()
        {
            base.Update();
            // 연 프레임의 E는 대화를 여는 데 썼다.
            if (IsOpen && HasInputFocus && Time.frameCount != openedFrame && advance.WasPressedThisFrame()) Next();
            if (IsOpen && charsPerSecond > 0f && revealed < fullText.Length)
            {
                int before = Visible(fullText);
                revealed += charsPerSecond * Time.unscaledDeltaTime;
                int after = Visible(fullText);
                // 저절로 나온 글자에만 소리를 낸다(눌러서 한 번에 다 보여 줄 때는 조용히).
                if (after > before && voice != null && speaker != null)
                    voice.OnReveal(speaker.VoiceSemitones, fullText, before, after, Time.unscaledTime);
                DrawText();
            }
        }

        // 아직 안 나온 글자는 투명하게 그려 둔다(줄바꿈 자리가 처음부터 정해져 글자가 튀지 않는다).
        private void DrawText()
        {
            if (textLabel == null) return;
            int n = Visible(fullText);
            if (n == shownChars) return;
            shownChars = n;
            textLabel.text = n >= fullText.Length
                ? fullText
                : fullText.Substring(0, n) + "<alpha=#00>" + fullText.Substring(n);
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
            bool finished = finishedByAdvance;
            finishedByAdvance = false;
            if (who != null) who.OnDialogueClosed(finished);
        }

        private void Refresh()
        {
            if (textLabel == null || conversation == null || speaker == null) return;
            nameLabel.text = speaker.DisplayName;
            fullText = conversation.Current ?? "";
            shownChars = -1;
            if (voice != null) voice.BeginLine();
            DrawText();
            UpdateHint(InputPrompts.Current);
        }

        private void OnSchemeChanged(InputScheme scheme) => UpdateHint(scheme);

        private void UpdateHint(InputScheme scheme)
        {
            if (hintLabel == null) return;
            bool last = conversation == null || conversation.IsLastPage;
            string action = !last ? "다음" : speaker != null ? speaker.LastPageAction : "닫기";
            hintLabel.text = $"{InputPrompts.Interact(scheme)}  {action}";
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
            box.style.backgroundColor = UiColors.PanelBg;
            box.style.borderTopWidth = box.style.borderBottomWidth = box.style.borderLeftWidth = box.style.borderRightWidth = 3;
            var border = UiColors.WithAlpha(UiColors.Warm, 0.8f);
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
            nameLabel.style.color = UiColors.OnAccent;
            nameLabel.style.backgroundColor = UiColors.Warm;
            nameLabel.style.paddingLeft = nameLabel.style.paddingRight = 18;
            nameLabel.style.paddingTop = nameLabel.style.paddingBottom = 4;
            SetRadius(nameLabel, 18);

            textLabel = new Label { pickingMode = PickingMode.Ignore };
            textLabel.style.fontSize = 28;
            textLabel.style.color = UiColors.Text;
            textLabel.style.whiteSpace = WhiteSpace.Normal;
            textLabel.style.minHeight = 76;

            hintLabel = new Label { pickingMode = PickingMode.Ignore };
            hintLabel.style.alignSelf = Align.FlexEnd;
            hintLabel.style.fontSize = 18;
            hintLabel.style.color = UiColors.TextDim;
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
