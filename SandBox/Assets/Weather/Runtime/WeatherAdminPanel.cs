using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Weather.UI;

namespace Weather
{
    /// <summary>
    /// 관리자 모드(F2). 계절·날씨·시간을 바꾸고 번개를 치며, 지금 Wwise에 보내는 State·RTPC를 실시간으로 보여 준다.
    /// 화면은 UI Toolkit(WeatherAdminScreen.uxml/uss)이고 이 컴포넌트는 열고 닫기·글꼴·매 프레임 갱신만 맡는다.
    /// 같은 오브젝트의 UIDocument에 PanelSettings와 UXML이 들어 있어야 한다(데모 생성기가 넣어 준다).
    /// 개발용 도구라서 에디터와 Development Build에서만 동작한다. 시연용 정식 빌드에서 쓰려면 Allow In Release Build를 켠다.
    /// </summary>
    [RequireComponent(typeof(WeatherDirector), typeof(UIDocument))]
    public sealed class WeatherAdminPanel : MonoBehaviour
    {
        [Tooltip("정식(비 Development) 빌드에서도 관리자 화면을 쓸지. 끄면 정식 빌드에서는 버튼도 F2도 동작하지 않는다")]
        [SerializeField] private bool allowInReleaseBuild;
        [Tooltip("시작할 때 열어 둘지")]
        [SerializeField] private bool visible;
        [Tooltip("닫혀 있을 때 왼쪽 아래 '날씨 관리자 · F2' 버튼을 띄울지")]
        [SerializeField] private bool showHint = true;

        [Header("글꼴")]
        [Tooltip("비우면 아래 OS 글꼴 중 처음 찾은 것을 쓴다.")]
        [SerializeField] private FontAsset font;
        [SerializeField] private string[] osFontFamilies = { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" };

        private static FontAsset osFont;
        private WeatherDirector director;
        private UIDocument document;
        private WeatherAdminView view;
        private bool warned;

        public bool Visible
        {
            get => view?.IsOpen ?? visible;
            set
            {
                visible = value;
                view?.SetOpen(value);
            }
        }

        /// <summary>화면 트리가 없으면(UXML 미지정) null.</summary>
        public WeatherAdminView View => view;

        /// <summary>이 빌드에서 관리자 화면을 쓸 수 있는지. 에디터와 Development Build는 항상 true.</summary>
        public bool Available => allowInReleaseBuild || Debug.isDebugBuild;

        private void Awake()
        {
            director = GetComponent<WeatherDirector>();
            document = GetComponent<UIDocument>();
            if (Available) return;

            // 정식 빌드: 화면 트리를 아예 띄우지 않는다(버튼이 보이거나 클릭을 가로채지 않게).
            if (document != null) document.enabled = false;
            enabled = false;
        }

        // UIDocument는 켜질 때마다 트리를 새로 만들므로 연결도 여기서 한다.
        private void OnEnable()
        {
            if (director != null) director.Lightning += OnLightning;
            BuildView();
        }

        private void OnDisable()
        {
            if (director != null) director.Lightning -= OnLightning;
            view = null;
        }

        private void Start()
        {
            // Director.State는 Awake에서 생기므로 Start에서 한 번 더 붙인다(실행 순서와 무관하게).
            view?.Bind(director.State);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f2Key.wasPressedThisFrame && view != null)
            {
                view.Toggle();
                visible = view.IsOpen;
            }
        }

        private void LateUpdate()
        {
            if (view == null || !view.IsOpen) return;
            view.Bind(director.State);
            view.Refresh(director.Audio, Time.unscaledTime);
        }

        private void OnLightning(LightningStrike strike) => view?.OnLightning(strike);

        private void BuildView()
        {
            view = null;
            var root = document != null ? document.rootVisualElement : null;
            if (root == null || root.Q("panel") == null)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[Weather] 관리자 화면 UXML이 없습니다. UIDocument에 WeatherAdminScreen.uxml과 PanelSettings를 넣어 주세요 " +
                                     "(Tools/Demo/마을 데모 맵 생성이 자동으로 넣습니다).", this);
                }
                return;
            }

            view = new WeatherAdminView(root);
            view.SetOpenButtonVisible(showHint);
            ApplyFont(root);
            if (director != null && director.State != null)
            {
                view.Bind(director.State);
                view.Refresh(director.Audio, Time.unscaledTime);
            }
            view.SetOpen(visible);
        }

        private void ApplyFont(VisualElement root)
        {
            var fa = font != null ? font : GetOsFont(osFontFamilies);
            if (fa != null) root.style.unityFontDefinition = FontDefinition.FromSDFFont(fa);
        }

        private static FontAsset GetOsFont(string[] families)
        {
            if (osFont != null) return osFont;
            if (families == null) return null;
            foreach (var family in families)
            {
                if (string.IsNullOrEmpty(family)) continue;
                var fa = FontAsset.CreateFontAsset(family, "Regular");
                if (fa == null) continue;
                fa.hideFlags = HideFlags.DontSave;
                return osFont = fa;
            }
            Debug.LogWarning("[Weather] 한글 글꼴을 찾지 못했습니다. 관리자 화면의 Font 칸에 한글 폰트 에셋을 넣어 주세요.");
            return null;
        }
    }
}
