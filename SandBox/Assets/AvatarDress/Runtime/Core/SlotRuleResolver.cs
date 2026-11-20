using System.Collections.Generic;

namespace AvatarDress
{
    /// <summary>
    /// 순수 함수 모음. MonoBehaviour / 에셋 로딩과 무관하므로 EditMode 테스트가 가장 쉽다.
    /// </summary>
    public static class SlotRuleResolver
    {
        /// <summary>
        /// incoming 슬롯을 장착할 때 해제되어야 하는 occupied 슬롯들.
        /// - occupied 에 incoming 자체가 있으면 포함한다(같은 슬롯 교체).
        /// - rule(incoming).Displaces 에 있는 슬롯 포함.
        /// - 대칭: rule(o).Displaces 에 incoming 이 있는 o 도 포함.
        /// rules 가 null 이면 같은 슬롯만 고려한다.
        /// </summary>
        public static IReadOnlyCollection<SlotDefinition> GetDisplaced(
            SlotRuleSet rules, SlotDefinition incoming, IEnumerable<SlotDefinition> occupied)
        {
            var result = new HashSet<SlotDefinition>();
            foreach (var slot in occupied)
            {
                if (Conflicts(rules, incoming, slot)) result.Add(slot);
            }
            return result;
        }

        /// <summary>두 슬롯이 동시에 장착될 수 없는지(같은 슬롯 포함, 대칭).</summary>
        public static bool Conflicts(SlotRuleSet rules, SlotDefinition a, SlotDefinition b)
        {
            if (a == b) return true;
            if (rules == null) return false;
            return Displaces(rules.GetRule(a), b) || Displaces(rules.GetRule(b), a);
        }

        /// <summary>
        /// 현재 점유 슬롯 전체로부터 숨겨야 할 기본 파트 슬롯 집합을 계산한다.
        /// 장착/해제 때마다 증분으로 켜고 끄지 않고, 항상 전체 상태에서 다시 계산한다(선언적).
        /// </summary>
        public static IReadOnlyCollection<SlotDefinition> GetHiddenBaseParts(
            SlotRuleSet rules, IEnumerable<SlotDefinition> occupied)
        {
            var result = new HashSet<SlotDefinition>();
            if (rules == null) return result;

            foreach (var slot in occupied)
            {
                var rule = rules.GetRule(slot);
                if (rule?.HidesBaseParts == null) continue;
                foreach (var part in rule.HidesBaseParts)
                {
                    if (part != null) result.Add(part);
                }
            }
            return result;
        }

        /// <summary>
        /// 장착 아이템 전체로부터 숨길 기본 파트를 계산한다.
        /// 결과 = 점유 슬롯의 SlotRule.HidesBaseParts ∪ 각 아이템의 DressItemDefinition.HidesBaseParts.
        /// 같은 슬롯이라도 옷마다 가리는 부위가 다를 때(후디는 팔을 가리고 반팔 티는 안 가림) 아이템 쪽에 적는다.
        /// </summary>
        public static IReadOnlyCollection<SlotDefinition> GetHiddenBaseParts(
            SlotRuleSet rules, IEnumerable<DressItemDefinition> equippedItems)
        {
            var result = new HashSet<SlotDefinition>();
            foreach (var item in equippedItems)
            {
                if (item == null) continue;

                var rule = rules != null ? rules.GetRule(item.Slot) : null;
                AddAll(result, rule?.HidesBaseParts);
                AddAll(result, item.HidesBaseParts);
            }
            return result;
        }

        private static void AddAll(HashSet<SlotDefinition> result, IEnumerable<SlotDefinition> parts)
        {
            if (parts == null) return;
            foreach (var part in parts)
            {
                if (part != null) result.Add(part);
            }
        }

        private static bool Displaces(SlotRuleSet.SlotRule rule, SlotDefinition target)
            => rule?.Displaces != null && rule.Displaces.Contains(target);
    }
}
