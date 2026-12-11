using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 랜덤 코디 규칙. 슬롯마다 채울 확률(1 = 항상, 0.5 = 반반)과 색·체형을 섞을지 정한다.
    /// 목록에 없는 슬롯은 건드리지 않는다(= 프리셋에 안 들어가므로 적용 시 벗겨진다).
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Random Rules", fileName = "DressRandomRules")]
    public sealed class DressRandomRules : ScriptableObject
    {
        [Serializable]
        public sealed class SlotChance
        {
            public SlotDefinition Slot;
            [Tooltip("이 슬롯에 아이템을 넣을 확률. 1 이면 항상")]
            [Range(0f, 1f)] public float Chance = 1f;
        }

        [SerializeField] private List<SlotChance> slots = new();

        [Tooltip("켜면 색 채널마다 팔레트에서 무작위 색. 끄면 아이템 기본색")]
        [SerializeField] private bool randomItemColors;

        [Tooltip("무늬를 넣을 수 있는 아이템에 무늬를 넣을 확률. 무늬 색은 팔레트에서 고른다")]
        [Range(0f, 1f)] [SerializeField] private float patternChance;

        [Tooltip("랜덤 캐릭터의 체형 값(0~1) 범위. 양 끝은 과해 보일 수 있어 안쪽만 쓴다")]
        [SerializeField] private Vector2 scaleRange = new(0.2f, 0.8f);

        public IReadOnlyList<SlotChance> Slots => slots;
        public bool RandomItemColors => randomItemColors;
        public Vector2 ScaleRange => scaleRange;
        public float PatternChance => patternChance;

        internal void SetForTest(List<SlotChance> newSlots, bool randomColors, Vector2 range)
        {
            slots = newSlots ?? new List<SlotChance>();
            randomItemColors = randomColors;
            scaleRange = range;
        }

        internal void SetPatternChanceForTest(float chance) => patternChance = chance;
    }
}
