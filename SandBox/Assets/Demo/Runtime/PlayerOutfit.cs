using System.Linq;
using AssetLoader;
using AvatarDress;
using AvatarDress.Demo;
using AvatarDress.UI;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Demo
{
    /// <summary>
    /// 마을 데모 캐릭터에 시작 옷을 입히고 꾸미기 화면을 연결한다.
    /// 꾸미기 데모에서 저장한 프리셋이 있으면 그 모습으로, 없으면 설정의 기본 구성으로 입는다.
    /// 다 입은 뒤 화면 구석 '옷 갈아입기' 버튼이나 단축키(기본 C, 패드 Y)로 꾸미기 화면을 연다.
    /// 열린 동안 Esc(패드 B)는 '돌아가기'(바뀐 게 있으면 확인창), 완료를 누르면 꾸미기 데모와 같은 파일에 저장한다.
    /// 옷은 Addressables 로 불러오므로 플레이할 때만 보인다(편집 중 씬에서는 맨몸).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerOutfit : MonoBehaviour
    {
        [Tooltip("옷 목록·슬롯 규칙·기본 구성이 든 설정 (DressDemoSettings_Chibi)")]
        [SerializeField] private DressDemoSettings settings;
        [Tooltip("꾸미기 데모에서 저장한 모습이 있으면 그걸 입는다. 끄면 늘 기본 구성")]
        [SerializeField] private bool useSavedPreset = true;
        [Tooltip("옷을 입힐 아바타. 비우면 자식에서 찾는다")]
        [SerializeField] private DressController avatar;

        [Header("꾸미기 화면")]
        [Tooltip("옷 갈아입기 화면. 비우면 씬에서 찾는다. 없으면 갈아입기 없이 옷만 입는다")]
        [SerializeField] private DressCustomizeScreen customizeScreen;
        [Tooltip("꾸미기 화면을 여는 키")]
        [SerializeField] private InputAction openScreen = KeyAndPad("OpenDress", "<Keyboard>/c", GamepadOpen);
        [Tooltip("꾸미기 화면에서 돌아가는 키")]
        [SerializeField] private InputAction backScreen = KeyAndPad("BackDress", "<Keyboard>/escape", GamepadBack);

        private const string GamepadOpen = "<Gamepad>/buttonNorth";
        private const string GamepadBack = "<Gamepad>/buttonEast";

        private AddressablesAssetProvider provider;
        private bool screenReady;

        /// <summary>옷 로딩에 쓰는 로더. 꾸미기 화면을 붙일 때 같은 로더를 넘긴다.</summary>
        public IAssetProvider Provider => provider;
        public DressController Avatar => avatar;
        public DressDemoSettings Settings => settings;

        /// <summary>
        /// 시작할 때 입을 모습(DressPreset JSON). Start 전에 정하면 저장 파일·기본 구성 대신 이걸 입는다(불러오기용).
        /// 깨진 JSON이면 경고 후 평소대로 입는다.
        /// </summary>
        public string StartPresetJson { get; set; }

        /// <summary>
        /// 지금 모습(저장용). 다 입기 전이면 입으려던 모습을 돌려준다. 아무것도 모르면 null.
        /// </summary>
        public string CurrentPresetJson
        {
            get
            {
                if (dressed && avatar != null && avatar.PendingCount == 0)
                    return DressPresets.Capture(avatar, avatar.GetComponent<AvatarAppearance>()).ToJson();
                return startedFromJson;
            }
        }

        private bool dressed;
        private string startedFromJson;

        private void Awake()
        {
            if (customizeScreen == null)
                customizeScreen = FindAnyObjectByType<DressCustomizeScreen>(FindObjectsInactive.Include);
            InputDefaults.EnsureGamepadBinding(openScreen, GamepadOpen);
            InputDefaults.EnsureGamepadBinding(backScreen, GamepadBack);
        }

        private static InputAction KeyAndPad(string name, string key, string pad)
        {
            var action = new InputAction(name, InputActionType.Button, key);
            action.AddBinding(pad);
            return action;
        }

        private void OnEnable()
        {
            openScreen.performed += OnOpenPressed;
            backScreen.performed += OnBackPressed;
            openScreen.Enable();
            backScreen.Enable();
        }

        private void OnDisable()
        {
            openScreen.performed -= OnOpenPressed;
            backScreen.performed -= OnBackPressed;
            openScreen.Disable();
            backScreen.Disable();
        }

        private void Start()
        {
            if (avatar == null) avatar = GetComponentInChildren<DressController>();
            if (settings == null || avatar == null)
            {
                Debug.LogWarning("[PlayerOutfit] Settings 또는 아바타가 비어 있어 옷을 입히지 않습니다. 메뉴 Tools/Demo/마을 데모 플레이어 배치 를 다시 실행해 보세요.", this);
                enabled = false;
                return;
            }

            provider = new AddressablesAssetProvider();
            avatar.Initialize(provider, settings.SlotRules);
            if (customizeScreen != null) customizeScreen.Finished += OnFinished;
            DressAsync().Forget();
        }

        private void Update() => provider?.Tick();

        private void OnDestroy()
        {
            if (customizeScreen != null) customizeScreen.Finished -= OnFinished;
            provider?.Dispose();
            provider = null;
        }

        private async UniTaskVoid DressAsync()
        {
            var ct = this.GetCancellationTokenOnDestroy();
            if (TryGetStartPreset(out var preset))
            {
                startedFromJson = preset.ToJson();
                await DressPresets.ApplyAsync(preset, settings.Catalog, avatar, avatar.GetComponent<AvatarAppearance>(), ct);
            }
            else
            {
                await avatar.EquipManyAsync(settings.DefaultLoadout.Where(i => i != null), ct);
            }
            dressed = true;

            // 다 입은 뒤에 대상을 정해야 '돌아가기'가 되돌릴 기준 모습이 완성된 상태로 잡힌다.
            // 그 전까지는 버튼도 숨어 있고 단축키도 무시된다.
            if (customizeScreen == null) return;
            var setup = new DressCustomizeSetup(settings.Catalog, settings.TabLayout, settings.Palette, settings.RandomRules);
            screenReady = customizeScreen.SetTarget(avatar, provider, setup);
        }

        // 불러온 저장의 모습 → 꾸미기 데모에서 저장한 모습 → 없음(기본 구성) 순.
        private bool TryGetStartPreset(out DressPreset preset)
        {
            preset = null;
            if (!string.IsNullOrEmpty(StartPresetJson))
            {
                if (DressPreset.TryParse(StartPresetJson, out preset)) return true;
                Debug.LogWarning("[PlayerOutfit] 저장된 옷차림을 읽을 수 없어 평소 모습으로 입습니다.", this);
            }
            return useSavedPreset && DressPresetFile.TryLoad(DressDemo.PresetPath, out preset);
        }

        private void OnOpenPressed(InputAction.CallbackContext _)
        {
            if (screenReady && !customizeScreen.IsOpen && !GamePause.IsPaused) customizeScreen.Open();
        }

        private void OnBackPressed(InputAction.CallbackContext _)
        {
            if (screenReady && customizeScreen.IsOpen) customizeScreen.RequestReturn();
        }

        private static void OnFinished(DressPreset preset)
        {
            if (DressPresetFile.TrySave(DressDemo.PresetPath, preset))
                Debug.Log($"[PlayerOutfit] 모습 저장 → {DressDemo.PresetPath}");
        }
    }
}
