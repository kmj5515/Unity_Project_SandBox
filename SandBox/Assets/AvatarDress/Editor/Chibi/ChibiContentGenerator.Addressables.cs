using System.Collections.Generic;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace AvatarDress.Editor.Chibi
{
    public static partial class ChibiContentGenerator
    {
        /// <summary>
        /// 외부 에셋 전용 그룹. 그룹·스키마 파일은 .gitignore 대상이라 커밋되는 Addressables 설정에 섞이지 않는다.
        /// 이름 규칙(LocalContent_*)을 바꾸면 .gitignore 도 같이 바꿀 것.
        /// </summary>
        public const string GroupName = "LocalContent_Chibi";

        /// <summary>아이템 프리팹을 전용 그룹에 주소 = itemId 로 등록한다. 반환: 등록 수.</summary>
        public static int RegisterAddressables(List<(string ItemId, GameObject Prefab)> items)
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            if (settings == null)
            {
                Debug.LogError("[Chibi] Addressables 설정을 만들 수 없습니다.");
                return 0;
            }

            RemoveMissingGroups(settings);

            var group = settings.FindGroup(GroupName)
                        ?? settings.CreateGroup(GroupName, false, false, true, null,
                            typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));

            var keep = new HashSet<string>();
            foreach (var (itemId, prefab) in items)
            {
                var guid = UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(prefab));
                var entry = settings.CreateOrMoveEntry(guid, group, false, false);
                entry.address = itemId;
                keep.Add(guid);
            }

            // 목록에서 빠진 예전 아이템은 그룹에서도 뺀다.
            var stale = new List<AddressableAssetEntry>();
            foreach (var entry in group.entries)
            {
                if (!keep.Contains(entry.guid)) stale.Add(entry);
            }
            foreach (var entry in stale) group.RemoveAssetEntry(entry, false);

            settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
            UnityEditor.AssetDatabase.SaveAssets();
            Debug.Log($"[Chibi] Addressables 그룹 '{GroupName}' 에 {keep.Count}개 등록");
            return keep.Count;
        }

        /// <summary>
        /// 다른 PC에서 받은 설정에는 커밋되지 않은 그룹(LocalContent_*)이 빈 참조로 남는다. 실행할 때마다 정리한다.
        /// </summary>
        private static void RemoveMissingGroups(AddressableAssetSettings settings)
        {
            int removed = settings.groups.RemoveAll(g => g == null);
            if (removed > 0)
            {
                settings.SetDirty(AddressableAssetSettings.ModificationEvent.GroupRemoved, null, true, true);
                Debug.Log($"[Chibi] Addressables 설정에서 없는 그룹 참조 {removed}개 정리");
            }
        }
    }
}
