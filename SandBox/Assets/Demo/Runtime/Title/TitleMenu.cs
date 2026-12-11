using System;
using System.Collections.Generic;
using System.Linq;
using Audio;
using Audio.Validation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// 타이틀 화면. 이어하기(가장 최근 저장) / 새 게임 / 불러오기(자동 저장 + 슬롯 3칸, 삭제 가능) / 설정(소리·화면) / 크레딧 / 종료.
    /// 고른 저장은 GameSession에 맡기고 페이드하며 게임 씬을 연다. 실제 되돌리기는 게임 씬의 GameSaveController가 한다.
    /// 자동 저장이 있는데 새 게임을 누르면 한 번 더 눌러야 시작한다(진행하면 자동 저장 칸이 새 진행으로 덮이므로).
    /// 씬에 Wwise가 있으면(타이틀 씬 생성기가 둔다) 배경 환경음을 틀고 볼륨을 바로 들려준다. 없으면 값만 저장한다.
    /// Esc·패드 B는 하위 화면에서 돌아가기.
    /// 배경은 TitleBackdrop(Title.uxml 안, 코드로 그림)이 그린다.
    /// 화면은 UI Toolkit(Title.uxml/uss + Settings.uxml)이고 같은 오브젝트의 UIDocument에 들어 있어야 한다(Tools/Demo/타이틀 씬 만들기).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class TitleMenu : MonoBehaviour, IAudioClient
    {
        public const string DefaultSceneName = "Title";
        public const string DefaultGameScene = "VillageDemo";
        public const string DefaultAmbienceBank = "Amb_Forest";
        public const string DefaultAmbienceEvent = "Play_Amb_Forest";
        private const int AmbienceFadeOutMs = 300;

        [Tooltip("새 게임이 여는 씬(빌드 설정에 있어야 한다). 저장을 불러올 때는 저장에 적힌 씬을 먼저 시도한다.")]
        [SerializeField] private string gameScene = DefaultGameScene;

        [Header("배경 환경음 (비우면 끈다)")]
        [SerializeField] private string ambienceBank = DefaultAmbienceBank;
        [SerializeField] private string ambienceEvent = DefaultAmbienceEvent;

        [Header("글꼴")]
        [Tooltip("비우면 아래 OS 글꼴 중 처음 찾은 것을 쓴다.")]
        [SerializeField] private FontAsset font;
        [SerializeField] private string[] osFontFamilies = UiFonts.DefaultFamilies;

        private readonly InputAction back = new("TitleBack", InputActionType.Button);
        private UIDocument document;
        private TitleMenuView view;
        private SettingsPanel settings;
        private VolumeSettings volume;
        private DisplaySettings display;
        private UiSounds sounds;
        private SaveStore store;
        private bool leaving;
        private bool newGameArmed;

        private IAudioService audioService;
        private ISoundBankHandle ambienceHandle;
        private AudioPlayback ambience;

        public SaveStore Store
        {
            get => store ??= SaveStore.Default;
            set => store = value;
        }

        public VolumeSettings Volume => volume ??= new VolumeSettings(new PlayerPrefsVolumeStore());

        public TitleMenuView View => view;

        private void Awake()
        {
            document = GetComponent<UIDocument>();
            back.AddBinding("<Keyboard>/escape");
            back.AddBinding("<Gamepad>/buttonEast");
            UiEventSystem.Ensure();
            sounds = UiSounds.Ensure(gameObject);

            // 게임에서 일시 정지한 채로 넘어왔어도 타이틀은 정상 시간으로.
            GamePause.ResumeAll();
            Time.timeScale = 1f;
        }

        public void Initialize(IAudioService audioService, SoundBankManager bankManager)
        {
            this.audioService = audioService;
            Volume.Bind(audioService);
            audioService?.SetRtpc(PauseMenu.DefaultPausedRtpc, 0f);
            if (bankManager == null || string.IsNullOrEmpty(ambienceBank) || string.IsNullOrEmpty(ambienceEvent)) return;
            try
            {
                ambienceHandle = bankManager.Acquire(ambienceBank);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[TitleMenu] 배경음 뱅크 '{ambienceBank}'를 올리지 못했습니다: {e.Message}", this);
            }
        }

        private void OnEnable()
        {
            back.performed += OnBack;
            back.Enable();
            BuildView();
        }

        private void OnDisable()
        {
            back.performed -= OnBack;
            back.Disable();
            Volume.Flush();
            settings?.Dispose();
            settings = null;
            view = null;
        }

        private void OnDestroy()
        {
            back.Dispose();
            ambienceHandle?.Dispose();
        }

        // 뱅크가 올라오면 환경음을 한 번 튼다.
        private void Update()
        {
            if (leaving || ambience.IsValid || audioService == null || ambienceHandle == null || !ambienceHandle.IsReady) return;
            ambience = audioService.PostEvent(ambienceEvent, gameObject);
            if (ambience.IsValid) return;
            ambienceHandle.Dispose(); // 실패하면 다시 시도하지 않는다
            ambienceHandle = null;
        }

        private void OnBack(InputAction.CallbackContext _)
        {
            if (view == null || leaving || view.Current == TitleMenuView.Panel.Main) return;
            sounds.Play(UiSound.Back);
            ShowMain();
        }

        // ───── 화면 ─────

        private void ShowMain()
        {
            newGameArmed = false;
            Volume.Flush();
            string latest = Store.LatestSlot();
            SaveData data = null;
            bool hasLatest = latest != null && Store.TryLoad(latest, out data);
            view.SetContinue(hasLatest ? $"{SaveFormat.SlotName(latest)} · {SaveFormat.Summary(data)}" : null);
            view.SetLoadEnabled(SaveStore.AllSlots.Any(Store.Exists));
            view.Show(TitleMenuView.Panel.Main);
        }

        private void ShowLoad()
        {
            newGameArmed = false;
            view.ShowLoad(SaveStore.AllSlots.Select(slot =>
                new SaveSlotListView.Row(slot, Store.TryLoad(slot, out var data) ? data : null)));
        }

        private void ShowSettings()
        {
            if (settings == null) return;
            newGameArmed = false;
            settings.Refresh();
            view.Show(TitleMenuView.Panel.Settings);
            settings.FocusFirst();
        }

        private void ShowCredits()
        {
            newGameArmed = false;
            view.ShowCredits();
        }

        // ───── 시작 ─────

        private void Continue()
        {
            newGameArmed = false;
            string latest = Store.LatestSlot();
            if (latest != null) LoadSlot(latest);
            else ShowMain();
        }

        private void NewGame()
        {
            if (!CanLoad(gameScene)) return;
            if (!newGameArmed && Store.Exists(SaveStore.AutoSlot))
            {
                newGameArmed = true;
                view.SetMessage("새 게임을 진행하면 자동 저장 칸이 새 진행으로 바뀝니다(슬롯 1~3은 그대로). 한 번 더 누르면 시작합니다.", info: true);
                return;
            }
            GameSession.StartNew();
            StartGame(gameScene);
        }

        private void LoadSlot(string slot)
        {
            if (!Store.TryLoad(slot, out var data))
            {
                view.SetMessage($"{SaveFormat.SlotName(slot)}을(를) 읽지 못했습니다");
                return;
            }
            string scene = !string.IsNullOrEmpty(data.Scene) && Application.CanStreamedLevelBeLoaded(data.Scene) ? data.Scene : gameScene;
            if (!CanLoad(scene)) return;
            GameSession.StartFrom(data);
            StartGame(scene);
        }

        private void DeleteSlot(string slot)
        {
            Store.Delete(slot);
            if (SaveStore.AllSlots.Any(Store.Exists)) ShowLoad();
            else ShowMain();
        }

        private bool CanLoad(string scene)
        {
            if (!string.IsNullOrEmpty(scene) && Application.CanStreamedLevelBeLoaded(scene)) return true;
            view.SetMessage($"게임 씬 '{scene}'이(가) 빌드 설정에 없습니다. Tools/Demo/마을 데모 맵 생성을 먼저 실행해 주세요.");
            Debug.LogWarning($"[TitleMenu] 씬 '{scene}'을(를) 열 수 없습니다(빌드 설정 확인).", this);
            return false;
        }

        private void StartGame(string scene)
        {
            if (leaving) return;
            Volume.Flush();
            // 환경음은 화면이 덮이는 동안 줄어들어 씬이 바뀌기(뱅크 해제) 전에 끝난다.
            if (ambience.IsValid) audioService?.Stop(ambience, AmbienceFadeOutMs);
            leaving = SceneTransition.Load(scene);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>이름 검사용(배경음 뱅크·이벤트).</summary>
        public IEnumerable<AudioNameReference> AudioNames(string source)
        {
            if (string.IsNullOrEmpty(ambienceBank) || string.IsNullOrEmpty(ambienceEvent)) yield break;
            yield return new AudioNameReference(AudioNameKind.Bank, ambienceBank, source);
            yield return new AudioNameReference(AudioNameKind.Event, ambienceEvent, source);
        }

        private void BuildView()
        {
            view = null;
            var root = document != null ? document.rootVisualElement : null;
            if (root == null || root.Q("main-panel") == null)
            {
                Debug.LogWarning("[TitleMenu] 타이틀 화면 UXML이 없습니다. Tools/Demo/타이틀 씬 만들기로 다시 만들어 주세요.", this);
                return;
            }

            view = new TitleMenuView(root);
            view.ContinueClicked += Continue;
            view.NewGameClicked += NewGame;
            view.LoadClicked += ShowLoad;
            view.SettingsClicked += ShowSettings;
            view.CreditsClicked += ShowCredits;
            view.QuitClicked += Quit;
            view.BackClicked += ShowMain;
            if (view.Slots != null)
            {
                view.Slots.Chosen += LoadSlot;
                view.Slots.DeleteConfirmed += DeleteSlot;
            }
            if (view.SettingsRoot != null) settings = new SettingsPanel(view.SettingsRoot, Volume, display ??= new DisplaySettings());
            sounds?.Attach(root);
            view.SetVersion($"v{Application.version}");
            UiFonts.Apply(root, font, osFontFamilies);
            InputPrompts.BindHints(root);
            ShowMain();
        }
    }
}
