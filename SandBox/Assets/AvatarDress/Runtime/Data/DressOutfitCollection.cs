using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 추천 코디 목록. 코디는 옷 슬롯(<see cref="OutfitSlots"/>)만 바꾸고 머리·얼굴·외형은 그대로 둔다.
    /// 코디 안의 프리셋에 appearance 가 있어도 쓰지 않는다.
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Outfit Collection", fileName = "DressOutfits")]
    public sealed class DressOutfitCollection : ScriptableObject
    {
        [Serializable]
        public sealed class Outfit
        {
            [Tooltip("카드에 보일 이름")]
            public string Name;
            [Tooltip("한 줄 설명(선택)")]
            public string Description;
            [Tooltip("입은 모습 사진(선택, 투명 배경 세로). Chibi 콘텐츠 생성이 찍어 넣는다")]
            public Texture2D Photo;
            public DressPreset Preset = new();
        }

        [Tooltip("코디가 다루는 슬롯. 코디를 입히면 이 슬롯들은 코디대로 바뀌고(코디에 없으면 벗김), 나머지 슬롯은 그대로 둔다.")]
        [SerializeField] private List<SlotDefinition> outfitSlots = new();

        [SerializeField] private List<Outfit> outfits = new();

        public IReadOnlyList<SlotDefinition> OutfitSlots => outfitSlots;
        public IReadOnlyList<Outfit> Outfits => outfits;

        internal void SetForTest(List<SlotDefinition> slots, List<Outfit> list)
        {
            outfitSlots = slots;
            outfits = list;
        }
    }

    /// <summary>"내 코디" 저장 칸. 어디에 저장할지는 게임이 정한다(데모: 파일).</summary>
    public interface IDressOutfitStore
    {
        /// <summary>저장 칸 수.</summary>
        int Capacity { get; }

        /// <summary>빈 칸이면 false.</summary>
        bool TryGet(int index, out string name, out DressPreset preset);

        /// <summary>저장에 실패하면 false(기존 내용은 그대로).</summary>
        bool Set(int index, string name, DressPreset preset);

        bool Clear(int index);
    }

    /// <summary>
    /// "내 코디" 칸의 입은 모습 사진(PNG). 저장소가 함께 구현하면 꾸미기 화면이 저장할 때 찍어 넣는다(선택).
    /// <see cref="IDressOutfitStore.Clear"/> 하면 사진도 지운다.
    /// </summary>
    public interface IDressOutfitPhotoStore
    {
        bool SetPhoto(int index, byte[] png);

        /// <summary>없으면 null.</summary>
        byte[] GetPhoto(int index);
    }

    /// <summary>코디 ↔ 지금 모습 사이의 변환.</summary>
    public static class DressOutfits
    {
        /// <summary>
        /// 지금 모습(current)에 코디를 덮은 프리셋. outfitSlots 의 아이템은 모두 코디 것으로 바꾸고(코디에 없으면 벗음),
        /// 그 밖의 슬롯(머리·얼굴 등)은 current 그대로 둔다. appearance 는 current 것을 복사한다.
        /// </summary>
        public static DressPreset Merge(DressPreset current, DressPreset outfit, IReadOnlyCollection<SlotDefinition> outfitSlots,
            DressCatalog catalog)
        {
            var result = new DressPreset();
            var slots = new HashSet<SlotDefinition>(outfitSlots ?? Array.Empty<SlotDefinition>());

            if (current != null)
            {
                foreach (var item in current.items)
                {
                    if (item == null) continue;
                    var def = catalog != null ? catalog.Find(item.itemId) : null;
                    // 카탈로그에 없는 아이템은 판단할 수 없어 그대로 둔다(적용할 때 경고가 난다).
                    if (def != null && slots.Contains(def.Slot)) continue;
                    result.items.Add(Copy(item));
                }
                result.appearance = current.appearance;
            }

            if (outfit != null)
            {
                foreach (var item in outfit.items)
                {
                    if (item == null) continue;
                    var def = catalog != null ? catalog.Find(item.itemId) : null;
                    if (def != null && !slots.Contains(def.Slot)) continue; // 코디가 다루지 않는 슬롯은 무시
                    result.items.Add(Copy(item));
                }
            }
            return result;
        }

        /// <summary>지금 모습에서 코디 슬롯의 아이템만 뽑는다("내 코디" 저장용). appearance 는 비운다.</summary>
        public static DressPreset Extract(DressPreset current, IReadOnlyCollection<SlotDefinition> outfitSlots, DressCatalog catalog)
        {
            var result = new DressPreset();
            if (current == null) return result;
            var slots = new HashSet<SlotDefinition>(outfitSlots ?? Array.Empty<SlotDefinition>());
            foreach (var item in current.items)
            {
                if (item == null) continue;
                var def = catalog != null ? catalog.Find(item.itemId) : null;
                if (def != null && slots.Contains(def.Slot)) result.items.Add(Copy(item));
            }
            return result;
        }

        private static DressPreset.Item Copy(DressPreset.Item item) => new()
        {
            itemId = item.itemId,
            colors = item.colors != null ? new List<string>(item.colors) : new List<string>(),
            pattern = item.pattern,
            patternColor = item.patternColor,
        };
    }
}
