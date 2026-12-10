using System.Linq;
using Audio;
using AvatarDress.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// Esc(패드 Start) 일시 정지 메뉴. 계속하기 / 저장 / 설정(소리·화면) / 타이틀로 / 게임 종료.
    /// 열린 동안 게임을 멈추고(GamePause) 볼륨은 바로 Wwise RTPC로 보내 소리로 확인할 수 있다. 값은 PlayerPrefs에 남는다.
    /// 멈춘 동안에는 일시정지 RTPC(기본 Game_Paused = 1)를 보내 Wwise가 효과음을 끄고 환경음을 낮춘다(메뉴 효과음은 UI 버스라 들린다).
    /// '저장'은 수동 슬롯 3칸 중 하나에 저장한다(차 있는 칸은 한 번 더 눌러야 덮어쓴다). '타이틀로'는 자동 저장 후 페이드하며 타이틀 씬을 연다.
    /// Esc·패드 B는 하위 화면(저장·설정)이면 돌아가기, 아니면 메뉴 닫기. 저장 알림은 메뉴가 닫혀 있어도(자동 저장) 화면 구석에 잠깐 뜬다.
    /// 옷 갈아입기 화면이 열려 있으면 Esc는 그 화면의 '돌아가기'가 쓰므로 이 메뉴는 열리지 않는다.
    /// 화면은 UI Toolkit(PauseMenu.uxml/uss + Settings.uxml)이고 같은 오브젝트의 UIDocument에 들어 있어야 한다(데모 생성기가 넣어 준다).
    /// 오디오 서비스는 WwiseAudioBootstrap이 IAudioClient로 넘겨준다. 없으면 값 저장·화면만 동작한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class PauseMenu : MonoBehaviour, IAudioClient
    {
        [Tooltip("메뉴를 열고 닫는 키")]
        [SerializeField] private InputAction toggle = DefaultToggle();
        [Tooltip("Esc를 양보할 꾸미기 화면. 비우면 씬에서 찾는다")]
        [SerializeField] private DressCustomizeScreen customizeScreen;
        [Tooltip("멈춘 동안 1, 아니면 0을 보내는 Wwise RTPC. 비우면 보내지 않는다")]
        [SerializeField] private string pausedRtpc = DefaultPausedRtpc;
        [Tooltip("'타이틀로'가 여는 씬. 빌드 설정에 없으면 버튼을 숨긴다")]
        [SerializeField] private string titleScene = TitleMenu.DefaultSceneName;

        public const string DefaultPausedRtpc = "Game_Paused";
        private const string GamepadToggle = "<Gamepad>/start";

        // 메뉴가 열려 있을 때만 쓰는 닫기 버튼(패드 B). 키보드는 Esc 토글이 닫기를 겸한다.
        private readonly InputAction back = new("PauseBack", InputActionType.Button, "<Gamepad>/buttonEast");
        private IAudioService audioService;

        [Header("글꼴")]
        [Tooltip("비우면 아래 OS 글꼴 중 처음 찾은 것을 쓴다.")]
        [SerializeField] private FontAsset font;
        [SerializeField] private string[] osFontFamilies = UiFonts.DefaultFamilies;

        private UIDocument document;
        private PauseMenuView view;
        private SettingsPanel settings;
        private VolumeSettings volume;
        private DisplaySettings display;
        private UiSounds sounds;
        private GameSaveController saves;
        private bool open;
        private bool leaving;
        private bool dressOpenLastFrame;
        private bool warned;

        public bool IsOpen => open;

        public VolumeSettings Volume => volume ??= new VolumeSettings(new PlayerPrefsVolumeStore());

        /// <summary>일시정지 덕킹 RTPC 이름(이름 검사용).</summary>
        public string PausedRtpc => pausedRtpc;

        // 같은 Esc 입력으로 꾸미기 화면이 먼저 닫혔을 수도 있어서 지난 프레임에 열려 있었는지도 본다.
        private bool DressHasEscape =>
            customizeScreen != null && (customizeScreen.IsOpen || dressOpenLastFrame);

        private bool CanGoToTitle => !string.IsNullOrEmpty(titleScene) && Application.CanStreamedLevelBeLoaded(titleScene);

        private void Awake()
        {
            document = GetComponent<UIDocument>();
            if (customizeScreen == null)
                customizeScreen = FindAnyObjectByType<DressCustomizeScreen>(FindObjectsInactive.Include);
            InputDefaults.EnsureGamepadBinding(toggle, GamepadToggle);
            GamePause.Changed += OnPauseChanged;
            UiEventSystem.Ensure();
            sounds = UiSounds.Ensure(gameObject);
        }

        // 저장 담당은 씬이 열린 직후(sceneLoaded) 만들어질 수 있어서 Start에서 잡는다.
        private void Start()
        {
            saves = GameSaveController.Current;
            if (saves != null) saves.Saved += OnSaved;
            view?.SetAvailable(saves != null, CanGoToTitle);
        }

        public void Initialize(IAudioService audioService, SoundBankManager bankManager)
        {
            this.audioService = audioService;
            Volume.Bind(audioService);
            OnPauseChanged(GamePause.IsPaused);
        }

        // UIDocument는 켜질 때마다 트리를 새로 만들므로 연결도 여기서 한다.
        private void OnEnable()
        {
            toggle.performed += OnTogglePressed;
            back.performed += OnBackPressed;
            toggle.Enable();
            back.Enable();
            BuildView();
        }

        private void OnDisable()
        {
            toggle.performed -= OnTogglePressed;
            back.performed -= OnBackPressed;
            toggle.Disable();
            back.Disable();
            Close();
            settings?.Dispose();
            settings = null;
            view = null;
        }

        private void OnDestroy()
        {
            if (saves != null) saves.Saved -= OnSaved;
            GamePause.Changed -= OnPauseChanged;
            back.Dispose();
        }

        private void OnPauseChanged(bool paused)
        {
            if (audioService != null && !string.IsNullOrEmpty(pausedRtpc)) audioService.SetRtpc(pausedRtpc, paused ? 1f : 0f);
        }

        private static InputAction DefaultToggle()
        {
            var action = new InputAction("Pause", InputActionType.Button, "<Keyboard>/escape");
            action.AddBinding(GamepadToggle);
            return action;
        }

        private void LateUpdate() => dressOpenLastFrame = customizeScreen != null && customizeScreen.IsOpen;

        public void Open()
        {
            if (open || leaving || view == null) return;
            open = true;
            GamePause.Pause();
            view.SetOpen(true);
            sounds.Play(UiSound.Confirm);
        }

        public void Close()
        {
            if (!open) return;
            open = false;
            view?.SetOpen(false);
            GamePause.Resume();
            Volume.Flush();
        }

        // Esc(키보드)와 패드 B: 하위 화면이면 돌아가고, 아니면 닫는다.
        private void GoBack()
        {
            if (!open || leaving) return;
            sounds.Play(UiSound.Back);
            if (view != null && view.Current != PauseMenuView.Panel.Main) view.ShowMain();
            else Close();
        }

        private void OnBackPressed(InputAction.CallbackContext _) => GoBack();

        private void OnTogglePressed(InputAction.CallbackContext _)
        {
            if (open) GoBack();
            else if (!DressHasEscape) Open();
        }

        // ───── 저장 ─────

        private void ShowSaveSlots()
        {
            if (saves == null || view == null) return;
            view.ShowSave(SaveStore.ManualSlots.Select(slot =>
                new SaveSlotListView.Row(slot, saves.Store.TryLoad(slot, out var data) ? data : null)));
        }

        private void OnSlotChosen(string slot)
        {
            if (saves == null) return;
            if (saves.SaveTo(slot)) view?.ShowMain();
            else ShowSaveSlots();
        }

        private void OnSaved(string slot, bool ok, bool auto)
        {
            if (view == null) return;
            if (!ok) view.ShowToast($"{SaveFormat.SlotName(slot)}에 저장하지 못했습니다", error: true);
            else view.ShowToast(auto ? "자동 저장했습니다" : $"{SaveFormat.SlotName(slot)}에 저장했습니다");
        }

        private void ShowSettings()
        {
            if (settings == null || view == null) return;
            settings.Refresh();
            view.ShowSettings();
            settings.FocusFirst();
        }

        // ───── 나가기 ─────

        private void GoToTitle()
        {
            if (leaving || !CanGoToTitle) return;
            saves?.Autosave();
            // 화면이 다 덮인 뒤 시간과 일시정지 RTPC를 되돌리고 떠난다(Wwise 엔진은 씬을 넘어 살아 있다).
            leaving = SceneTransition.Load(titleScene, beforeLoad: Close);
        }

        private static void Quit()
        {
            // 자동 저장은 GameSaveController.OnApplicationQuit가 한다.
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
            view.QuitClicked += Quit;
            view.SaveClicked += ShowSaveSlots;
            view.SettingsClicked += ShowSettings;
            view.TitleClicked += GoToTitle;
            if (view.Slots != null) view.Slots.Chosen += OnSlotChosen;
            if (view.SettingsRoot != null) settings = new SettingsPanel(view.SettingsRoot, Volume, display ??= new DisplaySettings());
            sounds?.Attach(root, () => open && !leaving);
            UiFonts.Apply(root, font, osFontFamilies);
            view.SetAvailable(saves != null, CanGoToTitle);
            view.SetOpen(open);
        }
    }
}
