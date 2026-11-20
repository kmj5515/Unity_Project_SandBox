using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 슬롯 간 규칙(밀어내기·기본 파트 숨김·HideMask 기여·상호작용)을 데이터로 정의한다. 슬롯이 늘어도 코드 분기를 고치지 않고 에셋만 고친다.
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Slot Rule Set", fileName = "SlotRuleSet")]
    public sealed class SlotRuleSet : ScriptableObject
    {
        [Serializable]
        public sealed class SlotRule
        {
            public SlotDefinition Slot;

            [Tooltip("이 슬롯 장착 시 함께 해제되는 슬롯. 대칭으로 해석된다(원피스→상의 이면 상의 장착 시 원피스도 해제).")]
            public List<SlotDefinition> Displaces = new();

            [Tooltip("이 슬롯이 점유되어 있는 동안 숨길 기본 신체 파트(AvatarRig.BasePart.Slot 기준).\n슬롯의 모든 아이템에 해당할 때만 여기에 적고, 아이템마다 다르면 DressItemDefinition 쪽에 적는다.")]
            public List<SlotDefinition> HidesBaseParts = new();

            [Tooltip("DressPiece.HideMask 를 바디 마스크 합성에 포함할지.")]
            public bool ContributesHideMask;
        }

        [SerializeField] private List<SlotRule> rules = new();
        [SerializeField] private List<SlotInteraction> interactions = new();

        public IReadOnlyList<SlotRule> Rules => rules;
        public IReadOnlyList<SlotInteraction> Interactions => interactions;

        /// <summary>규칙이 없으면 null (= 같은 슬롯만 교체되는 기본 동작).</summary>
        public SlotRule GetRule(SlotDefinition slot)
        {
            foreach (var rule in rules)
            {
                if (rule.Slot == slot) return rule;
            }
            return null;
        }

        internal void SetForTest(List<SlotRule> newRules, List<SlotInteraction> newInteractions = null)
        {
            rules = newRules ?? new List<SlotRule>();
            interactions = newInteractions ?? new List<SlotInteraction>();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            var seen = new HashSet<SlotDefinition>();
            foreach (var rule in rules)
            {
                if (rule.Slot != null && !seen.Add(rule.Slot))
                    Debug.LogWarning($"[SlotRuleSet] '{rule.Slot.name}' 규칙이 중복 정의되어 있습니다. 첫 번째만 사용됩니다.", this);
            }
        }
#endif
    }
}
