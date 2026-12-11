using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AvatarDress.Editor.Chibi
{
    /// <summary>
    /// Chibi Everyday Citizens 패키지에서 데모용 파생 콘텐츠를 만든다. 결과는 Assets/LocalContent/Chibi (커밋 안 함).
    /// 몇 번을 다시 실행해도 같은 결과로 덮어쓴다(에셋 GUID 유지).
    ///
    /// 아바타 베이스: PFB_Chibi_Base 복사 → 입혀진 옷(Wearable)·모자/헤드폰·얼굴 파트(눈, 눈썹, 입) 제거
    ///               → AvatarRig(스켈레톤 + 기본 파트 Base_Head/Arm/Hand/Leg) + DressController 부착.
    /// 아이템: ChibiContentGenerator.Items.cs, Addressables 등록: ChibiContentGenerator.Addressables.cs,
    /// 카탈로그·데모 설정·데모 씬: ChibiContentGenerator.Demo.cs, 썸네일: 범용 DressItemIcons 호출
    /// </summary>
    public static partial class ChibiContentGenerator
    {
        public const string PackageRoot = "Assets/Cookii Studio/3D Low-Poly Modular Chibi Everyday Citizens";
        public const string BasePrefabPath = PackageRoot + "/Prefabs/Characters/PFB_Chibi_Base.prefab";
        public const string OutputRoot = "Assets/LocalContent/Chibi";
        public const string AvatarPrefabPath = OutputRoot + "/Avatar/PFB_Avatar_Chibi.prefab";
        public const string SlotFolder = "Assets/AvatarDress/Content/Slots";

        private const string MenuTitle = "Chibi 콘텐츠 생성";
        private const string SkeletonRootName = "ARM_Chibi_Base";
        private const string BodyRootName = "Body";
        private const string WearableRootName = "Wearable";
        private const string MountName = "Head_mount";

        /// <summary>베이스 메시 이름 → 숨김용 기본 파트 슬롯.</summary>
        private static readonly (string Mesh, string Slot)[] BaseParts =
        {
            ("CHR_Chibi_Body_Head", "Base_Head"),
            ("CHR_Chibi_Body_Arm", "Base_Arm"),
            ("CHR_Chibi_Body_Hand", "Base_Hand"),
            ("CHR_Chibi_Body_Leg", "Base_Leg"),
        };

        [MenuItem("Tools/AvatarDress/" + MenuTitle, priority = 100)]
        public static void GenerateFromMenu()
        {
            if (!CheckPackage()) return;

            var summary = Generate(out var avatar);
            if (avatar == null)
            {
                EditorUtility.DisplayDialog(MenuTitle, "아바타 생성에 실패했습니다. Console 의 [Chibi] 로그를 확인하세요.", "확인");
                return;
            }

            Selection.activeObject = avatar;
            EditorGUIUtility.PingObject(avatar);
            bool openScene = EditorUtility.DisplayDialog(MenuTitle,
                summary + "\n\n오류나 경고가 있었다면 Console 의 [Chibi] 로그를 확인하세요.", "데모 씬 열기", "닫기");

            if (openScene && File.Exists(DemoScenePath) && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(DemoScenePath);
        }

        /// <summary>대화상자 없이 생성하고 결과는 Console 에만 남긴다(자동화·스크립트 실행용).</summary>
        [MenuItem("Tools/AvatarDress/" + MenuTitle + " (대화상자 없이)", priority = 101)]
        public static void GenerateQuietly()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath) == null)
            {
                Debug.LogError($"[Chibi] 패키지가 없습니다: {BasePrefabPath}");
                return;
            }
            var summary = Generate(out var avatar);
            if (avatar == null) Debug.LogError("[Chibi] 아바타 생성에 실패했습니다.");
            else Debug.Log("[Chibi] " + summary.Replace('\n', ' '));
        }

        /// <summary>아바타 → 아이템 → Addressables → 썸네일 → 데모. 반환: 요약 문장. 아바타 실패 시 avatar == null.</summary>
        private static string Generate(out GameObject avatar)
        {
            avatar = GenerateAvatar();
            if (avatar == null) return null;

            var items = GenerateItems();
            int registered = RegisterAddressables(items);
            // 프리팹이 그룹에 들어간 뒤에 만들어야 아이콘도 같은 그룹({itemId}.icon)에 들어간다.
            GenerateThumbnailSettings(avatar);
            int icons = DressItemIcons.Generate(LoadDefinitions());
            bool sceneCreated = GenerateDemo(avatar);

            return $"생성 완료\n\n아바타: {AvatarPrefabPath}\n아이템: {items.Count}개 (Addressables 등록 {registered}개, 썸네일 {icons}개)\n위치: {ItemFolder}\n" +
                   $"데모 씬: {DemoScenePath}{(sceneCreated ? " (새로 만듦)" : " (이미 있어 유지)")}";
        }

        private static bool CheckPackage()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath) != null) return true;
            EditorUtility.DisplayDialog(MenuTitle,
                "Chibi Everyday Citizens 패키지를 찾을 수 없습니다.\n\n" +
                "Window > Package Manager > My Assets 에서 '3D Low-Poly Modular Chibi Everyday Citizens' 를 기본 경로로 Import 한 뒤 다시 실행하세요.\n\n" +
                "필요 경로: " + BasePrefabPath, "확인");
            return false;
        }

        /// <summary>아바타 베이스 프리팹을 만들거나 덮어쓴다. 실패하면 null.</summary>
        public static GameObject GenerateAvatar()
        {
            var slots = LoadSlots(BaseSlotNames());
            if (slots == null) return null;

            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = InstantiateSource(scene);
                if (root == null) return null;
                root.name = Path.GetFileNameWithoutExtension(AvatarPrefabPath);
                var skeleton = FindChild(root.transform, SkeletonRootName);

                // 입혀진 옷, 마운트에 달린 액세서리, 얼굴 파트 제거 → 전부 아이템으로 입힌다.
                DestroyIfFound(root.transform, WearableRootName);
                ClearMount(skeleton);
                foreach (var spec in ItemSpecs)
                {
                    if (spec.Kind == ItemKind.Skinned) DestroyIfFound(root.transform, spec.Source);
                }

                var parts = new List<(SlotDefinition, GameObject)>();
                foreach (var (meshName, slotName) in BaseParts)
                {
                    var mesh = FindChild(root.transform, meshName);
                    if (mesh == null)
                    {
                        Debug.LogWarning($"[Chibi] 기본 파트 메시 '{meshName}' 이 없어 건너뜁니다.");
                        continue;
                    }
                    parts.Add((slots[slotName], mesh.gameObject));
                }

                var rig = root.AddComponent<AvatarRig>();
                ConfigureRig(rig, skeleton, parts);
                root.AddComponent<DressController>();
                ConfigureAppearance(root.AddComponent<AvatarAppearance>(), skeleton, parts);

                var saved = SavePrefab(root, AvatarPrefabPath);
                if (saved != null) Debug.Log($"[Chibi] 아바타 베이스 생성: {AvatarPrefabPath} (기본 파트 {parts.Count}개)", saved);
                return saved;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static IEnumerable<string> BaseSlotNames()
        {
            foreach (var (_, slot) in BaseParts) yield return slot;
        }

        private static void ConfigureRig(AvatarRig rig, Transform skeleton, List<(SlotDefinition Slot, GameObject Object)> parts)
        {
            var so = new SerializedObject(rig);
            so.FindProperty("skeletonRoot").objectReferenceValue = skeleton;
            var list = so.FindProperty("baseParts");
            list.arraySize = parts.Count;
            for (int i = 0; i < parts.Count; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("Slot").objectReferenceValue = parts[i].Slot;
                element.FindPropertyRelative("Object").objectReferenceValue = parts[i].Object;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ───────────────────────── 외형 ─────────────────────────

        private const string AvatarFolder = OutputRoot + "/Avatar";
        /// <summary>피부로 볼 색 거리(sRGB 0~255). 얼굴 텍스처의 피부 그라데이션·볼터치는 들어오고, 그려진 머리카락(갈색)·눈은 빠진다.</summary>
        private const float SkinTolerance = 90f;
        private const string HeadBoneName = "DEF_Head";
        /// <summary>피부 기본색. 팩 원래색(창백한 분홍빛 흰색)보다 따뜻한 살구색. 마스크의 원래색은 여전히 몸 텍스처의 주 색.</summary>
        private static readonly Color SkinDefaultColor = new Color32(0xF8, 0xD2, 0xB8, 0xFF);

        /// <summary>
        /// 피부색(기본 파트 전체, 머티리얼별 마스크) + 키(스켈레톤 루트 균일 배율) + 머리 크기(머리 본 배율).
        /// 원래 피부색은 몸 텍스처의 주 색 — 얼굴 머티리얼에도 같은 원래색을 넣어 목표색이 같으면 경계 색이 맞는다.
        /// </summary>
        private static void ConfigureAppearance(AvatarAppearance appearance, Transform skeleton,
            List<(SlotDefinition Slot, GameObject Object)> parts)
        {
            // 머티리얼(텍스처)별로 렌더러를 묶는다: 몸(팔·손·다리) / 얼굴(머리).
            var groups = new Dictionary<Material, List<Renderer>>();
            var skinRenderers = new List<Renderer>();
            foreach (var (_, obj) in parts)
            {
                if (!obj.TryGetComponent<Renderer>(out var r) || r.sharedMaterial == null) continue;
                if (!groups.TryGetValue(r.sharedMaterial, out var list)) groups[r.sharedMaterial] = list = new List<Renderer>();
                list.Add(r);
                skinRenderers.Add(r);
            }

            // 가장 많은 렌더러가 쓰는 머티리얼(몸)의 주 색을 피부 원래색으로.
            List<Renderer> body = null;
            foreach (var list in groups.Values) if (body == null || list.Count > body.Count) body = list;
            var skin = body != null ? DressColorMaskBuilder.DominantColor(body) : null;
            if (skin == null)
            {
                Debug.LogWarning("[Chibi] 피부 원래색을 읽지 못해 피부색 파라미터 없이 만듭니다.");
                skinRenderers.Clear();
            }
            else
            {
                EnsureFolder(AvatarFolder);
                foreach (var (source, list) in groups)
                {
                    string key = source.name.Replace("M_", "");
                    var material = DressColorMaskBuilder.BuildRegion(list, skin.Value, SkinTolerance,
                        $"{AvatarFolder}/TEX_Chibi_Skin_{key}_Mask.png", $"{AvatarFolder}/M_Chibi_Skin_{key}.mat");
                    if (material == null) continue;
                    foreach (var r in list) r.sharedMaterial = material;
                }
            }

            var so = new SerializedObject(appearance);
            var colors = so.FindProperty("colors");
            colors.arraySize = skinRenderers.Count > 0 ? 1 : 0;
            if (skinRenderers.Count > 0)
            {
                var p = colors.GetArrayElementAtIndex(0);
                p.FindPropertyRelative("Id").stringValue = "skin";
                p.FindPropertyRelative("Name").stringValue = "피부";
                p.FindPropertyRelative("DefaultColor").colorValue = SkinDefaultColor;
                p.FindPropertyRelative("Channel").intValue = 0;
                SetObjects(p.FindPropertyRelative("Renderers"), skinRenderers);
            }

            var scales = so.FindProperty("scales");
            var head = FindChild(skeleton, HeadBoneName);
            scales.arraySize = head != null ? 2 : 1;
            WriteScale(scales.GetArrayElementAtIndex(0), "height", "키", skeleton, 0.9f, 1.1f);
            if (head != null) WriteScale(scales.GetArrayElementAtIndex(1), "head", "머리 크기", head, 0.85f, 1.15f);
            else Debug.LogWarning($"[Chibi] 머리 본 '{HeadBoneName}' 이 없어 머리 크기 파라미터를 뺍니다.");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WriteScale(SerializedProperty p, string id, string name, Transform bone, float min, float max)
        {
            p.FindPropertyRelative("Id").stringValue = id;
            p.FindPropertyRelative("Name").stringValue = name;
            SetObjects(p.FindPropertyRelative("Bones"), new List<Transform> { bone });
            p.FindPropertyRelative("MinScale").vector3Value = Vector3.one * min;
            p.FindPropertyRelative("MaxScale").vector3Value = Vector3.one * max;
            p.FindPropertyRelative("DefaultValue").floatValue = 0.5f;
        }

        private static void SetObjects<T>(SerializedProperty list, List<T> objects) where T : Object
        {
            list.arraySize = objects.Count;
            for (int i = 0; i < objects.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = objects[i];
        }

        // ───────────────────────── 공용 ─────────────────────────

        /// <summary>원본 베이스를 미리보기 씬에 풀어서(언팩) 놓는다. 스켈레톤이 없으면 null.</summary>
        private static GameObject InstantiateSource(Scene scene)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
            if (source == null)
            {
                Debug.LogError($"[Chibi] 베이스 프리팹이 없습니다: {BasePrefabPath}");
                return null;
            }

            var root = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            if (FindChild(root.transform, SkeletonRootName) == null)
            {
                Debug.LogError($"[Chibi] 스켈레톤 '{SkeletonRootName}' 을 찾을 수 없습니다. 패키지 구조가 바뀌었는지 확인하세요.", source);
                Object.DestroyImmediate(root);
                return null;
            }
            return root;
        }

        private static void ClearMount(Transform skeleton)
        {
            var mount = FindChild(skeleton, MountName);
            if (mount == null) return;
            for (int i = mount.childCount - 1; i >= 0; i--) Object.DestroyImmediate(mount.GetChild(i).gameObject);
        }

        private static Dictionary<string, SlotDefinition> LoadSlots(IEnumerable<string> names)
        {
            var result = new Dictionary<string, SlotDefinition>();
            foreach (var slotName in names)
            {
                if (string.IsNullOrEmpty(slotName) || result.ContainsKey(slotName)) continue;
                var path = $"{SlotFolder}/{slotName}.asset";
                var slot = AssetDatabase.LoadAssetAtPath<SlotDefinition>(path);
                if (slot == null)
                {
                    Debug.LogError($"[Chibi] 슬롯 에셋이 없습니다: {path}");
                    return null;
                }
                result[slotName] = slot;
            }
            return result;
        }

        private static GameObject SavePrefab(GameObject root, string path)
        {
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var saved = PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
            if (success) return saved;
            Debug.LogError($"[Chibi] 프리팹 저장 실패: {path}");
            return null;
        }

        /// <summary>이름으로 자손을 찾는다. 패키지 이름에 붙은 앞뒤 공백("Wearable ")은 무시한다.</summary>
        internal static Transform FindChild(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != root && t.name.Trim() == name) return t;
            }
            return null;
        }

        private static void DestroyIfFound(Transform root, string name)
        {
            var t = FindChild(root, name);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
