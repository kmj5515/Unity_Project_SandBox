using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 아이템 프리팹 루트에 붙는 컴포넌트. 데이터만 들고 있고 로직은 없다.
    /// 아이템별 특수 동작(파티클, 애니메이션 오버라이드 등)은 같은 GameObject 에 IDressExtension 구현 컴포넌트로 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DressPiece : MonoBehaviour
    {
        [SerializeField] private SkinnedMeshRenderer[] renderers = new SkinnedMeshRenderer[0];
        [SerializeField, Tooltip("본에 붙일 일반 메시(모자 등). 컴포넌트 Reset 시 자식에서 자동으로 모은다.")]
        private DressAttachment[] attachments = new DressAttachment[0];
        [SerializeField] private Texture2D hideMask;

        public IReadOnlyList<SkinnedMeshRenderer> Renderers => renderers;
        public IReadOnlyList<DressAttachment> Attachments => attachments ?? System.Array.Empty<DressAttachment>();
        public Texture2D HideMask => hideMask;

        public void GetExtensions(List<IDressExtension> results) => GetComponents(results);

#if UNITY_EDITOR
        private void Reset()
        {
            renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            attachments = GetComponentsInChildren<DressAttachment>(true);
        }
#endif

        internal void ConfigureForTest(SkinnedMeshRenderer[] newRenderers, Texture2D mask = null)
        {
            renderers = newRenderers;
            hideMask = mask;
        }

        internal void SetAttachmentsForTest(params DressAttachment[] newAttachments) => attachments = newAttachments;
    }
}
