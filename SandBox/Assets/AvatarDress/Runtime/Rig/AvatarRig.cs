using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 아바타 베이스(스켈레톤 + 기본 신체 파트)를 기술하는 컴포넌트. 상태를 갖지 않는다.
    /// 장착 상태는 DressController 가 소유한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AvatarRig : MonoBehaviour
    {
        [Serializable]
        public struct BasePart
        {
            [Tooltip("SlotRule.HidesBaseParts 에서 이 파트를 가리킬 때 쓰는 슬롯")]
            public SlotDefinition Slot;
            public GameObject Object;
        }

        [SerializeField] private Transform skeletonRoot;
        [SerializeField] private List<BasePart> baseParts = new();
        [SerializeField] private HideMaskCompositor hideMask = new();

        public Transform SkeletonRoot => skeletonRoot;
        public IReadOnlyList<BasePart> BaseParts => baseParts;
        public HideMaskCompositor HideMask => hideMask;

        /// <summary>hidden 에 속한 슬롯의 기본 파트는 끄고 나머지는 켠다(전체 재계산 결과를 그대로 반영).</summary>
        public void ApplyBaseVisibility(IReadOnlyCollection<SlotDefinition> hidden)
        {
            foreach (var part in baseParts)
            {
                if (part.Object == null) continue;
                bool visible = hidden == null || !Contains(hidden, part.Slot);
                if (part.Object.activeSelf != visible) part.Object.SetActive(visible);
            }
        }

        private static bool Contains(IReadOnlyCollection<SlotDefinition> set, SlotDefinition slot)
        {
            if (set is ICollection<SlotDefinition> c) return c.Contains(slot);
            foreach (var s in set) if (s == slot) return true;
            return false;
        }

        private void OnDestroy()
        {
            hideMask?.Release();
        }

        internal void ConfigureForTest(Transform root, List<BasePart> parts = null)
        {
            skeletonRoot = root;
            baseParts = parts ?? new List<BasePart>();
        }
    }
}
