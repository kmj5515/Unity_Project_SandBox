using System.Linq;
using AssetLoader;
using AvatarDress.UI;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace AvatarDress.Demo
{
    /// <summary>
    /// 데모 진입점. 에셋 로더를 만들고(Tick·Dispose 포함) 아바타를 초기화한 뒤
    /// 저장된 프리셋(없으면 기본 구성)을 입히고 커스터마이징 화면을 연다.
    /// 화면에서 완료를 누르면 프리셋을 파일로 저장한다.
    /// </summary>
    public sealed class DressDemo : MonoBehaviour
    {
        [SerializeField] private DressDemoSettings settings;
        [Tooltip("씬에 놓인 아바타(AvatarRig + DressController)")]
        [SerializeField] private DressController avatar;
        [Tooltip("커스터마이징 화면(UIDocument + DressCustomizeScreen)")]
        [SerializeField] private DressCustomizeScreen screen;
        [Tooltip("시작하자마자 화면을 연다. 끄면 오른쪽 아래 버튼으로 연다")]
        [SerializeField] private bool openOnStart = true;

        private AddressablesAssetProvider provider;

        /// <summary>데모 프리셋 파일. 실제 게임은 저장 위치를 직접 정한다(런타임은 JSON 문자열만 다룬다).</summary>
        public static string PresetPath => System.IO.Path.Combine(Application.persistentDataPath, "avatar_preset.json");

        public DressController Avatar => avatar;
        public AvatarAppearance Appearance => avatar != null ? avatar.GetComponent<AvatarAppearance>() : null;

        private void Start()
        {
            if (settings == null || avatar == null || screen == null)
            {
                Debug.LogError("[DressDemo] Settings, Avatar, Screen 중 비어 있는 칸이 있습니다. 메뉴 Tools/AvatarDress/Chibi 콘텐츠 생성 을 다시 실행해 보세요.", this);
                enabled = false;
                return;
            }

            provider = new AddressablesAssetProvider();
            // 로더 상태 오버레이(F1). 씬에 없으면 붙인다.
            var overlay = GetComponent<LoaderStatsOverlay>();
            if (overlay == null) overlay = gameObject.AddComponent<LoaderStatsOverlay>();
            overlay.Bind(provider);
            avatar.Initialize(provider, settings.SlotRules);
            screen.Finished += OnFinished;
            StartAsync().Forget();
        }

        private void Update() => provider?.Tick();

        private void OnDestroy()
        {
            if (screen != null) screen.Finished -= OnFinished;
            // 아바타가 먼저 파괴되든 나중에 파괴되든 핸들 반납은 안전하다(Dispose 이후 반납은 무시됨).
            provider?.Dispose();
            provider = null;
        }

        private async UniTaskVoid StartAsync()
        {
            var ct = this.GetCancellationTokenOnDestroy();
            if (TryLoadSaved(out var saved))
            {
                await DressPresets.ApplyAsync(saved, settings.Catalog, avatar, Appearance, ct);
            }
            else
            {
                await avatar.EquipManyAsync(settings.DefaultLoadout.Where(i => i != null), ct);
            }

            // 다 입은 뒤에 열어야 '돌아가기'가 되돌릴 기준 모습이 완성된 상태로 잡힌다.
            var setup = new DressCustomizeSetup(settings.Catalog, settings.TabLayout, settings.Palette, settings.RandomRules);
            if (!screen.SetTarget(avatar, provider, setup)) return;
            if (openOnStart) screen.Open();
        }

        private void OnFinished(DressPreset preset)
        {
            var json = preset.ToJson(pretty: true);
            System.IO.File.WriteAllText(PresetPath, json);
            Debug.Log($"[DressDemo] 프리셋 저장 → {PresetPath}\n{json}");
        }

        private static bool TryLoadSaved(out DressPreset preset)
        {
            preset = null;
            if (!System.IO.File.Exists(PresetPath)) return false;
            if (DressPreset.TryParse(System.IO.File.ReadAllText(PresetPath), out preset)) return true;
            Debug.LogWarning($"[DressDemo] 프리셋 파일을 읽지 못해 기본 구성으로 시작합니다: {PresetPath}");
            return false;
        }
    }
}
