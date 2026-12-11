using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace AvatarDress
{
    [CreateAssetMenu(menuName = "AvatarDress/Item", fileName = "Item_")]
    public sealed class DressItemDefinition : ScriptableObject
    {
        [SerializeField] private string itemId;
        [SerializeField] private SlotDefinition slot;
        [SerializeField] private AssetReferenceGameObject prefab;
        [SerializeField] private int loadPriority;

        [Tooltip("SlotInteraction 이 참조하는 태그. 예: NoHairScaling")]
        [SerializeField] private List<string> tags = new();

        [Tooltip("이 아이템을 입는 동안 숨길 기본 신체 파트(AvatarRig.BasePart.Slot 기준). 슬롯 규칙(SlotRuleSet)의 숨김과 합쳐진다.\n예: 후디 → Base_Arm")]
        [SerializeField] private List<SlotDefinition> hidesBaseParts = new();

        [Tooltip("UI 그리드용 썸네일. Addressables 로 필요할 때만 로드한다(주소 규칙: {itemId}.icon).\n프로젝트 창 우클릭 > AvatarDress > 썸네일 다시 만들기 로 생성·갱신.")]
        [SerializeField] private AssetReferenceSprite icon;

        [Tooltip("바꿀 수 있는 색(최대 3개). 순서가 곧 마스크 채널 R·G·B. 비워 두면 색 변경 없음.")]
        [SerializeField] private List<DressColorChannel> colorChannels = new();

        [Tooltip("메인 색 영역에 무늬를 넣을 수 있는지. 머티리얼에 무늬 위치·법선 맵이 구워져 있어야 한다.")]
        [SerializeField] private bool supportsPattern;

        public string ItemId => itemId;
        public bool SupportsPattern => supportsPattern && colorChannels.Count > 0;
        public SlotDefinition Slot => slot;
        public object AssetKey => prefab != null ? prefab.RuntimeKey : null;
        /// <summary>썸네일 로드 키. 아이콘이 없으면 null.</summary>
        public object IconKey => icon != null && icon.RuntimeKeyIsValid() ? icon.RuntimeKey : null;
        public int LoadPriority => loadPriority;
        public IReadOnlyList<string> Tags => tags;
        public IReadOnlyList<SlotDefinition> HidesBaseParts => hidesBaseParts;

        public IReadOnlyList<DressColorChannel> ColorChannels => colorChannels;

        public bool HasTag(string tag) => tags.Contains(tag);

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (colorChannels.Count <= DressColors.MaxChannels) return;
            Debug.LogWarning($"[AvatarDress] '{name}' 의 색 채널은 최대 {DressColors.MaxChannels}개입니다. 넘치는 채널은 무시됩니다.", this);
        }
#endif

        internal static DressItemDefinition CreateForTest(string id, SlotDefinition slot, params string[] tags)
        {
            var def = CreateInstance<DressItemDefinition>();
            def.name = id;
            def.itemId = id;
            def.slot = slot;
            def.tags = new List<string>(tags);
            return def;
        }

        internal void SetColorChannelsForTest(params DressColorChannel[] channels) => colorChannels = new List<DressColorChannel>(channels);

        internal void SetSupportsPatternForTest(bool value) => supportsPattern = value;

        internal void SetHidesBasePartsForTest(params SlotDefinition[] parts) => hidesBaseParts = new List<SlotDefinition>(parts);
    }
}
