using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 고를 수 있는 아이템 목록. 커스터마이징 화면이 슬롯별 목록을 여기서 꺼낸다.
    /// 목록 순서가 곧 화면에 보이는 순서다.
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Catalog", fileName = "DressCatalog")]
    public sealed class DressCatalog : ScriptableObject
    {
        [SerializeField] private List<DressItemDefinition> items = new();

        public IReadOnlyList<DressItemDefinition> Items => items;

        /// <summary>slot 에 속한 아이템을 목록 순서대로 result 에 담는다(result 는 먼저 비운다).</summary>
        public void GetItems(SlotDefinition slot, List<DressItemDefinition> result)
        {
            result.Clear();
            if (slot == null) return;
            foreach (var item in items)
            {
                if (item != null && item.Slot == slot) result.Add(item);
            }
        }

        /// <summary>itemId 로 찾는다. 없으면 null.</summary>
        public DressItemDefinition Find(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            foreach (var item in items)
            {
                if (item != null && item.ItemId == itemId) return item;
            }
            return null;
        }

        internal void SetForTest(List<DressItemDefinition> newItems) => items = newItems ?? new List<DressItemDefinition>();

#if UNITY_EDITOR
        private void OnValidate()
        {
            var seen = new HashSet<string>();
            foreach (var item in items)
            {
                if (item == null) continue;
                if (item.Slot == null)
                    Debug.LogWarning($"[DressCatalog] '{item.name}' 에 슬롯이 없어 어느 탭에도 나오지 않습니다.", this);
                if (!string.IsNullOrEmpty(item.ItemId) && !seen.Add(item.ItemId))
                    Debug.LogWarning($"[DressCatalog] itemId '{item.ItemId}' 가 중복입니다. Find 는 첫 번째만 돌려줍니다.", this);
            }
        }
#endif
    }
}
