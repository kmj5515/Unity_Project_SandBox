using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 스킨 메시가 아닌 일반 메시(모자, 헤드폰 등)를 아바타 본에 붙이는 표시.
    /// 장착 시 이 오브젝트가 아바타의 boneName 본 아래로 옮겨지고, 이 Transform 의 로컬 위치/회전/스케일이
    /// 그대로 "본 기준 위치"가 된다. 위치를 고치려면 이 오브젝트의 Transform 값만 고치면 된다.
    /// 해제 시 함께 파괴된다. 아바타에 해당 본이 없으면 장착이 실패(LoadFailed)한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DressAttachment : MonoBehaviour
    {
        [SerializeField, Tooltip("붙일 아바타 본 이름. 예: DEF_Head")]
        private string boneName = "DEF_Head";

        public string BoneName => boneName;

        internal void SetBoneForTest(string name) => boneName = name;
    }
}
