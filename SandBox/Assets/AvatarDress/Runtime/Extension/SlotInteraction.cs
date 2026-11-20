using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 슬롯 간 상호작용 규칙. 장착 상태가 바뀔 때마다 전체 상태를 보고 결과를 다시 적용한다(멱등이어야 함).
    /// 예: 모자를 쓰면 머리 모양을 바꾸는 규칙. 이런 분기를 코드에 박지 않고 에셋으로 만들어 SlotRuleSet 에 건다.
    /// </summary>
    public abstract class SlotInteraction : ScriptableObject
    {
        public abstract void Evaluate(IDressState state);
    }
}
