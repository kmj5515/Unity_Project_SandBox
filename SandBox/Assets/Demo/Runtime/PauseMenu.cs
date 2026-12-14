using System.Linq;
using Audio;
using UIStack;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// 일시 정지 메뉴. 계속하기 / 저장 / 설정(소리·화면) / 타이틀로 / 게임 종료.
    /// UI 스택의 Menu 레이어 화면이다. 입력 모드 Menu(이동·카메라 막음), 열려 있는 동안 게임 일시정지.
    ///
    /// 열고 닫기:
    ///  - 여는 것은 <see cref="DemoUIRouting"/>이 처리 안 된 뒤로가기(Esc·패드 B, 열린 화면이 없을 때)를 받아서 한다.
    ///    패드 Start는 이 메뉴가 직접 받는다(게임 입력이 허용될 때 열고, 열려 있으면 뒤로가기와 같다).
    ///  - Esc·패드 B(스택의 뒤로가기)는 하위 화면(저장·설정)이면 돌아가기, 아니면 메뉴 닫기.
    ///  - 게임을 멈추는 것도 이 메뉴가 아니라 스택의 일시정지 결과로 한다(DemoUIRouting → GamePause).
    ///  - 창이 포커스를 잃으면(빌드에서만, 기본) 이 메뉴를 연다. 다른 화면이 떠 있으면 그 화면이 이미 게임을 막고 있으므로 두지 않는다.
    ///
    /// 소리: GamePause가 바뀌면 게임 소리를 멈추고(IAudioService.SetPaused) 일시정지 RTPC(기본 Game_Paused = 1)를 보내
    /// Wwise가 환경음을 낮춘다. 메뉴 효과음은 일시정지를 무시하고(UiSounds → PostEventIgnoringPause) UI 버스로 들린다.
    /// 볼륨은 설정 화면에서 바로 Wwise RTPC로 보내 소리로 확인할 수 있다. 값은 PlayerPrefs에 남는다.
    ///
    /// 같이 하기 중에는 시간을 멈추지 않고(소리도 둔다), 포커스를 잃어도 열지 않으며, 참가자는 저장할 수 없다. '타이틀로'는 방을 나간다.
    /// '저장'은 수동 슬롯 3칸 중 하나에 저장한다(차 있는 칸은 한 번 더 눌러야 덮어쓴다). '타이틀로'는 자동 저장 후 페이드하며 타이틀 씬을 연다.
    /// 저장 알림은 메뉴가 닫혀 있어도(자동 저장) 화면 구석에 잠깐 뜬다. 그래서 스택이 숨기는 요소는 루트가 아니라 "overlay"다.
    /// 화면은 UI Toolkit(PauseMenu.uxml/uss + Settings.uxml)이고 같은 오브젝트의 UIDocument에 들어 있어야 한다(데모 생성기가 넣어 준다).
    /// 오디오 서비스는 WwiseAudioBootstrap이 IAudioClient로 넘겨준다. 없으면 값 저장·화면만 동작한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PauseMenu : ToolkitActivatableView, IAudioClient
    {
        [Tooltip("멈춘 동안 1, 아니면 0을 보내는 Wwise RTPC. 비우면 보내지 않는다")]
        [SerializeField] private string pausedRtpc = DefaultPausedRtpc;
        [Tooltip("'타이틀로'가 여는 씬. 빌드 설정에 없으면 버튼을 숨긴다")]
        [SerializeField] private string titleScene = TitleMenu.DefaultSceneName;
        [Tooltip("단축키를 받아도 되는지 물어볼 UI 라우터. 비우면 씬에서 찾는다")]
        [SerializeField] private UIRouter uiRouter;
        [Tooltip("창이 포커스를 잃으면(Alt+Tab 등) 이 메뉴를 열어 게임을 멈춘다. 백그라운드 실행이 켜져 있어 없으면 게임이 계속 돈다")]
        [SerializeField] private bool pauseOnFocusLoss = true;
        [Tooltip("에디터에서도 포커스를 잃으면 멈출지. 다른 에디터 창을 누를 때마다 멈추므로 기본은 끔")]
        [SerializeField] private bool pauseOnFocusLossInEditor;

        public const string DefaultPausedRtpc = "Game_Paused";

        // 패드 Start. Esc·패드 B는 UI 스택의 뒤로가기(UIBackInput)가 받는다.
        private readonly InputAction start = new("PauseStart", InputActionType.Button, "<Gamepad>/start");

        [Header("글꼴")]
        [Tooltip("비우면 아래 OS 글꼴 중 처음 찾은 것을 쓴다.")]
        [SerializeField] private FontAsset font;
        [SerializeField] private string[] osFontFamilies = UiFonts.DefaultFamilies;

        private PauseMenuView view;
        private SettingsPanel settings;
        private VolumeSettings volume;
        private DisplaySettings display;
        private UiSounds sounds;
        private BackgroundMusic music;
        private GameSaveController saves;
        private IAudioService audioService;
        private bool leaving;
        private bool warned;

        public VolumeSettings Volume => volume ??= new VolumeSettings(new PlayerPrefsVolumeStore());

        /// <summary>일시정지 덕킹 RTPC 이름(이름 검사용).</summary>
        public string PausedRtpc => pausedRtpc;

        protected override string DefaultLayerName => "Menu";
        protected override string RootElementName => "overlay";
        protected override string FirstFocusedName => "resume-button";

        // 같이 하기의 참가자는 세계를 저장하지 않는다(호스트가 저장한다).
        private bool CanSave => saves != null && NetSession.CanSaveWorld;

        private bool CanGoToTitle => !string.IsNullOrEmpty(titleScene) && Application.CanStreamedLevelBeLoaded(titleScene);

        private void Awake()
        {
            SetInputConfig(UIInputConfig.Menu);
            SetPausesGame(true);
            if (uiRouter == null) uiRouter = FindAnyObjectByType<UIRouter>();
            GamePause.Changed += OnGamePauseChanged;
            UiEventSystem.Ensure();
            sounds = UiSounds.Ensure(gameObject);
            music = BackgroundMusic.Ensure(gameObject, BackgroundMusic.VillageEvent); // 게임 씬 배경음악
        }

        // 저장 담당은 씬이 열린 직후(sceneLoaded) 만들어질 수 있어서 Start에서 잡는다.
        private void Start()
        {
            saves = GameSaveController.Current;
            if (saves != null) saves.Saved += OnSaved;
            view?.SetAvailable(CanSave, CanGoToTitle);
        }

        public void Initialize(IAudioService audioService, SoundBankManager bankManager)
        {
            this.audioService = audioService;
            Volume.Bind(audioService);
            OnGamePauseChanged(GamePause.IsPaused); // 연결되기 전에 이미 멈춰 있었을 수 있다.
        }

        // UIDocument는 켜질 때마다 트리를 새로 만들므로 연결도 여기서 한다.
        protected override void OnEnable()
        {
            base.OnEnable();
            start.performed += OnStartPressed;
            start.Enable();
            BuildView();
        }

        private void OnDisable()
        {
            start.performed -= OnStartPressed;
            start.Disable();
            Close();
            settings?.Dispose();
            settings = null;
            view = null;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (saves != null) saves.Saved -= OnSaved;
            GamePause.Changed -= OnGamePauseChanged;
            start.Dispose();
        }

        private void OnGamePauseChanged(bool paused)
        {
            if (audioService == null) return;
            if (!NetSession.IsMultiplayer) audioService.SetPaused(paused); // 같이 할 때는 세계가 멈추지 않으므로 소리도 둔다
            if (!string.IsNullOrEmpty(pausedRtpc)) audioService.SetRtpc(pausedRtpc, paused ? 1f : 0f);
        }

        // ───── 스택 훅 ─────

        protected override void OnOpened()
        {
            view?.ShowMain();
            sounds?.Play(UiSound.Confirm);
        }

        protected override void OnVisibilityChanged(bool visible) => view?.SetOpen(visible);

        protected override void OnClosed() => Volume.Flush();

        /// <summary>Esc·패드 B: 하위 화면이면 돌아가고, 아니면 닫는다. 떠나는 중이면 삼킨다.</summary>
        protected override bool HandleBack()
        {
            if (leaving) return true;
            sounds?.Play(UiSound.Back);
            if (view != null && view.Current != PauseMenuView.Panel.Main) view.ShowMain();
            else Close();
            return true;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus || !pauseOnFocusLoss || (Application.isEditor && !pauseOnFocusLossInEditor)) return;
            if (NetSession.IsMultiplayer) return; // 같이 할 때는 멈추지 않는다(한 PC에서 창 여러 개로 시험할 때 계속 열리지 않게)
            // 메뉴·확인창·꾸미기 화면이 이미 떠 있거나(그 화면이 게임을 막고 있다) 씬 전환 중이면 그대로 둔다.
            if (leaving || IsOpen || SceneTransition.IsBusy) return;
            if (uiRouter == null || uiRouter.GameplayInputAllowed) Open();
        }

        private void OnStartPressed(InputAction.CallbackContext _)
        {
            if (leaving) return;
            if (IsOpen)
            {
                if (HasInputFocus) HandleBack(); // 위에 다른 화면(확인창 등)이 떠 있으면 그 화면이 먼저다
                return;
            }
            if (uiRouter == null || uiRouter.GameplayInputAllowed) Open();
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
            if (CanSave) saves.Autosave();
            music?.FadeOut(); // 화면이 덮이는 동안 줄어든다
            // 화면이 다 덮인 뒤 메뉴를 닫아(→ 스택 일시정지 해제 → 시간·RTPC 복구) 떠난다(Wwise 엔진은 씬을 넘어 살아 있다).
            // 같이 하던 중이면 방을 나간다(호스트면 방이 닫히고 참가자들은 타이틀로 돌아간다).
            leaving = SceneTransition.Load(titleScene, beforeLoad: () =>
            {
                Close();
                NetSession.Leave();
            });
        }

        private static void Quit()
        {
            // 자동 저장은 GameSaveController.OnApplicationQuit가 한다.
            NetSession.Leave();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void BuildView()
        {
            view = null;
            var root = Document != null ? Document.rootVisualElement : null;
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
            view.ResumeClicked += () => Close();
            view.QuitClicked += Quit;
            view.SaveClicked += ShowSaveSlots;
            view.SettingsClicked += ShowSettings;
            view.TitleClicked += GoToTitle;
            if (view.Slots != null) view.Slots.Chosen += OnSlotChosen;
            if (view.SettingsRoot != null) settings = new SettingsPanel(view.SettingsRoot, Volume, display ??= new DisplaySettings());
            sounds?.Attach(root, () => IsOpen && !leaving);
            UiFonts.Apply(root, font, osFontFamilies);
            InputPrompts.BindHints(root);
            view.SetAvailable(CanSave, CanGoToTitle);
            view.SetOpen(IsVisible);
        }
    }
}
