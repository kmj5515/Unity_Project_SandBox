using System.Collections.Generic;
using System.IO;
using System.Linq;
using AvatarDress.Demo;
using AvatarDress.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace AvatarDress.Editor.Chibi
{
    public static partial class ChibiContentGenerator
    {
        public const string DemoFolder = OutputRoot + "/Demo";
        public const string CatalogPath = DemoFolder + "/DressCatalog_Chibi.asset";
        public const string DemoSettingsPath = DemoFolder + "/DressDemoSettings_Chibi.asset";
        public const string DemoScenePath = DemoFolder + "/DressDemo_Chibi.unity";

        public const string ThumbnailSettingsPath = OutputRoot + "/DressThumbnailSettings_Chibi.asset";

        /// <summary>단독으로 찍으면 허공에 뜬 조각처럼 보여 맨 머리 위에서 찍는 슬롯.</summary>
        private static readonly string[] FaceSlotNames = { "Slot_Eyes", "Slot_Eyebrows", "Slot_Mouth" };
        private const string HeadBasePartSlot = "Base_Head";

        private const string SlotRulesPath = "Assets/AvatarDress/Content/SlotRuleSet.asset";
        private const string TabLayoutPath = "Assets/AvatarDress/Content/DressTabLayout.asset";

        public const string ScreenUxmlPath = "Assets/AvatarDress/UI/DressCustomizeScreen.uxml";
        public const string ScreenThemePath = "Assets/AvatarDress/UI/DressRuntimeTheme.tss";
        public const string PanelSettingsPath = "Assets/AvatarDress/UI/DressPanelSettings.asset";

        /// <summary>데모 설정을 처음 만들 때만 쓰는 기본 장착 구성. 이후엔 에셋에서 고친 값을 유지한다.</summary>
        private static readonly string[] DefaultLoadoutIds =
        {
            "chibi.hair.hairstyle_1", "chibi.top.tshirt", "chibi.bottom.shorts", "chibi.shoes.shoes",
            "chibi.socks.socks", "chibi.eyes.default", "chibi.eyebrows.default", "chibi.mouth.default",
        };

        /// <summary>
        /// 카탈로그(매번 덮어씀), 데모 설정(기본 장착 구성은 처음에만), 데모 씬(없을 때만)을 만든다.
        /// 반환: 씬을 새로 만들었으면 true.
        /// </summary>
        public static bool GenerateDemo(GameObject avatarPrefab)
        {
            EnsureFolder(DemoFolder);

            var ordered = LoadDefinitions();
            var definitions = new Dictionary<string, DressItemDefinition>();
            foreach (var def in ordered) definitions[def.ItemId] = def;

            var catalog = LoadOrCreate<DressCatalog>(CatalogPath, out _);
            var cso = new SerializedObject(catalog);
            SetObjectList(cso.FindProperty("items"), ordered);
            cso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);

            var settings = LoadOrCreate<DressDemoSettings>(DemoSettingsPath, out bool settingsCreated);
            var sso = new SerializedObject(settings);
            sso.FindProperty("catalog").objectReferenceValue = catalog;
            sso.FindProperty("slotRules").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SlotRuleSet>(SlotRulesPath);
            sso.FindProperty("tabLayout").objectReferenceValue = AssetDatabase.LoadAssetAtPath<DressTabLayout>(TabLayoutPath);
            if (settingsCreated)
            {
                var loadout = new List<DressItemDefinition>();
                foreach (var id in DefaultLoadoutIds)
                {
                    if (definitions.TryGetValue(id, out var def)) loadout.Add(def);
                    else Debug.LogWarning($"[Chibi] 기본 장착 아이템 '{id}' 이 없어 건너뜁니다.");
                }
                SetObjectList(sso.FindProperty("defaultLoadout"), loadout);
            }
            var palette = GeneratePalette();
            var randomRules = GenerateRandomRules();
            var paletteProp = sso.FindProperty("palette");
            if (paletteProp.objectReferenceValue == null) paletteProp.objectReferenceValue = palette;
            var rulesProp = sso.FindProperty("randomRules");
            if (rulesProp.objectReferenceValue == null) rulesProp.objectReferenceValue = randomRules;
            sso.FindProperty("outfits").objectReferenceValue = GenerateOutfits(definitions, avatarPrefab, catalog);
            sso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();

            if (File.Exists(DemoScenePath)) return false;
            return CreateDemoScene(avatarPrefab, settings);
        }

        /// <summary>카메라·조명(기본 구성) + 아바타 + DressDemo 오브젝트. 아티스트가 고친 씬을 덮어쓰지 않도록 없을 때만 만든다.</summary>
        private static bool CreateDemoScene(GameObject avatarPrefab, DressDemoSettings settings)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path))
                {
                    Debug.LogWarning("[Chibi] 저장되지 않은 새 씬이 열려 있어 데모 씬을 만들지 못했습니다. 현재 씬을 저장한 뒤 메뉴를 다시 실행하세요.");
                    return false;
                }
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Additive);
            try
            {
                var avatar = (GameObject)PrefabUtility.InstantiatePrefab(avatarPrefab, scene);
                avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                var demoGo = new GameObject("DressDemo");
                SceneManager.MoveGameObjectToScene(demoGo, scene);
                var demo = demoGo.AddComponent<DressDemo>();
                var screen = AddCustomizeScreen(scene);
                var dso = new SerializedObject(demo);
                dso.FindProperty("settings").objectReferenceValue = settings;
                dso.FindProperty("avatar").objectReferenceValue = avatar.GetComponent<DressController>();
                dso.FindProperty("screen").objectReferenceValue = screen;
                dso.ApplyModifiedPropertiesWithoutUndo();

                FrameCamera(scene, avatar);

                bool saved = EditorSceneManager.SaveScene(scene, DemoScenePath);
                if (saved) Debug.Log($"[Chibi] 데모 씬 생성: {DemoScenePath}");
                else Debug.LogError($"[Chibi] 데모 씬 저장 실패: {DemoScenePath}");
                return saved;
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// 씬에 커스터마이징 화면(UIDocument + DressCustomizeScreen) 오브젝트를 추가한다.
        /// 이미 있으면 그것을 돌려준다. 예전 데모 씬을 고칠 때도 쓴다.
        /// </summary>
        public static DressCustomizeScreen AddCustomizeScreen(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var existing = root.GetComponentInChildren<DressCustomizeScreen>(true);
                if (existing != null) return existing;
            }

            var go = new GameObject("DressCustomizeScreen");
            SceneManager.MoveGameObjectToScene(go, scene);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = EnsurePanelSettings();
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ScreenUxmlPath);
            if (doc.visualTreeAsset == null) Debug.LogError($"[Chibi] 화면 UXML 이 없습니다: {ScreenUxmlPath}");
            return go.AddComponent<DressCustomizeScreen>();
        }

        /// <summary>기준 해상도 1920x1080 에 맞춰 늘고 주는 패널 설정. 없을 때만 만든다.</summary>
        public static PanelSettings EnsurePanelSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings != null) return settings;

            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ScreenThemePath);
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            // 패널끼리의 순서는 UI 스택이 아니라 이 값이 정한다. 마을 데모의 레이어 순서(GameMenu 꾸미기 < Menu 일시정지 1000)와
            // 맞추고, 스택 밖 날씨 관리자(100)보다는 위에 둔다.
            settings.sortingOrder = 500;
            AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        /// <summary>아바타 전신이 화면 오른쪽에 오게 둔다(왼쪽은 패널 자리).</summary>
        private static void FrameCamera(Scene scene, GameObject avatar)
        {
            Camera camera = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out camera)) break;
            }
            if (camera == null) return;

            var renderers = avatar.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);

            // 에디터에서 스킨드 메시 바운드가 실제보다 작게 잡혀 여백을 넉넉히 둔다.
            float height = Mathf.Max(bounds.size.y, 0.1f);
            float distance = height * 0.85f / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var target = bounds.center;
            // 카메라는 +Z 쪽에서 아바타 정면(-Z 방향)을 본다. 화면 오른쪽 = 월드 -X 이므로 카메라를 +X 로 밀면 아바타가 오른쪽에 온다.
            camera.transform.position = target + new Vector3(height * 0.5f, 0f, distance);
            camera.transform.rotation = Quaternion.LookRotation(Vector3.back);
            camera.nearClipPlane = 0.01f;
        }

        /// <summary>
        /// 썸네일 설정: 받침대 아바타는 매번 갱신, 규칙(얼굴 파트 → 맨 머리 위)은 처음 만들 때만 채운다.
        /// </summary>
        private static void GenerateThumbnailSettings(GameObject avatarPrefab)
        {
            var settings = LoadOrCreate<DressThumbnailSettings>(ThumbnailSettingsPath, out bool created);
            var so = new SerializedObject(settings);
            so.FindProperty("avatar").objectReferenceValue = avatarPrefab.GetComponent<AvatarRig>();
            if (created)
            {
                var slots = LoadSlots(FaceSlotNames.Append(HeadBasePartSlot)) ?? new Dictionary<string, SlotDefinition>();
                var rules = so.FindProperty("rules");
                rules.arraySize = 0;
                foreach (var slotName in FaceSlotNames)
                {
                    if (!slots.TryGetValue(slotName, out var slot) || !slots.TryGetValue(HeadBasePartSlot, out var head)) continue;
                    rules.arraySize++;
                    var rule = rules.GetArrayElementAtIndex(rules.arraySize - 1);
                    rule.FindPropertyRelative("Slot").objectReferenceValue = slot;
                    var parts = rule.FindPropertyRelative("ShowBaseParts");
                    parts.arraySize = 1;
                    parts.GetArrayElementAtIndex(0).objectReferenceValue = head;
                }
            }
            EnsureStageRule(so.FindProperty("rules"), GlassesSlotName, HeadBasePartSlot);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
        }

        public const string PalettePath = DemoFolder + "/DressColorPalette_Chibi.asset";
        public const string RandomRulesPath = DemoFolder + "/DressRandomRules_Chibi.asset";

        private static readonly Color32[] DefaultItemColors =
        {
            new(0xF4, 0xF4, 0xF4, 0xFF), new(0x8C, 0x8C, 0x8C, 0xFF), new(0x2A, 0x2A, 0x2E, 0xFF),
            new(0x6B, 0x4A, 0x2E, 0xFF), new(0xE3, 0xCD, 0xA4, 0xFF), new(0xD9, 0x41, 0x41, 0xFF),
            new(0xF0, 0x8C, 0x3C, 0xFF), new(0xF2, 0xD2, 0x4B, 0xFF), new(0x5B, 0xB5, 0x5B, 0xFF),
            new(0x6C, 0xCF, 0xC0, 0xFF), new(0x5A, 0xA9, 0xE6, 0xFF), new(0x2B, 0x3F, 0x7A, 0xFF),
            new(0x8E, 0x62, 0xC9, 0xFF), new(0xEF, 0xA3, 0xC8, 0xFF),
        };

        private static readonly Color32[] DefaultSkinColors =
        {
            new(0xFF, 0xEC, 0xE2, 0xFF), new(0xFF, 0xE0, 0xD2, 0xFF), new(0xF5, 0xD0, 0xB5, 0xFF),
            new(0xE8, 0xBE, 0x9C, 0xFF), new(0xD6, 0xA4, 0x80, 0xFF), new(0xB9, 0x84, 0x60, 0xFF),
            new(0x96, 0x66, 0x48, 0xFF), new(0x6E, 0x4A, 0x35, 0xFF),
        };

        /// <summary>랜덤 코디 슬롯 확률. 1 = 항상 입음, 0.5 = 반반.</summary>
        private static readonly (string Slot, float Chance)[] DefaultRandomSlots =
        {
            ("Slot_Hair", 1f), ("Slot_Top", 1f), ("Slot_Bottom", 1f), ("Slot_Shoes", 1f),
            ("Slot_Eyes", 1f), ("Slot_Eyebrows", 1f), ("Slot_Mouth", 1f),
            ("Slot_Hat", 0.5f), ("Slot_Accessory", 0.5f), ("Slot_Socks", 0.5f), (GlassesSlotName, 0.25f),
        };

        private const float DefaultPatternChance = 0.3f;

        /// <summary>색 팔레트. 아티스트가 고친 색을 지키려고 처음 만들 때만 채운다.</summary>
        private static DressColorPalette GeneratePalette()
        {
            var palette = LoadOrCreate<DressColorPalette>(PalettePath, out bool created);
            if (!created) return palette;
            var so = new SerializedObject(palette);
            SetColorList(so.FindProperty("itemColors"), DefaultItemColors);
            SetColorList(so.FindProperty("skinColors"), DefaultSkinColors);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(palette);
            return palette;
        }

        /// <summary>랜덤 규칙. 처음 만들 때만 채운다. 안경 슬롯이 생기기 전 규칙이면 안경·무늬 확률만 더한다.</summary>
        private static DressRandomRules GenerateRandomRules()
        {
            var rules = LoadOrCreate<DressRandomRules>(RandomRulesPath, out bool created);
            if (!created)
            {
                UpgradeRandomRules(rules);
                return rules;
            }
            var slots = LoadSlots(DefaultRandomSlots.Select(s => s.Slot)) ?? new Dictionary<string, SlotDefinition>();
            var so = new SerializedObject(rules);
            var list = so.FindProperty("slots");
            list.arraySize = 0;
            foreach (var (slotName, chance) in DefaultRandomSlots)
            {
                if (!slots.TryGetValue(slotName, out var slot))
                {
                    Debug.LogWarning($"[Chibi] 랜덤 규칙: 슬롯 '{slotName}' 이 없어 건너뜁니다.");
                    continue;
                }
                list.arraySize++;
                var element = list.GetArrayElementAtIndex(list.arraySize - 1);
                element.FindPropertyRelative("Slot").objectReferenceValue = slot;
                element.FindPropertyRelative("Chance").floatValue = chance;
            }
            so.FindProperty("randomItemColors").boolValue = false;
            so.FindProperty("patternChance").floatValue = DefaultPatternChance;
            so.FindProperty("scaleRange").vector2Value = new Vector2(0.2f, 0.8f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rules);
            return rules;
        }

        private static void UpgradeRandomRules(DressRandomRules rules)
        {
            var glasses = AssetDatabase.LoadAssetAtPath<SlotDefinition>($"{SlotFolder}/{GlassesSlotName}.asset");
            if (glasses == null) return;
            var so = new SerializedObject(rules);
            var list = so.FindProperty("slots");
            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).FindPropertyRelative("Slot").objectReferenceValue == glasses) return;
            }
            list.arraySize++;
            var element = list.GetArrayElementAtIndex(list.arraySize - 1);
            element.FindPropertyRelative("Slot").objectReferenceValue = glasses;
            element.FindPropertyRelative("Chance").floatValue = DefaultRandomSlots.First(s => s.Slot == GlassesSlotName).Chance;
            so.FindProperty("patternChance").floatValue = DefaultPatternChance;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rules);
            Debug.Log($"[Chibi] 랜덤 규칙에 안경·무늬 확률을 더했습니다: {RandomRulesPath}");
        }

        private static void SetColorList(SerializedProperty list, Color32[] colors)
        {
            list.arraySize = colors.Length;
            for (int i = 0; i < colors.Length; i++) list.GetArrayElementAtIndex(i).colorValue = colors[i];
        }

        /// <summary>ItemSpecs → AccessorySpecs 순서대로, 존재하는 아이템 정의만.</summary>
        private static List<DressItemDefinition> LoadDefinitions()
        {
            var result = new List<DressItemDefinition>();
            var paths = ItemSpecs.Select(s => s.DefinitionPath).Concat(AccessorySpecs.Select(s => s.DefinitionPath));
            foreach (var path in paths)
            {
                var def = AssetDatabase.LoadAssetAtPath<DressItemDefinition>(path);
                if (def != null) result.Add(def);
            }
            return result;
        }

        private static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = asset == null;
            if (created)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        private static void SetObjectList<T>(SerializedProperty list, List<T> values) where T : Object
        {
            list.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
