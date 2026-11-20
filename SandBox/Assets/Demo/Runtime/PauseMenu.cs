using Audio;
using AvatarDress.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// Esc 일시 정지 메뉴. 계속하기 / 볼륨(전체·환경음·효과음) / 기본값으로 / 게임 종료.
    /// 열린 동안 게임을 멈추고(GamePause) 볼륨은 바로 Wwise RTPC로 보내 소리로 확인할 수 있다. 값은 PlayerPrefs에 남는다.
    /// 옷 갈아입기 화면이 열려 있으면 Esc는 그 화면의 '돌아가기'가 쓰므로 이 메뉴는 열리지 않는다.
    /// 화면은 UI Toolkit(PauseMenu.uxml/uss)이고 같은 오브젝트의 UIDocument에 들어 있어야 한다(데모 생성기가 넣어 준다).
    /// 오디오 서비스는 WwiseAudioBootstrap이 IAudioClient로 넘겨준다. 없으면 값 저장·화면만 동작한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class PauseMenu : MonoBehaviour, IAudioClient
    {
        [Tooltip("메뉴를 열고 닫는 키")]
        [SerializeField] private InputAction toggle = new("Pause", InputActionType.Button, "<Keyboard>/escape");
        [Tooltip("Esc를 양보할 꾸미기 화면. 비우면 씬에서 찾는다")]
        [SerializeField] private DressCustomizeScreen customizeScreen;

        [Header("글꼴")]
        [Tooltip("비우면 아래 OS 글꼴 중 처음 찾은 것을 쓴다.")]
        [SerializeField] private FontAsset font;
        [SerializeField] private string[] osFontFamilies = { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" };

        private static FontAsset osFont;
        private UIDocument document;
        private PauseMenuView view;
        private VolumeSettings volume;
        private bool open;
        private bool dressOpenLastFrame;
        private bool warned;

        public bool IsOpen => open;

        public VolumeSettings Volume => volume ??= new VolumeSettings(new PlayerPrefsVolumeStore());

        // 같은 Esc 입력으로 꾸미기 화면이 먼저 닫혔을 수도 있어서 지난 프레임에 열려 있었는지도 본다.
        private bool DressHasEscape =>
            customizeScreen != null && (customizeScreen.IsOpen || dressOpenLastFrame);

        private void Awake()
        {
            document = GetComponent<UIDocument>();
            if (customizeScreen == null)
                customizeScreen = FindAnyObjectByType<DressCustomizeScreen>(FindObjectsInactive.Include);
            Volume.Changed += OnVolumeChanged;
        }

        public void Initialize(IAudioService audioService, SoundBankManager bankManager) => Volume.Bind(audioService);

        // UIDocument는 켜질 때마다 트리를 새로 만들므로 연결도 여기서 한다.
        private void OnEnable()
        {
            toggle.performed += OnTogglePressed;
            toggle.Enable();
            BuildView();
        }

        private void OnDisable()
        {
            toggle.performed -= OnTogglePressed;
            toggle.Disable();
            Close();
            view = null;
        }

        private void OnDestroy()
        {
            if (volume != null) volume.Changed -= OnVolumeChanged;
        }

        private void LateUpdate() => dressOpenLastFrame = customizeScreen != null && customizeScreen.IsOpen;

        public void Open()
        {
            if (open || view == null) return;
            open = true;
            GamePause.Pause();
            foreach (var channel in VolumeSettings.Channels) view.ShowVolume(channel, Volume.Get(channel));
            view.SetOpen(true);
        }

        public void Close()
        {
            if (!open) return;
            open = false;
            view?.SetOpen(false);
            GamePause.Resume();
            Volume.Flush();
        }

        private void OnTogglePressed(InputAction.CallbackContext _)
        {
            if (open) Close();
            else if (!DressHasEscape) Open();
        }

        private void OnVolumeChanged(VolumeChannel channel, int value) => view?.ShowVolume(channel, value);

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void BuildView()
        {
            view = null;
            var root = document != null ? document.rootVisualElement : null;
            if (root == null || root.Q("panel") == null)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[PauseMenu] 메뉴 화면 UXML이 없습니다. UIDocument에 PauseMenu.uxml과 PanelSettings를 넣어 주세요 " +
                                     "(Tools/Demo/마을 데모 오디오 배치가 자동으로 넣습니다).", this);
                }
                return;
            }

            view = new PauseMenuView(root);
            view.ResumeClicked += Close;
            view.ResetClicked += Volume.ResetToDefaults;
            view.QuitClicked += Quit;
            view.VolumeEdited += Volume.Set;
            ApplyFont(root);
            view.SetOpen(open);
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
            Debug.LogWarning("[PauseMenu] 한글 글꼴을 찾지 못했습니다. PauseMenu의 Font 칸에 한글 폰트 에셋을 넣어 주세요.");
            return null;
        }
    }
}
