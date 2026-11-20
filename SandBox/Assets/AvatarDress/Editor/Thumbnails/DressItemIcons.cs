using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace AvatarDress.Editor
{
    /// <summary>
    /// 아이템 정의의 썸네일(PNG, Sprite)을 만들고 정의의 icon 에 연결한 뒤 Addressables 에 {itemId}.icon 으로 등록한다.
    /// 촬영 방식: DressThumbnailSettings 에 규칙이 있는 슬롯은 아바타 기본 파트 위에서, 나머지는 단독으로 찍는다.
    /// PNG 위치: 이미 연결된 아이콘이 있으면 그 파일을 덮어쓰고(GUID 유지), 없으면 정의 옆에 Icon_*.png 로 만든다.
    /// </summary>
    public static class DressItemIcons
    {
        public const int Size = 256;
        public const string AddressSuffix = ".icon";

        private const string MenuPath = "Assets/AvatarDress/썸네일 다시 만들기";

        [MenuItem(MenuPath, priority = 1100)]
        private static void RegenerateSelected()
        {
            var defs = Selection.GetFiltered<DressItemDefinition>(SelectionMode.Assets);
            int done = Generate(defs);
            Debug.Log($"[Thumbnail] 썸네일 {done}/{defs.Length}개 갱신");
            if (done < defs.Length)
                EditorUtility.DisplayDialog("썸네일 다시 만들기", $"{defs.Length}개 중 {done}개만 갱신했습니다. Console 의 [Thumbnail] 로그를 확인하세요.", "확인");
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateRegenerateSelected() =>
            Selection.GetFiltered<DressItemDefinition>(SelectionMode.Assets).Length > 0;

        /// <summary>정의마다 썸네일을 만든다. 반환: 성공 수.</summary>
        public static int Generate(IReadOnlyList<DressItemDefinition> definitions)
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null) Debug.LogWarning("[Thumbnail] Addressables 설정이 없어 아이콘을 등록하지 않습니다.");

            // 얼굴 파트처럼 단독으로는 알아보기 힘든 슬롯은 설정에 따라 맨 머리 위에서 찍는다.
            var stage = DressThumbnailSettings.Find();

            int done = 0;
            try
            {
                for (int i = 0; i < definitions.Count; i++)
                {
                    var def = definitions[i];
                    if (def == null) continue;
                    EditorUtility.DisplayProgressBar("썸네일 생성", def.name, (float)i / definitions.Count);
                    if (GenerateOne(def, settings, stage)) done++;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (settings != null) settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
            AssetDatabase.SaveAssets();
            return done;
        }

        private static bool GenerateOne(DressItemDefinition def, AddressableAssetSettings settings, DressThumbnailSettings stage)
        {
            var so = new SerializedObject(def);
            var prefabGuid = so.FindProperty("prefab.m_AssetGUID").stringValue;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(prefabGuid));
            if (prefab == null)
            {
                Debug.LogWarning($"[Thumbnail] '{def.name}' 에 프리팹이 연결되지 않아 건너뜁니다.", def);
                return false;
            }

            var baseParts = stage != null ? stage.FindBaseParts(def.Slot) : null;
            var texture = baseParts != null
                ? DressThumbnailRenderer.Render(prefab, Size, stage.Avatar, baseParts)
                : DressThumbnailRenderer.Render(prefab, Size);
            if (texture == null) return false;

            var iconProp = so.FindProperty("icon");
            var path = IconPath(def, iconProp.FindPropertyRelative("m_AssetGUID").stringValue);
            try
            {
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            ConfigureImporter(path);

            var iconGuid = AssetDatabase.AssetPathToGUID(path);
            iconProp.FindPropertyRelative("m_AssetGUID").stringValue = iconGuid;
            iconProp.FindPropertyRelative("m_SubObjectName").stringValue = string.Empty;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);

            if (settings != null) Register(settings, def, prefabGuid, iconGuid);
            return true;
        }

        private static string IconPath(DressItemDefinition def, string existingGuid)
        {
            var existing = string.IsNullOrEmpty(existingGuid) ? null : AssetDatabase.GUIDToAssetPath(existingGuid);
            if (!string.IsNullOrEmpty(existing) && existing.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) return existing;

            var defPath = AssetDatabase.GetAssetPath(def);
            var folder = Path.GetDirectoryName(defPath).Replace('\\', '/');
            var name = Path.GetFileNameWithoutExtension(defPath);
            name = name.StartsWith("Item_") ? "Icon_" + name.Substring("Item_".Length) : name + "_Icon";
            return $"{folder}/{name}.png";
        }

        private static void ConfigureImporter(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = Size;
            importer.SaveAndReimport();
        }

        /// <summary>프리팹과 같은 그룹에 넣는다. 프리팹이 Addressables 에 없으면 기본 그룹.</summary>
        private static void Register(AddressableAssetSettings settings, DressItemDefinition def, string prefabGuid, string iconGuid)
        {
            var group = settings.FindAssetEntry(prefabGuid)?.parentGroup;
            if (group == null)
            {
                group = settings.DefaultGroup;
                Debug.LogWarning($"[Thumbnail] '{def.name}' 프리팹이 Addressables 에 없어 아이콘을 기본 그룹 '{group.Name}' 에 등록합니다.", def);
            }
            var entry = settings.CreateOrMoveEntry(iconGuid, group, false, false);
            entry.address = def.ItemId + AddressSuffix;
        }
    }
}
