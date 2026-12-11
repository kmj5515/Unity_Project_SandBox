using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AvatarDress.Editor.Chibi
{
    public static partial class ChibiContentGenerator
    {
        public const string ItemFolder = OutputRoot + "/Items";

        private enum ItemKind
        {
            /// <summary>스킨드 메시. 스켈레톤 복사본과 함께 저장하고 장착 시 아바타 본으로 리바인딩.</summary>
            Skinned,
            /// <summary>일반 메시. DressAttachment 로 아바타 본(DEF_Head)에 붙인다.</summary>
            Attached,
        }

        private readonly struct ItemSpec
        {
            public readonly ItemKind Kind;
            public readonly string Source;     // 원본 오브젝트 이름(앞뒤 공백 무시)
            public readonly string Category;   // 파일·ID 분류. 예: Top
            public readonly string Key;        // 파일·ID 이름. 예: Hoodie
            public readonly string Slot;       // 슬롯 에셋 이름
            public readonly string[] Hides;    // 입는 동안 숨길 기본 파트 슬롯
            public readonly bool Recolor;      // 색 마스크·전용 머티리얼을 만들어 색 변경을 허용할지

            public ItemSpec(ItemKind kind, string source, string category, string key, string slot, bool recolor, params string[] hides)
            {
                Kind = kind; Source = source; Category = category; Key = key; Slot = slot; Recolor = recolor; Hides = hides;
            }

            public string ItemId => $"chibi.{Category.ToLowerInvariant()}.{Key.ToLowerInvariant()}";
            public string PrefabPath => $"{ItemFolder}/{Category}/PFB_Chibi_{Category}_{Key}.prefab";
            public string DefinitionPath => $"{ItemFolder}/{Category}/Item_Chibi_{Category}_{Key}.asset";
            public string MaskPath => $"{ItemFolder}/{Category}/TEX_Chibi_{Category}_{Key}_Mask.png";
            public string MaterialPath => $"{ItemFolder}/{Category}/M_Chibi_{Category}_{Key}.mat";
        }

        private const bool Recolor = true, Fixed = false;

        /// <summary>
        /// 만들 아이템 목록. 숨김(Hides)·색 변경 여부는 여기서만 관리한다 — LocalContent 는 재생성되므로 인스펙터에서 고친 값은 사라진다.
        /// 얼굴(눈·눈썹·입)은 작은 텍셀 영역에 여러 색이 섞여 있어 자동 마스크가 불안정하므로 색 변경 없이 둔다.
        /// </summary>
        private static readonly ItemSpec[] ItemSpecs =
        {
            new(ItemKind.Skinned, "CHR_Chibi_Hairstyle_1", "Hair", "Hairstyle_1", "Slot_Hair", Recolor),
            new(ItemKind.Skinned, "CHR_Chibi_Hairstyle_2", "Hair", "Hairstyle_2", "Slot_Hair", Recolor),
            new(ItemKind.Skinned, "CHR_Chibi_Hoodie", "Top", "Hoodie", "Slot_Top", Recolor, "Base_Arm"),
            new(ItemKind.Skinned, "CHR_Chibi_Tshirt", "Top", "Tshirt", "Slot_Top", Recolor),
            new(ItemKind.Skinned, "CHR_Chibi_Shorts", "Bottom", "Shorts", "Slot_Bottom", Recolor),
            new(ItemKind.Skinned, "CHR_Chibi_Skirt", "Bottom", "Skirt", "Slot_Bottom", Recolor),
            new(ItemKind.Skinned, "CHR_Chibi_Shoes", "Shoes", "Shoes", "Slot_Shoes", Recolor),
            new(ItemKind.Skinned, "CHR_Chibi_Socks", "Socks", "Socks", "Slot_Socks", Recolor),
            new(ItemKind.Skinned, "CHR_Chibi_Eyes", "Eyes", "Default", "Slot_Eyes", Fixed),
            new(ItemKind.Skinned, "CHR_Chibi_Eyebrowns", "Eyebrows", "Default", "Slot_Eyebrows", Fixed),
            new(ItemKind.Skinned, "CHR_Chibi_Mouth", "Mouth", "Default", "Slot_Mouth", Fixed),
            new(ItemKind.Attached, "ACC_Chibi_Hat", "Hat", "Cap", "Slot_Hat", Recolor),
            new(ItemKind.Attached, "ACC_Chibi_Headphone", "Accessory", "Headphone", "Slot_Accessory", Recolor),
        };

        private const string AttachBone = "DEF_Head";

        /// <summary>메인 색 영역에 무늬를 넣을 수 있게 위치·법선 맵을 굽는 아이템.</summary>
        private static readonly HashSet<string> PatternItemIds = new()
        {
            "chibi.top.hoodie", "chibi.top.tshirt", "chibi.bottom.shorts", "chibi.bottom.skirt", "chibi.socks.socks", "chibi.hat.cap",
        };

        /// <summary>머리카락 기본색(짙은 갈색). 팩 원래색은 거의 검정이라 단조롭다. 원래색(마스크 기준)은 그대로 둔다.</summary>
        private static readonly Color HairDefaultColor = new Color32(0x4A, 0x32, 0x24, 0xFF);

        /// <summary>아이템 프리팹과 정의를 만들거나 덮어쓴다. 반환: 성공한 (itemId, 프리팹) 목록.</summary>
        public static List<(string ItemId, GameObject Prefab)> GenerateItems()
        {
            var created = new List<(string, GameObject)>();
            var slotNames = new List<string>();
            foreach (var spec in ItemSpecs)
            {
                slotNames.Add(spec.Slot);
                slotNames.AddRange(spec.Hides);
            }
            EnsureAccessorySlots();
            slotNames.AddRange(AccessorySlotNames());
            var slots = LoadSlots(slotNames);
            if (slots == null) return created;

            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                for (int i = 0; i < ItemSpecs.Length; i++)
                {
                    var spec = ItemSpecs[i];
                    EditorUtility.DisplayProgressBar(MenuTitle, $"아이템 생성 중: {spec.ItemId}", (float)i / ItemSpecs.Length);

                    var root = spec.Kind == ItemKind.Skinned ? BuildSkinned(scene, spec) : BuildAttached(scene, spec);
                    if (root == null) continue;

                    bool patterned = false;
                    var channels = spec.Recolor ? ApplyColorMask(root, spec, out patterned) : System.Array.Empty<DressColorChannel>();

                    var prefab = SavePrefab(root, spec.PrefabPath);
                    Object.DestroyImmediate(root);
                    if (prefab == null) continue;

                    var hides = new SlotDefinition[spec.Hides.Length];
                    for (int h = 0; h < hides.Length; h++) hides[h] = slots[spec.Hides[h]];
                    WriteDefinition(spec.DefinitionPath, spec.ItemId, slots[spec.Slot], prefab, hides, channels, patterned);
                    created.Add((spec.ItemId, prefab));
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                EditorSceneManager.ClosePreviewScene(scene);
            }

            GenerateAccessories(slots, created);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Chibi] 아이템 {created.Count}/{ItemSpecs.Length + AccessorySpecs.Length}개 생성: {ItemFolder}");
            return created;
        }

        /// <summary>루트 + 스켈레톤 복사본 + SMR 하나 + DressPiece.</summary>
        private static GameObject BuildSkinned(Scene scene, ItemSpec spec)
        {
            var root = InstantiateSource(scene);
            if (root == null) return null;

            var mesh = FindChild(root.transform, spec.Source);
            var smr = mesh != null ? mesh.GetComponent<SkinnedMeshRenderer>() : null;
            if (smr == null)
            {
                Debug.LogError($"[Chibi] '{spec.Source}' 스킨드 메시를 찾을 수 없어 {spec.ItemId} 를 건너뜁니다.");
                Object.DestroyImmediate(root);
                return null;
            }

            root.name = Path.GetFileNameWithoutExtension(spec.PrefabPath);
            mesh.name = spec.Source;
            mesh.SetParent(root.transform, true);
            mesh.gameObject.SetActive(true);

            // 아이템에는 애니메이터, 다른 메시, 마운트 액세서리가 필요 없다.
            var animator = root.GetComponent<Animator>();
            if (animator != null) Object.DestroyImmediate(animator);
            DestroyIfFound(root.transform, BodyRootName);
            DestroyIfFound(root.transform, WearableRootName);
            ClearMount(FindChild(root.transform, SkeletonRootName));

            var piece = root.AddComponent<DressPiece>();
            var so = new SerializedObject(piece);
            var list = so.FindProperty("renderers");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = smr;
            so.ApplyModifiedPropertiesWithoutUndo();
            return root;
        }

        /// <summary>루트(DressPiece) + 메시 자식(DressAttachment, DEF_Head 기준 로컬 포즈).</summary>
        private static GameObject BuildAttached(Scene scene, ItemSpec spec)
        {
            var source = InstantiateSource(scene);
            if (source == null) return null;
            try
            {
                var head = FindChild(source.transform, AttachBone);
                var mesh = head != null ? FindChild(head, spec.Source) : null;
                if (mesh == null)
                {
                    Debug.LogError($"[Chibi] '{AttachBone}' 아래에서 '{spec.Source}' 를 찾을 수 없어 {spec.ItemId} 를 건너뜁니다.");
                    return null;
                }

                // 본 기준 포즈 = 본 → 메시 사이 계층(Head_mount 등)의 로컬 변환을 모두 합친 값.
                var pose = Matrix4x4.identity;
                for (var t = mesh; t != head; t = t.parent) pose = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * pose;

                var root = new GameObject(Path.GetFileNameWithoutExtension(spec.PrefabPath));
                SceneManager.MoveGameObjectToScene(root, scene);

                mesh.SetParent(root.transform, false);
                mesh.localPosition = pose.GetPosition();
                mesh.localRotation = pose.rotation;
                mesh.localScale = pose.lossyScale;
                mesh.gameObject.SetActive(true);

                var attachment = mesh.gameObject.AddComponent<DressAttachment>();
                var aso = new SerializedObject(attachment);
                aso.FindProperty("boneName").stringValue = AttachBone;
                aso.ApplyModifiedPropertiesWithoutUndo();

                var piece = root.AddComponent<DressPiece>();
                var pso = new SerializedObject(piece);
                var list = pso.FindProperty("attachments");
                list.arraySize = 1;
                list.GetArrayElementAtIndex(0).objectReferenceValue = attachment;
                pso.ApplyModifiedPropertiesWithoutUndo();
                return root;
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        /// <summary>
        /// 아이템 렌더러에 색 마스크·전용 머티리얼을 만들어 끼운다. 반환: 정의에 쓸 색 채널(실패하면 빈 배열 → 원본 머티리얼 유지).
        /// </summary>
        private static DressColorChannel[] ApplyColorMask(GameObject root, ItemSpec spec, out bool patterned)
        {
            patterned = false;
            var renderer = root.GetComponentInChildren<Renderer>(true);
            if (renderer == null) return System.Array.Empty<DressColorChannel>();

            EnsureFolder(Path.GetDirectoryName(spec.MaterialPath).Replace('\\', '/'));
            var result = DressColorMaskBuilder.Build(renderer, spec.MaskPath, spec.MaterialPath);
            if (result.Material == null || result.Channels.Length == 0) return System.Array.Empty<DressColorChannel>();

            renderer.sharedMaterial = result.Material;
            if (spec.Category == "Hair") result.Channels[0].DefaultColor = HairDefaultColor;

            if (PatternItemIds.Contains(spec.ItemId))
            {
                var mask = result.Material.GetTexture("_DressMask");
                int size = mask != null ? mask.width : 512;
                string folder = Path.GetDirectoryName(spec.MaterialPath).Replace('\\', '/');
                string stem = $"TEX_Chibi_{spec.Category}_{spec.Key}";
                patterned = DressPatternMapBuilder.Build(renderer, root.transform, result.Material, size,
                    $"{folder}/{stem}_PatternPos.asset", $"{folder}/{stem}_PatternNormal.asset");
            }
            return result.Channels;
        }

        /// <summary>아이템 정의를 만들거나 기존 에셋을 덮어쓴다(GUID 유지).</summary>
        private static void WriteDefinition(string path, string itemId, SlotDefinition slot, GameObject prefab,
            SlotDefinition[] hidesBaseParts, DressColorChannel[] channels, bool patterned, params string[] tags)
        {
            var def = AssetDatabase.LoadAssetAtPath<DressItemDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<DressItemDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }

            var so = new SerializedObject(def);
            so.FindProperty("itemId").stringValue = itemId;
            so.FindProperty("slot").objectReferenceValue = slot;
            so.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab));
            so.FindProperty("loadPriority").intValue = 0;
            so.FindProperty("supportsPattern").boolValue = patterned;
            var tagList = so.FindProperty("tags");
            tagList.arraySize = tags.Length;
            for (int i = 0; i < tags.Length; i++) tagList.GetArrayElementAtIndex(i).stringValue = tags[i];
            var hides = so.FindProperty("hidesBaseParts");
            hides.arraySize = hidesBaseParts.Length;
            for (int i = 0; i < hidesBaseParts.Length; i++) hides.GetArrayElementAtIndex(i).objectReferenceValue = hidesBaseParts[i];
            var colorList = so.FindProperty("colorChannels");
            colorList.arraySize = channels.Length;
            for (int i = 0; i < channels.Length; i++)
            {
                var element = colorList.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("Name").stringValue = channels[i].Name;
                element.FindPropertyRelative("DefaultColor").colorValue = channels[i].DefaultColor;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
        }
    }
}
