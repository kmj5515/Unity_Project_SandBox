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

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;

        public override string ToString() => DisplayName;
    }
}
