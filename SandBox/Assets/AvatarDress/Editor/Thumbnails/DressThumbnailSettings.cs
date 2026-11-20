using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AvatarDress.Editor
{
    /// <summary>
    /// 썸네일 촬영 설정(에디터 전용). 단독으로 찍으면 알아보기 힘든 슬롯(눈·눈썹·입 등)을
    /// 아바타의 기본 파트(맨 머리 등) 위에 얹어 찍도록 지정한다. 규칙이 없는 슬롯은 아이템만 단독으로 찍는다.
    /// 프로젝트에 하나만 둔다. 없으면 모든 아이템을 단독으로 찍는다.
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Thumbnail Settings", fileName = "DressThumbnailSettings")]
    public sealed class DressThumbnailSettings : ScriptableObject
    {
        [Serializable]
        public sealed class StageRule
        {
            [Tooltip("이 슬롯의 아이템은 아바타 위에 얹어 찍는다.")]
            public SlotDefinition Slot;
            [Tooltip("함께 보여 줄 아바타 기본 파트(AvatarRig.BasePart.Slot). 화면은 이 파트들과 아이템이 꽉 차게 맞춘다.\n예: 눈 → Base_Head")]
            public List<SlotDefinition> ShowBaseParts = new();
        }

        [Tooltip("받침대로 쓸 아바타 프리팹(AvatarRig 필요).")]
        [SerializeField] private AvatarRig avatar;
        [SerializeField] private List<StageRule> rules = new();

        public AvatarRig Avatar => avatar;

        /// <summary>slot 을 아바타 위에 얹어 찍어야 하면 보여 줄 기본 파트 목록, 아니면 null.</summary>
        public IReadOnlyCollection<SlotDefinition> FindBaseParts(SlotDefinition slot)
        {
            if (avatar == null || slot == null) return null;
            foreach (var rule in rules)
            {
                if (rule != null && rule.Slot == slot) return rule.ShowBaseParts;
            }
            return null;
        }

        /// <summary>프로젝트의 설정 에셋. 없으면 null, 여러 개면 경고 후 첫 번째.</summary>
        public static DressThumbnailSettings Find()
        {
            var guids = AssetDatabase.FindAssets("t:" + nameof(DressThumbnailSettings));
            if (guids.Length == 0) return null;
            var path = AssetDatabase.GUIDToAssetPath(guids[0]);
            if (guids.Length > 1)
                Debug.LogWarning($"[Thumbnail] 썸네일 설정이 {guids.Length}개 있습니다. '{path}' 만 사용합니다.");
            return AssetDatabase.LoadAssetAtPath<DressThumbnailSettings>(path);
        }
    }
}
