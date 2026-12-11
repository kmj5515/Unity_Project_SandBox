using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AvatarDress.Editor.Chibi
{
    /// <summary>추천 코디(DressOutfitCollection). 생성기가 매번 덮어쓴다 — 고치려면 아래 목록을 고친다.</summary>
    public static partial class ChibiContentGenerator
    {
        public const string OutfitsPath = DemoFolder + "/DressOutfits_Chibi.asset";

        /// <summary>코디가 다루는 슬롯. 머리·얼굴은 빠진다.</summary>
        private static readonly string[] OutfitSlotNames =
        {
            "Slot_Top", "Slot_Bottom", "Slot_Shoes", "Slot_Socks", "Slot_Hat", "Slot_Accessory", GlassesSlotName,
        };

        private readonly struct OutfitPiece
        {
            public readonly string ItemId, Pattern, PatternColor;
            public readonly string[] Colors;

            public OutfitPiece(string itemId, string color = null, string pattern = null, string patternColor = null)
            {
                ItemId = itemId;
                Colors = color != null ? new[] { color } : System.Array.Empty<string>();
                Pattern = pattern;
                PatternColor = patternColor;
            }
        }

        private static readonly (string Name, string Description, OutfitPiece[] Pieces)[] OutfitSpecs =
        {
            ("봄 소풍", "작은 꽃무늬 티셔츠에 꽃 화관", new OutfitPiece[]
            {
                new("chibi.top.tshirt", "#FFF1C9", "flower_small", "#EF8FB8"),
                new("chibi.bottom.skirt", "#8FC9E8"),
                new("chibi.shoes.shoes", "#F4F4F4"),
                new("chibi.socks.socks", "#F4F4F4"),
                new("chibi.hat.flowercrown"),
            }),
            ("마법 학교", "남색 후드에 줄무늬 양말, 마법사 모자", new OutfitPiece[]
            {
                new("chibi.top.hoodie", "#2B3F7A"),
                new("chibi.bottom.skirt", "#2A2A2E"),
                new("chibi.shoes.shoes", "#2A2A2E"),
                new("chibi.socks.socks", "#8E62C9", "stripe_thin", "#F4F4F4"),
                new("chibi.hat.witchhat"),
            }),
            ("고양이 카페", "물방울 후드와 고양이 귀", new OutfitPiece[]
            {
                new("chibi.top.hoodie", "#F4F4F4", "dot_small", "#2A2A2E"),
                new("chibi.bottom.shorts", "#2A2A2E"),
                new("chibi.shoes.shoes", "#2A2A2E"),
                new("chibi.socks.socks", "#F4F4F4"),
                new("chibi.hat.catears"),
            }),
            ("파리 산책", "굵은 줄무늬 티셔츠, 빨간 치마, 베레모", new OutfitPiece[]
            {
                new("chibi.top.tshirt", "#F4F4F4", "stripe_wide", "#2B3F7A"),
                new("chibi.bottom.skirt", "#D94141"),
                new("chibi.shoes.shoes", "#2A2A2E"),
                new("chibi.hat.beret"),
                new("chibi.glasses.round"),
            }),
            ("하트 데이트", "하트무늬 분홍 티셔츠에 리본", new OutfitPiece[]
            {
                new("chibi.top.tshirt", "#FFD3E2", "heart", "#D94141"),
                new("chibi.bottom.skirt", "#F4F4F4"),
                new("chibi.shoes.shoes", "#D94141"),
                new("chibi.socks.socks", "#F4F4F4"),
                new("chibi.hat.ribbon"),
            }),
            ("체크 소녀", "큰 체크 치마와 빨간 리본", new OutfitPiece[]
            {
                new("chibi.top.tshirt", "#F4F4F4"),
                new("chibi.bottom.skirt", "#D94141", "gingham_big", "#F4F4F4"),
                new("chibi.shoes.shoes", "#6B4A2E"),
                new("chibi.socks.socks", "#F4F4F4"),
                new("chibi.hat.ribbon"),
            }),
            ("운동하는 날", "하늘색 후드와 흰 모자", new OutfitPiece[]
            {
                new("chibi.top.hoodie", "#5AA9E6"),
                new("chibi.bottom.shorts", "#2A2A2E", "stripe_diagonal", "#5AA9E6"),
                new("chibi.shoes.shoes", "#F4F4F4"),
                new("chibi.socks.socks", "#F4F4F4"),
                new("chibi.hat.cap", "#F4F4F4"),
            }),
            ("도서관", "격자무늬 후드에 동그란 안경", new OutfitPiece[]
            {
                new("chibi.top.hoodie", "#E3CDA4", "grid", "#6B4A2E"),
                new("chibi.bottom.shorts", "#6B4A2E"),
                new("chibi.shoes.shoes", "#6B4A2E"),
                new("chibi.socks.socks", "#E3CDA4"),
                new("chibi.glasses.round"),
            }),
        };

        /// <summary>추천 코디 에셋을 만들거나 덮어쓴다. 카탈로그에 없는 아이템·모르는 무늬는 경고 후 뺀다.</summary>
        private static DressOutfitCollection GenerateOutfits(Dictionary<string, DressItemDefinition> definitions,
            GameObject avatarPrefab, DressCatalog catalog)
        {
            var collection = WriteOutfits(definitions);
            BakeOutfitPhotos(collection, avatarPrefab, catalog, definitions);
            return collection;
        }

        public const string OutfitPhotoFolder = DemoFolder + "/OutfitPhotos";
        private const int OutfitPhotoWidth = 192;
        private const int OutfitPhotoHeight = 256;

        /// <summary>
        /// 추천 코디마다 입은 모습 사진을 찍어 Photo 에 넣는다. 기본 모습(머리·얼굴 = 기본 장착 구성) 위에 코디를 덮어 입힌다.
        /// 한 벌이 실패해도 나머지는 찍는다(그 카드는 사진 없이 보인다).
        /// </summary>
        private static void BakeOutfitPhotos(DressOutfitCollection collection, GameObject avatarPrefab, DressCatalog catalog,
            Dictionary<string, DressItemDefinition> definitions)
        {
            if (collection == null || avatarPrefab == null || catalog == null) return;
            var rules = AssetDatabase.LoadAssetAtPath<SlotRuleSet>(SlotRulesPath);
            var basePreset = new DressPreset();
            foreach (var id in DefaultLoadoutIds)
            {
                if (definitions.ContainsKey(id)) basePreset.items.Add(new DressPreset.Item { itemId = id });
            }

            EnsureFolder(OutfitPhotoFolder);
            var pose = FindPoseClip();
            if (pose == null) Debug.Log($"[Chibi] 서 있는 자세 클립 '{PoseClipFile}' 이 없어 코디 사진을 T 자세로 찍습니다.");
            var so = new SerializedObject(collection);
            var list = so.FindProperty("outfits");
            int baked = 0;
            for (int i = 0; i < collection.Outfits.Count; i++)
            {
                var outfit = collection.Outfits[i];
                var merged = DressOutfits.Merge(basePreset, outfit.Preset, collection.OutfitSlots, catalog);
                var texture = DressOutfitPhotoRenderer.Render(avatarPrefab, merged, catalog, rules, OutfitPhotoWidth, OutfitPhotoHeight, pose);
                if (texture == null)
                {
                    Debug.LogWarning($"[Chibi] 추천 코디 '{outfit.Name}' 사진을 찍지 못했습니다.");
                    continue;
                }

                string path = $"{OutfitPhotoFolder}/OutfitPhoto_{i}.png";
                System.IO.File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                if (AssetImporter.GetAtPath(path) is TextureImporter importer)
                {
                    importer.textureType = TextureImporterType.Default;
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
                list.GetArrayElementAtIndex(i).FindPropertyRelative("Photo").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                baked++;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(collection);
            Debug.Log($"[Chibi] 추천 코디 사진 {baked}/{collection.Outfits.Count}장");
        }

        /// <summary>마을 데모 걷기 애니메이션과 같은 Starter Assets 의 서 있기 클립. 없으면 null(T 자세).</summary>
        private const string PoseClipFile = "Stand--Idle";

        private static AnimationClip FindPoseClip()
        {
            foreach (var guid in AssetDatabase.FindAssets(PoseClipFile))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileName(path) != PoseClipFile + ".anim.fbx") continue;
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
                }
            }
            return null;
        }

        private static DressOutfitCollection WriteOutfits(Dictionary<string, DressItemDefinition> definitions)
        {
            var collection = LoadOrCreate<DressOutfitCollection>(OutfitsPath, out _);
            var so = new SerializedObject(collection);

            var slots = LoadSlots(OutfitSlotNames) ?? new Dictionary<string, SlotDefinition>();
            var slotList = so.FindProperty("outfitSlots");
            slotList.arraySize = 0;
            foreach (var name in OutfitSlotNames)
            {
                if (!slots.TryGetValue(name, out var slot)) continue;
                slotList.arraySize++;
                slotList.GetArrayElementAtIndex(slotList.arraySize - 1).objectReferenceValue = slot;
            }

            var outfits = so.FindProperty("outfits");
            outfits.arraySize = OutfitSpecs.Length;
            for (int o = 0; o < OutfitSpecs.Length; o++)
            {
                var (name, description, pieces) = OutfitSpecs[o];
                var element = outfits.GetArrayElementAtIndex(o);
                element.FindPropertyRelative("Name").stringValue = name;
                element.FindPropertyRelative("Description").stringValue = description;
                element.FindPropertyRelative("Photo").objectReferenceValue = null; // 사진은 BakeOutfitPhotos 가 다시 넣는다
                var preset = element.FindPropertyRelative("Preset");
                preset.FindPropertyRelative("version").intValue = DressPreset.CurrentVersion;
                var items = preset.FindPropertyRelative("items");
                items.arraySize = 0;
                foreach (var piece in pieces)
                {
                    if (!definitions.ContainsKey(piece.ItemId))
                    {
                        Debug.LogWarning($"[Chibi] 추천 코디 '{name}': 아이템 '{piece.ItemId}' 이 없어 뺍니다.");
                        continue;
                    }
                    if (piece.Pattern != null && DressPatterns.Find(piece.Pattern) == null)
                        Debug.LogWarning($"[Chibi] 추천 코디 '{name}': 모르는 무늬 '{piece.Pattern}'.");

                    items.arraySize++;
                    var item = items.GetArrayElementAtIndex(items.arraySize - 1);
                    item.FindPropertyRelative("itemId").stringValue = piece.ItemId;
                    var colors = item.FindPropertyRelative("colors");
                    colors.arraySize = piece.Colors.Length;
                    for (int c = 0; c < piece.Colors.Length; c++) colors.GetArrayElementAtIndex(c).stringValue = piece.Colors[c];
                    item.FindPropertyRelative("pattern").stringValue = piece.Pattern ?? "";
                    item.FindPropertyRelative("patternColor").stringValue = piece.PatternColor ?? "";
                }
                var appearance = preset.FindPropertyRelative("appearance");
                appearance.FindPropertyRelative("colors").arraySize = 0;
                appearance.FindPropertyRelative("scales").arraySize = 0;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(collection);
            return collection;
        }

        /// <summary>썸네일 규칙에 slot → 기본 파트 규칙이 없으면 붙인다.</summary>
        private static void EnsureStageRule(SerializedProperty rules, string slotName, string basePartName)
        {
            var found = LoadSlots(new[] { slotName, basePartName });
            if (found == null) return;
            var slot = found[slotName];
            for (int i = 0; i < rules.arraySize; i++)
            {
                if (rules.GetArrayElementAtIndex(i).FindPropertyRelative("Slot").objectReferenceValue == slot) return;
            }
            rules.arraySize++;
            var rule = rules.GetArrayElementAtIndex(rules.arraySize - 1);
            rule.FindPropertyRelative("Slot").objectReferenceValue = slot;
            var parts = rule.FindPropertyRelative("ShowBaseParts");
            parts.arraySize = 1;
            parts.GetArrayElementAtIndex(0).objectReferenceValue = found[basePartName];
        }
    }
}
