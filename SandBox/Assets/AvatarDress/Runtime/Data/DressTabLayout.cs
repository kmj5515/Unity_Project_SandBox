using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 커스터마이징 화면의 탭 구성. 상단 그룹(Outfits / Appearance) → 좌측 슬롯 탭 순서.
    /// 슬롯 자체(SlotDefinition)에는 UI 정보를 두지 않고 여기에서 한 번에 배치한다.
    /// 여기에 없는 슬롯(기본 신체 파트 Base_* 등)은 화면에 나오지 않는다.
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Tab Layout", fileName = "DressTabLayout")]
    public sealed class DressTabLayout : ScriptableObject
    {
        [Serializable]
        public sealed class Tab
        {
            public SlotDefinition Slot;
            [Tooltip("좌측 탭 아이콘. 비어 있으면 IconId 아이콘, 그것도 없으면 슬롯 이름만 보인다.")]
            public Sprite Icon;
            [Tooltip("코드로 그리는 아이콘 이름(UiKit.UiIconKind). 예: Hat, Shirt, Hair. Icon 스프라이트가 있으면 그쪽이 먼저다.")]
            public string IconId;
        }

        [Serializable]
        public sealed class Group
        {
            [Tooltip("상단 전환 버튼에 보일 이름. 예: Outfits")]
            public string Name;
            [Tooltip("상단 전환 버튼 아이콘 이름(UiKit.UiIconKind). 예: Shirt, Face")]
            public string IconId;
            public List<Tab> Tabs = new();
        }

        [SerializeField] private List<Group> groups = new();

        public IReadOnlyList<Group> Groups => groups;

        /// <summary>슬롯이 어느 그룹의 몇 번째 탭인지. 화면에 없는 슬롯이면 false.</summary>
        public bool TryFind(SlotDefinition slot, out int groupIndex, out int tabIndex)
        {
            for (groupIndex = 0; groupIndex < groups.Count; groupIndex++)
            {
                var tabs = groups[groupIndex].Tabs;
                if (tabs == null) continue;
                for (tabIndex = 0; tabIndex < tabs.Count; tabIndex++)
                {
                    if (slot != null && tabs[tabIndex]?.Slot == slot) return true;
                }
            }
            groupIndex = tabIndex = -1;
            return false;
        }

        public bool IsShown(SlotDefinition slot) => TryFind(slot, out _, out _);

        internal void SetForTest(List<Group> newGroups) => groups = newGroups ?? new List<Group>();

#if UNITY_EDITOR
        private void OnValidate()
        {
            var seen = new HashSet<SlotDefinition>();
            foreach (var group in groups)
            {
                if (group?.Tabs == null) continue;
                foreach (var tab in group.Tabs)
                {
                    if (tab?.Slot != null && !seen.Add(tab.Slot))
                        Debug.LogWarning($"[DressTabLayout] '{tab.Slot.name}' 슬롯이 여러 탭에 들어 있습니다. 첫 번째만 사용됩니다.", this);
                }
            }
        }
#endif
    }
}
