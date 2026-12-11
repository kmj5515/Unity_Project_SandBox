using System;
using AssetLoader;
using AvatarDress;
using AvatarDress.Demo;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>
    /// 사람 모습 NPC에 정해진 옷을 입힌다. 플레이어와 같은 꼬마 캐릭터 모델·옷 목록을 쓰고,
    /// 옷차림은 DressPreset JSON으로 적어 둔다(꾸미기 화면에서 저장하는 것과 같은 형식).
    /// 옷은 Addressables로 불러오므로 플레이할 때만 보인다. 다 입기 전에는 맨몸이 보이지 않게 모델을 숨기고,
    /// <see cref="RevealTimeout"/>초가 지나도 안 끝나면 그냥 보인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcOutfit : MonoBehaviour
    {
        public const float RevealTimeout = 5f;

        [Tooltip("옷 목록·슬롯 규칙이 든 설정 (DressDemoSettings_Chibi)")]
        [SerializeField] private DressDemoSettings settings;
        [SerializeField] private DressController avatar;
        [Tooltip("입힐 옷차림(DressPreset JSON)")]
        [SerializeField, TextArea(3, 12)] private string presetJson;

        private AddressablesAssetProvider provider;
        private Transform visual;
        private Vector3 visualScale;
        private bool hidden;
        private float hiddenSince;

        /// <summary>옷을 다 입었는지(실패해도 끝났으면 true).</summary>
        public bool IsDressed { get; private set; }

        public void Configure(DressDemoSettings newSettings, DressController newAvatar, string json)
        {
            settings = newSettings;
            avatar = newAvatar;
            presetJson = json;
        }

        private void Start()
        {
            if (avatar == null) avatar = GetComponentInChildren<DressController>();
            if (settings == null || settings.Catalog == null || avatar == null
                || !DressPreset.TryParse(presetJson, out var preset))
            {
                Debug.LogWarning($"[NpcOutfit] 설정·아바타·옷차림 중 비어 있거나 잘못된 것이 있어 {name}에게 옷을 입히지 않습니다.", this);
                enabled = false;
                return;
            }

            provider = new AddressablesAssetProvider();
            avatar.Initialize(provider, settings.SlotRules);
            Hide();
            DressAsync(preset).Forget();
        }

        private void Update()
        {
            provider?.Tick();
            if (hidden && Time.unscaledTime - hiddenSince > RevealTimeout) Reveal();
        }

        private void OnDestroy()
        {
            // 옷 조각 핸들은 DressController.OnDestroy가 놓는다(PlayerOutfit과 같은 정리 순서).
            provider?.Dispose();
            provider = null;
        }

        private async UniTaskVoid DressAsync(DressPreset preset)
        {
            var ct = this.GetCancellationTokenOnDestroy();
            try
            {
                await DressPresets.ApplyAsync(preset, settings.Catalog, avatar, avatar.GetComponent<AvatarAppearance>(), ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
            }
            IsDressed = true;
            Reveal(); // 실패해도 입을 수 있는 만큼 입었으면 보인다
        }

        // 끄지 않고 크기만 0으로 줄인다(꺼 두면 옷 입히기·애니메이터가 멈춘다).
        private void Hide()
        {
            visual = avatar.transform;
            visualScale = visual.localScale;
            visual.localScale = Vector3.zero;
            hidden = true;
            hiddenSince = Time.unscaledTime;
        }

        private void Reveal()
        {
            if (!hidden || visual == null) return;
            hidden = false;
            visual.localScale = visualScale;
        }
    }
}
