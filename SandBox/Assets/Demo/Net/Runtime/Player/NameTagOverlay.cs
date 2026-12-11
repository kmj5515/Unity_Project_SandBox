using System.Collections.Generic;
using UiKit;
using UnityEngine;
using UnityEngine.UIElements;

namespace Demo.Net
{
    /// <summary>
    /// 다른 사람 머리 위 이름표와 들어옴·나감 알림. 게임 씬마다 하나 있는 화면 UI Toolkit 문서다(입력을 받지 않는다).
    /// 이름표는 매 LateUpdate에 카메라로 화면 위치를 구해 옮기고, 카메라 뒤에 있으면 숨긴다.
    /// 패널 설정은 씬의 다른 UIDocument 것을 빌려 쓰고(메뉴보다 아래에 그린다), 없으면 하나 만든다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NameTagOverlay : MonoBehaviour
    {
        /// <summary>알림이 떠 있는 시간(초).</summary>
        public const float ToastSeconds = 3f;

        /// <summary>이름표 하나. <see cref="Remove"/>로 지운다.</summary>
        public sealed class Tag
        {
            internal Transform Anchor;
            internal float Height;
            internal VisualElement Element;
            internal Label Label;
            internal bool Visible = true;

            public string Text => Label?.text;
        }

        private static NameTagOverlay current;

        private readonly List<Tag> tags = new();
        private UIDocument document;
        private PanelSettings ownPanel;
        private VisualElement layer;
        private Label toast;
        private float toastUntil = -1f;

        /// <summary>지금 게임 씬의 이름표 화면(없으면 null).</summary>
        public static NameTagOverlay Current => current;

        /// <summary>
        /// anchor(아바타 발밑) 위 height(m)에 이름표를 단다. 이름표 화면이 없으면 null.
        /// </summary>
        public static Tag Add(Transform anchor, string text, Color color, float height = 2.1f)
        {
            if (current == null || anchor == null) return null;
            var tag = new Tag { Anchor = anchor, Height = height };
            current.Build(tag, text, color);
            current.tags.Add(tag);
            return tag;
        }

        public static void Remove(Tag tag)
        {
            if (tag == null) return;
            tag.Element?.RemoveFromHierarchy();
            tag.Element = null;
            tag.Anchor = null;
            if (current != null) current.tags.Remove(tag);
        }

        /// <summary>화면 위쪽에 잠깐 알림을 띄운다. 게임 씬이 아니면 아무것도 하지 않는다.</summary>
        public static void Toast(string text)
        {
            if (current == null || string.IsNullOrEmpty(text)) return;
            current.ShowToast(text);
        }

        /// <summary>scene에 이름표 화면을 만든다(이미 있으면 그것).</summary>
        public static NameTagOverlay Create(Transform parent)
        {
            if (current != null) return current;
            var go = new GameObject("CoopNameTags");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var doc = go.AddComponent<UIDocument>();
            var overlay = go.AddComponent<NameTagOverlay>();
            overlay.document = doc;
            doc.panelSettings = overlay.FindPanel();
            doc.sortingOrder = -100; // 같은 패널의 메뉴·안내보다 아래
            go.SetActive(true);
            return overlay;
        }

        private void Awake()
        {
            current = this;
            if (document == null) document = GetComponent<UIDocument>();
        }

        private void OnDestroy()
        {
            if (current == this) current = null;
            foreach (var tag in tags)
            {
                tag.Element = null;
                tag.Anchor = null;
            }
            tags.Clear();
            if (ownPanel != null) Destroy(ownPanel);
        }

        private void OnDisable()
        {
            // UIDocument가 꺼지면 트리가 새로 만들어지므로 다시 붙인다.
            layer = null;
            toast = null;
        }

        private PanelSettings FindPanel()
        {
            foreach (var other in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                if (other != null && other.panelSettings != null) return other.panelSettings;

            ownPanel = ScriptableObject.CreateInstance<PanelSettings>();
            ownPanel.name = "CoopNameTagsPanel";
            ownPanel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ownPanel.referenceResolution = new Vector2Int(1920, 1080);
            ownPanel.sortingOrder = -100;
            return ownPanel;
        }

        // UIDocument의 트리는 OnEnable 순서에 따라 늦게 생길 수 있어 필요할 때 붙인다.
        private bool EnsureLayer()
        {
            if (layer != null) return true;
            var root = document != null ? document.rootVisualElement : null;
            if (root == null) return false;

            layer = new VisualElement { name = "coop-name-tags", pickingMode = PickingMode.Ignore };
            layer.style.position = Position.Absolute;
            layer.style.left = layer.style.top = layer.style.right = layer.style.bottom = 0;
            UiFonts.Apply(layer, null, null);
            root.Add(layer);

            toast = new Label { pickingMode = PickingMode.Ignore };
            toast.style.position = Position.Absolute;
            toast.style.top = Length.Percent(6);
            toast.style.alignSelf = Align.Center;
            toast.style.left = Length.Percent(50);
            toast.style.translate = new Translate(Length.Percent(-50), 0);
            toast.style.fontSize = 22;
            toast.style.color = UiColors.Text;
            toast.style.backgroundColor = UiColors.WithAlpha(UiColors.PanelBg, 0.85f);
            toast.style.paddingLeft = toast.style.paddingRight = 16;
            toast.style.paddingTop = toast.style.paddingBottom = 7;
            SetRadius(toast, 10);
            toast.style.display = DisplayStyle.None;
            layer.Add(toast);

            foreach (var tag in tags)
                if (tag.Element != null) layer.Add(tag.Element);
            return true;
        }

        private void Build(Tag tag, string text, Color color)
        {
            // 바깥 상자는 화면 위치로 옮기고(translate), 안쪽 알약은 자기 크기의 반만큼 왼쪽·위로 당겨 가운데 위에 선다.
            var holder = new VisualElement { pickingMode = PickingMode.Ignore };
            holder.style.position = Position.Absolute;
            holder.style.left = holder.style.top = 0;

            var pill = new VisualElement { pickingMode = PickingMode.Ignore };
            pill.style.flexDirection = FlexDirection.Row;
            pill.style.alignItems = Align.Center;
            pill.style.translate = new Translate(Length.Percent(-50), Length.Percent(-100));
            pill.style.backgroundColor = UiColors.WithAlpha(UiColors.PanelBg, 0.62f);
            pill.style.paddingLeft = pill.style.paddingRight = 9;
            pill.style.paddingTop = pill.style.paddingBottom = 3;
            SetRadius(pill, 8);

            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.style.width = dot.style.height = 8;
            dot.style.marginRight = 6;
            dot.style.backgroundColor = color;
            SetRadius(dot, 4);

            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.style.fontSize = 17;
            label.style.color = UiColors.Text;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginLeft = label.style.marginRight = 0;
            label.style.paddingLeft = label.style.paddingRight = 0;

            pill.Add(dot);
            pill.Add(label);
            holder.Add(pill);
            tag.Element = holder;
            tag.Label = label;
            if (EnsureLayer()) layer.Add(holder);
        }

        private void ShowToast(string text)
        {
            if (!EnsureLayer()) return;
            toast.text = text;
            toast.style.display = DisplayStyle.Flex;
            toastUntil = Time.unscaledTime + ToastSeconds;
        }

        private void LateUpdate()
        {
            if (!EnsureLayer()) return;

            if (toastUntil >= 0f && Time.unscaledTime > toastUntil)
            {
                toastUntil = -1f;
                toast.style.display = DisplayStyle.None;
            }

            var cam = Camera.main;
            var panel = layer.panel;
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                if (tag.Element == null) continue;
                bool show = cam != null && panel != null && tag.Anchor != null && tag.Anchor.gameObject.activeInHierarchy;
                Vector3 world = default;
                if (show)
                {
                    world = tag.Anchor.position + Vector3.up * tag.Height;
                    show = cam.WorldToViewportPoint(world).z > 0.05f; // 카메라 뒤
                }
                SetVisible(tag, show);
                if (!show) continue;

                Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(panel, world, cam);
                tag.Element.style.translate = new Translate(p.x, p.y);
            }
        }

        private static void SetVisible(Tag tag, bool visible)
        {
            if (tag.Visible == visible) return;
            tag.Visible = visible;
            tag.Element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static void SetRadius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => current = null;
    }
}
