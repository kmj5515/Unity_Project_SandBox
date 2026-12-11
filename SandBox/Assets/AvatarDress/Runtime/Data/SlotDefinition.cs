using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 장착 슬롯(상의, 하의, 원피스, 모자 ...). enum 대신 에셋으로 두어
    /// 슬롯 추가 시 코드 수정이 필요 없고, 32비트 플래그 한계도 없다.
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Slot", fileName = "Slot_")]
    public sealed class SlotDefinition : ScriptableObject
    {
        [SerializeField] private string displayName;

        [Tooltip("비울 수 없는 슬롯(머리카락·눈 등). 기본 몸이 그 자리를 비워 두므로 벗기면 구멍이 보인다.\n" +
                 "꾸미기 화면에 '없음' 칸이 없고, 프리셋에 빠져 있어도 지금 것을 벗기지 않는다.")]
        [SerializeField] private bool required;

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;

        public bool Required => required;

        internal void SetRequiredForTest(bool value) => required = value;

        public override string ToString() => DisplayName;
    }
}
