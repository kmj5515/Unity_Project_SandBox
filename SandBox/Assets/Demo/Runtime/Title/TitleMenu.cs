using System.Linq;
using Audio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// 타이틀 화면. 이어하기(가장 최근 저장) / 새 게임 / 불러오기(자동 저장 + 슬롯 3칸, 삭제 가능) / 설정(볼륨) / 종료.
    /// 고른 저장은 GameSession에 맡기고 게임 씬을 연다. 실제 되돌리기는 게임 씬의 GameSaveController가 한다.
    /// 볼륨은 PlayerPrefs에만 남기고(이 씬에는 Wwise가 없을 수 있다) 게임 씬이 열리면 그 값으로 적용된다.
    /// Esc·패드 B는 하위 화면에서 돌아가기.
    /// 화면은 UI Toolkit(Title.uxml/uss)이고 같은 오브젝트의 UIDocument에 들어 있어야 한다(Tools/Demo/타이틀 씬 만들기).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class TitleMenu : MonoBehaviour
    {
        public const string DefaultSceneName = "Title";
        public const string DefaultGameScene = "VillageDemo";

        [Tooltip("새 게임이 여는 씬(빌드 설정에 있어야 한다). 저장을 불러올 때는 저장에 적힌 씬을 먼저 시도한다.")]
        [SerializeField] private string gameScene = DefaultGameScene;

        [Header("글꼴")]
        [Tooltip("비우면 아래 OS 글꼴 중 처음 찾은 것을 쓴다.")]
        [SerializeField] private FontAsset font;
        [SerializeField] private string[] osFontFamilies = UiFonts.DefaultFamilies;

        private readonly InputAction back = new("TitleBack", InputActionType.Button);
        private UIDocument document;
        private TitleMenuView view;
        private VolumeSettings volume;
        private SaveStore store;
        private AsyncOperation loading;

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
            Volume.Changed += OnVolumeChanged;

            // 게임에서 일시 정지한 채로 넘어왔어도 타이틀은 정상 시간으로.
            GamePause.Resume();
            Time.timeScale = 1f;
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
            view = null;
        }

        private void OnDestroy()
        {
            if (volume != null) volume.Changed -= OnVolumeChanged;
            back.Dispose();
        }

        private void Update()
        {
            if (loading != null && view != null)
                view.SetLoading(loading.progress / 0.9f); // allowSceneActivation 없이도 0.9에서 전환된다
        }

        private void OnBack(InputAction.CallbackContext _)
        {
            if (view == null || loading != null) return;
            if (view.Current is TitleMenuView.Panel.Load or TitleMenuView.Panel.Settings) ShowMain();
        }

        private void OnVolumeChanged(VolumeChannel channel, int value) => view?.ShowVolume(channel, value);

        // ───── 화면 ─────

        private void ShowMain()
        {
            Volume.Flush();
            string latest = Store.LatestSlot();
            SaveData data = null;
            bool hasLatest = latest != null && Store.TryLoad(latest, out data);
            view.SetContinue(hasLatest ? $"{SaveFormat.SlotName(latest)} · {SaveFormat.Summary(data)}" : null);
            view.SetLoadEnabled(SaveStore.AllSlots.Any(Store.Exists));
            view.Show(TitleMenuView.Panel.Main);
        }

        private void ShowLoad() => view.ShowLoad(SaveStore.AllSlots.Select(slot =>
            new SaveSlotListView.Row(slot, Store.TryLoad(slot, out var data) ? data : null)));

        private void ShowSettings()
        {
            foreach (var channel in VolumeSettings.Channels) view.ShowVolume(channel, Volume.Get(channel));
            view.ShowSettings();
        }

        // ───── 시작 ─────

        private void Continue()
        {
            string latest = Store.LatestSlot();
            if (latest != null) LoadSlot(latest);
            else ShowMain();
        }

        private void NewGame()
        {
            if (!CanLoad(gameScene)) return;
            GameSession.StartNew();
            StartLoading(gameScene, "새 게임을 시작합니다");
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
            StartLoading(scene, $"{SaveFormat.SlotName(slot)} 불러오는 중");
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

        private void StartLoading(string scene, string text)
        {
            if (loading != null) return;
            Volume.Flush();
            view.Show(TitleMenuView.Panel.Loading);
            view.SetLoading(0f, text);
            loading = SceneManager.LoadSceneAsync(scene);
        }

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
            view.QuitClicked += Quit;
            view.BackClicked += ShowMain;
            view.ResetVolumeClicked += Volume.ResetToDefaults;
            view.VolumeEdited += Volume.Set;
            if (view.Slots != null)
            {
                view.Slots.Chosen += LoadSlot;
                view.Slots.DeleteConfirmed += DeleteSlot;
            }
            view.SetVersion($"v{Application.version}");
            UiFonts.Apply(root, font, osFontFamilies);
            ShowMain();
        }
    }
}
