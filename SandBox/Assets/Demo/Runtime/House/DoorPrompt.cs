using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// 문 앞에 섰을 때 화면 아래에 뜨는 "[E] 들어가기" 안내. UI 스택 밖의 작은 문서 하나다(입력을 받지 않는다).
    /// 키 글자는 마지막으로 쓴 장치를 따른다(키보드 E, Xbox 패드 X, 플레이스테이션 패드 □). <see cref="InputPrompts"/>
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DisallowMultipleComponent]
    public sealed class DoorPrompt : MonoBehaviour
    {
        [Tooltip("한글 폰트 에셋. 비우면 OS 글꼴")]
        [SerializeField] private FontAsset font;

        private VisualElement box;
        private Label key;
        private Label text;
        private string shown;

        private void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            if (root == null) return;
            root.pickingMode = PickingMode.Ignore;
            UiFonts.Apply(root, font, null);

            box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.position = Position.Absolute;
            box.style.left = 0;
            box.style.right = 0;
            box.style.bottom = Length.Percent(16);
            box.style.alignItems = Align.Center;

            var pill = new VisualElement { pickingMode = PickingMode.Ignore };
            pill.style.flexDirection = FlexDirection.Row;
            pill.style.alignItems = Align.Center;
            pill.style.backgroundColor = new Color(0.05f, 0.06f, 0.09f, 0.78f);
            pill.style.paddingLeft = pill.style.paddingRight = 18;
            pill.style.paddingTop = pill.style.paddingBottom = 9;
            SetRadius(pill, 12);

            key = new Label(InputPrompts.Interact()) { pickingMode = PickingMode.Ignore };
            key.style.fontSize = 22;
            key.style.color = new Color(0.08f, 0.09f, 0.12f);
            key.style.backgroundColor = new Color(0.95f, 0.93f, 0.86f);
            key.style.unityFontStyleAndWeight = FontStyle.Bold;
            key.style.unityTextAlign = TextAnchor.MiddleCenter;
            key.style.minWidth = 34;
            key.style.paddingLeft = key.style.paddingRight = 6;
            key.style.marginRight = 12;
            SetRadius(key, 6);

            text = new Label { pickingMode = PickingMode.Ignore };
            text.style.fontSize = 24;
            text.style.color = Color.white;

            pill.Add(key);
            pill.Add(text);
            box.Add(pill);
            root.Add(box);
            Hide();
            InputPrompts.Changed += OnSchemeChanged;
        }

        private void OnDisable()
        {
            InputPrompts.Changed -= OnSchemeChanged;
            box?.RemoveFromHierarchy();
            box = null;
            key = null;
            shown = null;
        }

        /// <summary>지금 키 글자(테스트용).</summary>
        public string KeyText => key?.text;

        private void OnSchemeChanged(InputScheme scheme)
        {
            if (key != null) key.text = InputPrompts.Interact(scheme);
        }

        public void Show(string message)
        {
            if (box == null || shown == message) return;
            shown = message;
            text.text = message;
            box.style.display = DisplayStyle.Flex;
        }

        public void Hide()
        {
            if (box == null) return;
            shown = null;
            box.style.display = DisplayStyle.None;
        }

        private static void SetRadius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
        }
    }
}
