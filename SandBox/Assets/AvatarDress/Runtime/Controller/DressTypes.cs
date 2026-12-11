using System.Collections.Generic;
using AssetLoader;
using UnityEngine;

namespace AvatarDress
{
    public enum EquipResult
    {
        /// <summary>장착 완료.</summary>
        Applied,
        /// <summary>이미 같은 아이템이 장착되어 있어 아무것도 하지 않음.</summary>
        AlreadyEquipped,
        /// <summary>로드 중 같은 슬롯/충돌 슬롯에 새 요청이 들어와 밀려남.</summary>
        Superseded,
        /// <summary>호출자 ct 취소, Unequip/UnequipAll, 컨트롤러 파괴로 취소됨.</summary>
        Cancelled,
        /// <summary>에셋 로드 실패 또는 프리팹에 DressPiece 없음.</summary>
        LoadFailed,
    }

    /// <summary>장착 완료된 아이템 1개.</summary>
    public sealed class EquippedItem
    {
        internal EquippedItem(DressItemDefinition definition, DressPiece piece, IAssetHandle<GameObject> handle)
        {
            Definition = definition;
            Piece = piece;
            Handle = handle;

            var channels = definition.ColorChannels;
            colors = new Color[Mathf.Min(channels.Count, DressColors.MaxChannels)];
            for (int i = 0; i < colors.Length; i++) colors[i] = channels[i] != null ? channels[i].DefaultColor : Color.white;
        }

        public DressItemDefinition Definition { get; }
        public DressPiece Piece { get; }
        public SlotDefinition Slot => Definition.Slot;

        internal IAssetHandle<GameObject> Handle { get; }
        internal readonly List<BindToken> BindTokens = new();

        /// <summary>아바타 본 아래로 옮겨 붙인 DressAttachment 오브젝트들. 해제 시 함께 파괴된다.</summary>
        public IReadOnlyList<GameObject> AttachedObjects => attached;
        internal readonly List<GameObject> attached = new();

        /// <summary>채널별 현재 색. 장착 시 정의의 기본색으로 시작한다. 바꾸려면 DressController.SetColor.</summary>
        public IReadOnlyList<Color> Colors => colors;
        internal readonly Color[] colors;

        /// <summary>메인 색 영역의 무늬. null 이면 무늬 없음. 바꾸려면 DressController.SetPattern.</summary>
        public DressPattern Pattern => pattern;
        public Color PatternColor => patternColor;
        internal DressPattern pattern;
        internal Color patternColor = DressPatterns.DefaultColor;

        /// <summary>색을 넣을 렌더러(스킨 메시 + 부착 메시). 부착 메시가 본 아래로 옮겨지기 전에 모은다.</summary>
        internal readonly List<Renderer> renderers = new();
    }

    /// <summary>SlotInteraction 이 읽는 장착 상태 뷰.</summary>
    public interface IDressState
    {
        bool TryGetEquipped(SlotDefinition slot, out EquippedItem item);
        IReadOnlyCollection<SlotDefinition> OccupiedSlots { get; }
    }
}
