using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress.Demo
{
    /// <summary>데모 씬 설정. 어떤 아이템을 고를 수 있고, 시작할 때 무엇을 입는지.</summary>
    [CreateAssetMenu(menuName = "AvatarDress/Demo Settings", fileName = "DressDemoSettings")]
    public sealed class DressDemoSettings : ScriptableObject
    {
        [Tooltip("패널에서 고를 수 있는 아이템 목록")]
        [SerializeField] private DressCatalog catalog;

        [Tooltip("슬롯 충돌·숨김 규칙. 비워 두면 규칙 없이 동작")]
        [SerializeField] private SlotRuleSet slotRules;

        [Tooltip("패널의 그룹·슬롯 탭 순서")]
        [SerializeField] private DressTabLayout tabLayout;

        [Tooltip("시작할 때와 '기본 장착' 버튼을 누를 때 입힐 아이템")]
        [SerializeField] private List<DressItemDefinition> defaultLoadout = new();

        [Tooltip("색 스와치 후보(아이템 색·피부색). 랜덤 코디에서도 이 색만 쓴다")]
        [SerializeField] private DressColorPalette palette;

        [Tooltip("랜덤 코디·랜덤 캐릭터 규칙. 비워 두면 랜덤 버튼이 꺼진다")]
        [SerializeField] private DressRandomRules randomRules;

        [Tooltip("코디 탭의 추천 코디. 비워 두면 코디 탭이 꺼진다")]
        [SerializeField] private DressOutfitCollection outfits;

        public DressCatalog Catalog => catalog;
        public DressOutfitCollection Outfits => outfits;
        public SlotRuleSet SlotRules => slotRules;
        public DressTabLayout TabLayout => tabLayout;
        public IReadOnlyList<DressItemDefinition> DefaultLoadout => defaultLoadout;
        public DressColorPalette Palette => palette;
        public DressRandomRules RandomRules => randomRules;
    }
}
