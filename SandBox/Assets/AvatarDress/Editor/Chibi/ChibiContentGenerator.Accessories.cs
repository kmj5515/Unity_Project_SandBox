using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AvatarDress.Editor.Chibi
{
    /// <summary>
    /// 팩에 없는 머리 장식을 코드로 만든다(리본, 고양이 귀 머리띠, 꽃 화관, 동그란 안경, 마법사 모자, 베레모).
    ///  - 메시는 DEF_Head 기준 좌표(y 위, z 앞, 미터)로 직접 만든다. 머리카락 껍질은 중심 HairCenter, 반지름 HairRadius(고도각) 로 근사.
    ///  - 면마다 법선을 따로 둬 팩과 같은 로우폴리 느낌을 낸다.
    ///  - 색은 작은 팔레트 텍스처의 칸을 UV 로 가리키고, 칸별 마스크로 색 채널(메인·보조·포인트)을 정한다.
    ///    무늬 좌표를 구울 UV 면적이 없어 무늬는 지원하지 않는다.
    /// </summary>
    public static partial class ChibiContentGenerator
    {
        private const string HandmadeFolder = ItemFolder + "/Handmade";
        private const string HandmadePalettePath = HandmadeFolder + "/TEX_Chibi_Handmade_Palette.png";
        private const string GlassesSlotName = "Slot_Glasses";
        private const string NoHairScalingTag = "NoHairScaling";

        // ───────────────────────── 팔레트 ─────────────────────────

        private const int PaletteCells = 4;     // 4 × 4 칸
        private const int PaletteCellPixels = 8;

        private enum Cell
        {
            White, Black, Red, Pink, LightPink, Yellow, Green, DarkGreen,
            Purple, Navy, Beige, Brown, Gold, Orange, Sky, DarkRed,
        }

        private static readonly Color32[] PaletteColors =
        {
            new(0xF4, 0xF4, 0xF4, 0xFF), new(0x2A, 0x2A, 0x2E, 0xFF), new(0xD9, 0x41, 0x41, 0xFF), new(0xEF, 0x8F, 0xB8, 0xFF),
            new(0xFF, 0xD3, 0xE2, 0xFF), new(0xF2, 0xD2, 0x4B, 0xFF), new(0x5B, 0xB5, 0x5B, 0xFF), new(0x3E, 0x7F, 0x48, 0xFF),
            new(0x8E, 0x62, 0xC9, 0xFF), new(0x2B, 0x3F, 0x7A, 0xFF), new(0xE3, 0xCD, 0xA4, 0xFF), new(0x6B, 0x4A, 0x2E, 0xFF),
            new(0xE8, 0xB8, 0x4A, 0xFF), new(0xF0, 0x8C, 0x3C, 0xFF), new(0x5A, 0xA9, 0xE6, 0xFF), new(0xA8, 0x2E, 0x3A, 0xFF),
        };

        private static Vector2 CellUv(Cell cell)
        {
            int i = (int)cell;
            return new Vector2((i % PaletteCells + 0.5f) / PaletteCells, (i / PaletteCells + 0.5f) / PaletteCells);
        }

        // ───────────────────────── 목록 ─────────────────────────

        private readonly struct AccessorySpec
        {
            public readonly string Category, Key, Slot;
            public readonly string[] Tags;
            /// <summary>색 채널 순서대로 (칸, 이름). 나머지 칸은 원래 색 그대로.</summary>
            public readonly (Cell Cell, string Name)[] Channels;
            public readonly Action<MeshBuilder> Build;

            public AccessorySpec(string category, string key, string slot, string[] tags, (Cell, string)[] channels, Action<MeshBuilder> build)
            {
                Category = category; Key = key; Slot = slot; Tags = tags; Channels = channels; Build = build;
            }

            public string ItemId => $"chibi.{Category.ToLowerInvariant()}.{Key.ToLowerInvariant()}";
            private string Folder => $"{ItemFolder}/{Category}";
            public string PrefabPath => $"{Folder}/PFB_Chibi_{Category}_{Key}.prefab";
            public string DefinitionPath => $"{Folder}/Item_Chibi_{Category}_{Key}.asset";
            public string MaskPath => $"{Folder}/TEX_Chibi_{Category}_{Key}_Mask.png";
            public string MaterialPath => $"{Folder}/M_Chibi_{Category}_{Key}.mat";
            public string MeshPath => $"{Folder}/MESH_Chibi_{Category}_{Key}.asset";
        }

        private static readonly AccessorySpec[] AccessorySpecs =
        {
            new("Hat", "Ribbon", "Slot_Hat", new[] { NoHairScalingTag },
                new[] { (Cell.Red, "메인"), (Cell.DarkRed, "매듭") }, BuildRibbon),
            new("Hat", "CatEars", "Slot_Hat", new[] { NoHairScalingTag },
                new[] { (Cell.Black, "메인"), (Cell.LightPink, "귀 안쪽") }, BuildCatEars),
            new("Hat", "FlowerCrown", "Slot_Hat", new[] { NoHairScalingTag },
                new[] { (Cell.Pink, "꽃잎"), (Cell.Green, "줄기"), (Cell.Yellow, "꽃술") }, BuildFlowerCrown),
            new("Hat", "WitchHat", "Slot_Hat", Array.Empty<string>(),
                new[] { (Cell.Navy, "메인"), (Cell.Purple, "띠"), (Cell.Gold, "버클") }, BuildWitchHat),
            new("Hat", "Beret", "Slot_Hat", Array.Empty<string>(),
                new[] { (Cell.DarkRed, "메인") }, BuildBeret),
            new("Glasses", "Round", GlassesSlotName, Array.Empty<string>(),
                new[] { (Cell.Brown, "테") }, BuildRoundGlasses),
        };

        private static IEnumerable<string> AccessorySlotNames()
        {
            foreach (var spec in AccessorySpecs) yield return spec.Slot;
        }

        /// <summary>안경 슬롯이 없으면 만들고 탭 배치(옷 그룹, 액세서리 다음)에 넣는다.</summary>
        private static void EnsureAccessorySlots()
        {
            var path = $"{SlotFolder}/{GlassesSlotName}.asset";
            var slot = AssetDatabase.LoadAssetAtPath<SlotDefinition>(path);
            if (slot == null)
            {
                slot = ScriptableObject.CreateInstance<SlotDefinition>();
                AssetDatabase.CreateAsset(slot, path);
                var so = new SerializedObject(slot);
                so.FindProperty("displayName").stringValue = "안경";
                so.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"[Chibi] 슬롯 생성: {path}");
            }

            var layout = AssetDatabase.LoadAssetAtPath<DressTabLayout>(TabLayoutPath);
            if (layout == null) return;
            var lso = new SerializedObject(layout);
            var groups = lso.FindProperty("groups");
            var accessory = AssetDatabase.LoadAssetAtPath<SlotDefinition>($"{SlotFolder}/Slot_Accessory.asset");
            for (int g = 0; g < groups.arraySize; g++)
            {
                var tabs = groups.GetArrayElementAtIndex(g).FindPropertyRelative("Tabs");
                for (int t = 0; t < tabs.arraySize; t++)
                {
                    if (tabs.GetArrayElementAtIndex(t).FindPropertyRelative("Slot").objectReferenceValue == slot) return;
                }
            }
            // 액세서리 탭이 있는 그룹 끝(없으면 첫 그룹 끝)에 붙인다.
            int target = 0, insertAt = -1;
            for (int g = 0; g < groups.arraySize && insertAt < 0; g++)
            {
                var tabs = groups.GetArrayElementAtIndex(g).FindPropertyRelative("Tabs");
                for (int t = 0; t < tabs.arraySize; t++)
                {
                    if (tabs.GetArrayElementAtIndex(t).FindPropertyRelative("Slot").objectReferenceValue != accessory) continue;
                    target = g;
                    insertAt = t + 1;
                }
            }
            if (groups.arraySize == 0) return;
            var list = groups.GetArrayElementAtIndex(target).FindPropertyRelative("Tabs");
            if (insertAt < 0) insertAt = list.arraySize;
            list.InsertArrayElementAtIndex(insertAt);
            var element = list.GetArrayElementAtIndex(insertAt);
            element.FindPropertyRelative("Slot").objectReferenceValue = slot;
            element.FindPropertyRelative("Icon").objectReferenceValue = null;
            lso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(layout);
            Debug.Log($"[Chibi] 탭 배치에 안경 탭 추가: {TabLayoutPath}");
        }

        // ───────────────────────── 생성 ─────────────────────────

        /// <summary>액세서리 프리팹·정의를 만들어 created 에 더한다.</summary>
        private static void GenerateAccessories(Dictionary<string, SlotDefinition> slots, List<(string ItemId, GameObject Prefab)> created)
        {
            var shader = Shader.Find(DressColorMaskBuilder.ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[Chibi] 셰이더 '{DressColorMaskBuilder.ShaderName}' 가 없어 액세서리를 건너뜁니다.");
                return;
            }
            EnsureFolder(HandmadeFolder);
            var palette = WritePalette();

            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                foreach (var spec in AccessorySpecs)
                {
                    EnsureFolder(Path.GetDirectoryName(spec.PrefabPath).Replace('\\', '/'));
                    var builder = new MeshBuilder();
                    spec.Build(builder);
                    var mesh = SaveMesh(builder.ToMesh(Path.GetFileNameWithoutExtension(spec.MeshPath)), spec.MeshPath);
                    var material = WriteAccessoryMaterial(spec, shader, palette);

                    var root = new GameObject(Path.GetFileNameWithoutExtension(spec.PrefabPath));
                    SceneManager.MoveGameObjectToScene(root, scene);
                    var child = new GameObject(spec.Key);
                    child.transform.SetParent(root.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = mesh;
                    child.AddComponent<MeshRenderer>().sharedMaterial = material;
                    var attachment = child.AddComponent<DressAttachment>();
                    var aso = new SerializedObject(attachment);
                    aso.FindProperty("boneName").stringValue = AttachBone;
                    aso.ApplyModifiedPropertiesWithoutUndo();
                    var piece = root.AddComponent<DressPiece>();
                    var pso = new SerializedObject(piece);
                    var list = pso.FindProperty("attachments");
                    list.arraySize = 1;
                    list.GetArrayElementAtIndex(0).objectReferenceValue = attachment;
                    pso.ApplyModifiedPropertiesWithoutUndo();

                    var prefab = SavePrefab(root, spec.PrefabPath);
                    Object.DestroyImmediate(root);
                    if (prefab == null) continue;

                    var channels = new DressColorChannel[spec.Channels.Length];
                    for (int i = 0; i < channels.Length; i++)
                        channels[i] = new DressColorChannel { Name = spec.Channels[i].Name, DefaultColor = PaletteColors[(int)spec.Channels[i].Cell] };
                    WriteDefinition(spec.DefinitionPath, spec.ItemId, slots[spec.Slot], prefab, Array.Empty<SlotDefinition>(),
                        channels, false, spec.Tags);
                    created.Add((spec.ItemId, prefab));
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static Texture2D WritePalette()
        {
            const int size = PaletteCells * PaletteCellPixels;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = PaletteColors[(y / PaletteCellPixels) * PaletteCells + x / PaletteCellPixels];
            return WritePng(pixels, size, HandmadePalettePath, srgb: true);
        }

        private static Texture2D WritePng(Color32[] pixels, int size, string path, bool srgb)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, !srgb);
            try
            {
                texture.SetPixels32(pixels);
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.sRGBTexture = srgb;
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Point;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material WriteAccessoryMaterial(AccessorySpec spec, Shader shader, Texture2D palette)
        {
            // 마스크: 채널로 지정한 칸만 R·G·B.
            const int size = PaletteCells * PaletteCellPixels;
            var maskPixels = new Color32[size * size];
            for (int c = 0; c < spec.Channels.Length && c < DressColors.MaxChannels; c++)
            {
                int cell = (int)spec.Channels[c].Cell;
                var value = new Color32(c == 0 ? (byte)255 : (byte)0, c == 1 ? (byte)255 : (byte)0, c == 2 ? (byte)255 : (byte)0, 255);
                int cx = cell % PaletteCells, cy = cell / PaletteCells;
                for (int y = 0; y < PaletteCellPixels; y++)
                for (int x = 0; x < PaletteCellPixels; x++)
                    maskPixels[(cy * PaletteCellPixels + y) * size + cx * PaletteCellPixels + x] = value;
            }
            var mask = WritePng(maskPixels, size, spec.MaskPath, srgb: false);

            var material = AssetDatabase.LoadAssetAtPath<Material>(spec.MaterialPath);
            if (material == null)
            {
                material = new Material(shader) { name = Path.GetFileNameWithoutExtension(spec.MaterialPath) };
                AssetDatabase.CreateAsset(material, spec.MaterialPath);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", palette);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0.2f);
            material.SetTexture("_DressMask", mask);
            for (int i = 0; i < DressColors.MaxChannels; i++)
            {
                Color color = i < spec.Channels.Length ? PaletteColors[(int)spec.Channels[i].Cell] : Color.white;
                material.SetColor($"_DressSource{i + 1}", color);
                material.SetColor(DressColors.PropertyName(i), color);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            // GUID 를 지켜 프리팹 참조가 끊기지 않게 내용만 바꾼다.
            existing.Clear();
            existing.SetVertices(mesh.vertices);
            existing.SetNormals(mesh.normals);
            existing.SetUVs(0, mesh.uv);
            existing.SetTriangles(mesh.triangles, 0);
            existing.RecalculateBounds();
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // ───────────────────────── 머리 기준 좌표 ─────────────────────────

        /// <summary>머리카락 껍질의 중심(DEF_Head 기준). 기본 머리 두 가지를 재서 정했다.</summary>
        private static readonly Vector3 HairCenter = new(0f, 0.55f, -0.05f);

        /// <summary>고도각(도, 0 = 수평, 90 = 정수리)별 머리카락 껍질 반지름(두 머리 모양 중 큰 쪽).</summary>
        private static float HairRadius(float elevation)
        {
            float[] el = { -20f, 0f, 20f, 40f, 60f, 90f };
            float[] r = { 0.59f, 0.61f, 0.66f, 0.76f, 0.78f, 0.78f };
            if (elevation <= el[0]) return r[0];
            for (int i = 1; i < el.Length; i++)
            {
                if (elevation <= el[i]) return Mathf.Lerp(r[i - 1], r[i], (elevation - el[i - 1]) / (el[i] - el[i - 1]));
            }
            return r[^1];
        }

        /// <summary>고도각·방위각(0 = 앞, 90 = 오른쪽)의 방향.</summary>
        private static Vector3 HeadDirection(float elevation, float azimuth) =>
            Quaternion.Euler(-elevation, azimuth, 0f) * Vector3.forward;

        private static Vector3 OnHair(float elevation, float azimuth, float lift) =>
            HairCenter + HeadDirection(elevation, azimuth) * (HairRadius(elevation) + lift);

        // ───────────────────────── 장식 ─────────────────────────

        /// <summary>왼쪽 위에 큰 리본(고리 둘 + 매듭 + 꼬리 둘).</summary>
        private static void BuildRibbon(MeshBuilder mb)
        {
            const float elevation = 52f, azimuth = -42f;
            var o = HeadDirection(elevation, azimuth);
            var p = OnHair(elevation, azimuth, 0.04f);
            var t = Vector3.Cross(Vector3.up, o).normalized;      // 머리 표면을 따라 옆
            var u = Vector3.Cross(o, t).normalized;               // 머리 표면을 따라 위
            t = -t;
            Vector3 At(float x, float y, float z) => p + t * x + u * y + o * z;

            // 매듭
            mb.Box(At(0, 0, 0), t * 0.13f, u * 0.13f, o * 0.1f, Cell.DarkRed);
            // 고리: 매듭 옆의 작은 단면 → 바깥 큰 단면. 바깥쪽은 머리 곡면을 따라 조금 눌린다.
            foreach (float side in new[] { -1f, 1f })
            {
                mb.Hexa(new[]
                {
                    At(side * 0.05f, -0.05f, -0.035f), At(side * 0.05f, 0.05f, -0.035f), At(side * 0.05f, 0.05f, 0.035f), At(side * 0.05f, -0.05f, 0.035f),
                    At(side * 0.30f, -0.12f, -0.09f), At(side * 0.33f, 0.19f, -0.09f), At(side * 0.33f, 0.19f, -0.01f), At(side * 0.30f, -0.12f, -0.01f),
                }, Cell.Red);
                // 꼬리
                mb.Hexa(new[]
                {
                    At(side * 0.02f, -0.05f, -0.02f), At(side * 0.08f, -0.05f, -0.02f), At(side * 0.08f, -0.05f, 0.02f), At(side * 0.02f, -0.05f, 0.02f),
                    At(side * 0.13f, -0.33f, -0.06f), At(side * 0.24f, -0.28f, -0.06f), At(side * 0.24f, -0.28f, -0.03f), At(side * 0.13f, -0.33f, -0.03f),
                }, Cell.Red);
            }
        }

        /// <summary>정수리를 넘는 머리띠 + 고양이 귀 둘(안쪽 분홍).</summary>
        private static void BuildCatEars(MeshBuilder mb)
        {
            const float tilt = 14f; // 앞으로 기울인 각
            var rotation = Quaternion.AngleAxis(tilt, Vector3.right);
            Vector3 Band(float phi, float lift)
            {
                // phi: -90(왼쪽 옆) ~ 0(정수리) ~ 90(오른쪽 옆)
                float elevation = 90f - Mathf.Abs(phi);
                var dir = new Vector3(Mathf.Sin(phi * Mathf.Deg2Rad), Mathf.Cos(phi * Mathf.Deg2Rad), 0f);
                return HairCenter + rotation * dir * (HairRadius(elevation) + lift);
            }

            var path = new List<Vector3>();
            for (int i = 0; i <= 18; i++) path.Add(Band(Mathf.Lerp(-78f, 78f, i / 18f), 0.025f));
            mb.Tube(path, 0.022f, 0.045f, 4, rotation * Vector3.forward, Cell.Black, closed: false);

            var forward = rotation * Vector3.forward;
            foreach (float side in new[] { -1f, 1f })
            {
                float phi = side * 36f;
                var b = Band(phi, 0.03f);
                var o = (b - HairCenter).normalized;
                var t = Vector3.Cross(forward, o).normalized;
                var apex = b + o * 0.32f + t * side * 0.05f;
                var corners = new[]
                {
                    b - t * 0.16f - forward * 0.05f, b + t * 0.16f - forward * 0.05f,
                    b + t * 0.16f + forward * 0.05f, b - t * 0.16f + forward * 0.05f,
                };
                mb.Pyramid(corners, apex, Cell.Black);

                // 귀 안쪽: 앞면 위에 얇게 띄운 삼각형.
                var f0 = corners[3];
                var f1 = corners[2];
                var faceNormal = Vector3.Cross(f1 - f0, apex - f0).normalized;
                if (Vector3.Dot(faceNormal, forward) < 0f) faceNormal = -faceNormal;
                var centroid = (f0 + f1 + apex) / 3f;
                Vector3 Inner(Vector3 v) => centroid + (v - centroid) * 0.62f + faceNormal * 0.012f - o * 0.02f;
                mb.Tri(Inner(f0), Inner(f1), Inner(apex), Cell.LightPink, faceNormal);
            }
        }

        /// <summary>머리를 두르는 줄기 + 꽃 10송이(꽃잎 5장, 꽃술) + 잎.</summary>
        private static void BuildFlowerCrown(MeshBuilder mb)
        {
            const float elevation = 26f;
            var rotation = Quaternion.AngleAxis(-10f, Vector3.right); // 앞이 살짝 내려가게
            Vector3 Ring(float azimuth, float lift) =>
                HairCenter + rotation * (HeadDirection(elevation, azimuth) * (HairRadius(elevation) + lift));

            var path = new List<Vector3>();
            for (int i = 0; i < 20; i++) path.Add(Ring(i * 18f, 0.02f));
            mb.Tube(path, 0.026f, 0.026f, 5, rotation * Vector3.up, Cell.Green, closed: true);

            for (int i = 0; i < 10; i++)
            {
                float azimuth = i * 36f + 18f;
                var c = Ring(azimuth, 0.05f);
                var o = (c - HairCenter).normalized;
                Flower(mb, c, o, i * 17f, 0.12f);
                // 꽃 사이 잎
                var leafAt = Ring(azimuth + 18f, 0.04f);
                var lo = (leafAt - HairCenter).normalized;
                var along = Vector3.Cross(Vector3.up, lo).normalized;
                Petal(mb, leafAt, lo, along, 0.13f, 0.045f, 0.015f, Cell.Green);
            }
        }

        private static void Flower(MeshBuilder mb, Vector3 center, Vector3 normal, float phase, float length)
        {
            var u1 = Vector3.Cross(Vector3.up, normal).normalized;
            if (u1.sqrMagnitude < 1e-4f) u1 = Vector3.right;
            var u2 = Vector3.Cross(normal, u1).normalized;
            for (int k = 0; k < 5; k++)
            {
                float a = (phase + k * 72f) * Mathf.Deg2Rad;
                var d = u1 * Mathf.Cos(a) + u2 * Mathf.Sin(a);
                Petal(mb, center + d * 0.015f, normal, d, length, length * 0.62f, 0.02f, Cell.Pink);
            }
            mb.Octahedron(center + normal * 0.022f, u1 * 0.038f, u2 * 0.038f, normal * 0.03f, Cell.Yellow);
        }

        /// <summary>납작한 마름모 꽃잎(잎). base 에서 dir 로 length 만큼, 폭 width, 두께 thickness.</summary>
        private static void Petal(MeshBuilder mb, Vector3 start, Vector3 normal, Vector3 dir, float length, float width, float thickness, Cell cell)
        {
            var side = Vector3.Cross(normal, dir).normalized;
            var mid = start + dir * (length * 0.5f);
            mb.Octahedron(mid, dir * (length * 0.5f), side * (width * 0.5f), normal * thickness, cell);
        }

        /// <summary>얼굴 앞 동그란 테 둘 + 다리 + 귀걸이 다리.</summary>
        private static void BuildRoundGlasses(MeshBuilder mb)
        {
            const float z = 0.47f, y = 0.37f, centerX = 0.2f, radius = 0.125f;
            foreach (float side in new[] { -1f, 1f })
            {
                var ring = new List<Vector3>();
                for (int i = 0; i < 18; i++)
                {
                    float a = i * Mathf.PI * 2f / 18f;
                    ring.Add(new Vector3(side * centerX + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius, z));
                }
                mb.Tube(ring, 0.02f, 0.018f, 4, Vector3.forward, Cell.Brown, closed: true);

                var arm = new List<Vector3>
                {
                    new(side * (centerX + radius), y + 0.01f, z),
                    new(side * 0.52f, y + 0.02f, z - 0.03f),
                    new(side * 0.63f, y + 0.03f, z - 0.2f),
                    new(side * 0.64f, y + 0.03f, -0.12f),
                };
                mb.Tube(arm, 0.018f, 0.018f, 4, Vector3.up, Cell.Brown, closed: false);
            }
            var bridge = new List<Vector3>
            {
                new(-centerX + radius, y + 0.02f, z),
                new(0f, y + 0.05f, z + 0.01f),
                new(centerX - radius, y + 0.02f, z),
            };
            mb.Tube(bridge, 0.016f, 0.016f, 4, Vector3.forward, Cell.Brown, closed: false);
        }

        /// <summary>넓은 챙 + 뒤로 꺾인 뾰족 원뿔 + 띠 + 버클.</summary>
        private static void BuildWitchHat(MeshBuilder mb)
        {
            var origin = new Vector3(0f, 0.97f, -0.05f);
            var tilt = Quaternion.AngleAxis(-8f, Vector3.right); // 뒤로 젖힘
            Vector3 Place(Vector3 local)
            {
                // 높이 0.5 위부터 뒤로 휜다.
                float bend = Mathf.Max(0f, local.y - 0.5f);
                local.z -= bend * bend * 0.9f;
                local.y -= bend * bend * 0.25f;
                return origin + tilt * local;
            }

            // 챙(단면을 반시계로: 안쪽 아래 → 바깥 아래 → 바깥 위 → 안쪽 위)
            mb.Lathe(new[] { new Vector2(0.58f, -0.01f), new Vector2(1.02f, -0.09f), new Vector2(1.02f, -0.05f), new Vector2(0.58f, 0.03f) },
                24, Place, Cell.Navy, closed: true);
            // 원뿔
            mb.Lathe(new[]
            {
                new Vector2(0.63f, 0f), new Vector2(0.55f, 0.22f), new Vector2(0.42f, 0.5f), new Vector2(0.27f, 0.8f),
                new Vector2(0.13f, 1.05f), new Vector2(0f, 1.25f),
            }, 16, Place, Cell.Navy, closed: false);
            // 띠
            mb.Lathe(new[] { new Vector2(0.645f, 0.02f), new Vector2(0.6f, 0.15f) }, 16, Place, Cell.Purple, closed: false);
            // 버클(앞)
            var c = Place(new Vector3(0f, 0.085f, 0.635f));
            mb.Box(c, tilt * Vector3.right * 0.16f, tilt * Vector3.up * 0.13f, tilt * Vector3.forward * 0.04f, Cell.Gold);
        }

        /// <summary>오른쪽으로 기운 납작한 베레모 + 꼭지.</summary>
        private static void BuildBeret(MeshBuilder mb)
        {
            var origin = new Vector3(0f, 0.95f, -0.05f);
            var tilt = Quaternion.AngleAxis(-12f, Vector3.forward) * Quaternion.AngleAxis(-6f, Vector3.right);
            Vector3 Place(Vector3 local) => origin + tilt * local;

            mb.Lathe(new[]
            {
                new Vector2(0.64f, 0f), new Vector2(0.74f, 0.08f), new Vector2(0.81f, 0.17f), new Vector2(0.79f, 0.25f),
                new Vector2(0.63f, 0.33f), new Vector2(0.36f, 0.39f), new Vector2(0f, 0.41f),
            }, 20, Place, Cell.DarkRed, closed: false);
            mb.Lathe(new[] { new Vector2(0.035f, 0.38f), new Vector2(0.03f, 0.47f), new Vector2(0f, 0.48f) }, 6, Place, Cell.DarkRed, closed: false);
        }

        // ───────────────────────── 메시 빌더 ─────────────────────────

        /// <summary>면마다 법선을 따로 두는 로우폴리 메시. 각 면은 바깥 방향 힌트로 감는 방향을 맞춘다.</summary>
        private sealed class MeshBuilder
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector3> normals = new();
            private readonly List<Vector2> uvs = new();
            private readonly List<int> triangles = new();

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Cell cell, Vector3 outward)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) return;
                if (Vector3.Dot(n, outward) < 0f)
                {
                    (b, c) = (c, b);
                    n = -n;
                }
                n.Normalize();
                var uv = CellUv(cell);
                foreach (var v in new[] { a, b, c })
                {
                    triangles.Add(vertices.Count);
                    vertices.Add(v);
                    normals.Add(n);
                    uvs.Add(uv);
                }
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Cell cell, Vector3 outward)
            {
                Tri(a, b, c, cell, outward);
                Tri(a, c, d, cell, outward);
            }

            /// <summary>볼록한 육면체. 0~3 = 한쪽 면 둘레, 4~7 = 맞은편 면 둘레(같은 순서).</summary>
            public void Hexa(Vector3[] c, Cell cell)
            {
                var center = Vector3.zero;
                foreach (var v in c) center += v;
                center /= c.Length;
                void Face(int i0, int i1, int i2, int i3) =>
                    Quad(c[i0], c[i1], c[i2], c[i3], cell, (c[i0] + c[i1] + c[i2] + c[i3]) * 0.25f - center);
                Face(0, 1, 2, 3);
                Face(4, 5, 6, 7);
                Face(0, 1, 5, 4);
                Face(1, 2, 6, 5);
                Face(2, 3, 7, 6);
                Face(3, 0, 4, 7);
            }

            /// <summary>center 를 중심으로 반축 벡터 x·y·z 의 상자(축은 서로 수직이 아니어도 된다).</summary>
            public void Box(Vector3 center, Vector3 x, Vector3 y, Vector3 z, Cell cell)
            {
                x *= 0.5f; y *= 0.5f; z *= 0.5f;
                Hexa(new[]
                {
                    center - x - y - z, center + x - y - z, center + x + y - z, center - x + y - z,
                    center - x - y + z, center + x - y + z, center + x + y + z, center - x + y + z,
                }, cell);
            }

            public void Pyramid(Vector3[] baseCorners, Vector3 apex, Cell cell)
            {
                var center = apex;
                foreach (var v in baseCorners) center += v;
                center /= baseCorners.Length + 1;
                int n = baseCorners.Length;
                var baseCenter = Vector3.zero;
                foreach (var v in baseCorners) baseCenter += v;
                baseCenter /= n;
                for (int i = 0; i < n; i++)
                {
                    var a = baseCorners[i];
                    var b = baseCorners[(i + 1) % n];
                    Tri(a, b, apex, cell, (a + b + apex) / 3f - center);
                    Tri(a, b, baseCenter, cell, baseCenter - apex);
                }
            }

            /// <summary>중심에서 ±a, ±b, ±c 꼭짓점 6개의 팔면체(꽃잎·꽃술·잎).</summary>
            public void Octahedron(Vector3 center, Vector3 a, Vector3 b, Vector3 c, Cell cell)
            {
                var ring = new[] { center + b, center + c, center - b, center - c };
                foreach (var tip in new[] { center + a, center - a })
                {
                    for (int i = 0; i < 4; i++)
                    {
                        var p = ring[i];
                        var q = ring[(i + 1) % 4];
                        Tri(p, q, tip, cell, (p + q + tip) / 3f - center);
                    }
                }
            }

            /// <summary>
            /// 단면(r, y)을 y 축으로 돌린 회전체. 단면은 안쪽이 왼쪽에 오도록(반시계) 준다 — 그래야 바깥 방향 계산이 맞는다.
            /// place 는 로컬 점 → 머리 좌표(휘기·기울이기 포함).
            /// </summary>
            public void Lathe(IReadOnlyList<Vector2> profile, int segments, Func<Vector3, Vector3> place, Cell cell, bool closed)
            {
                int count = closed ? profile.Count : profile.Count - 1;
                for (int s = 0; s < segments; s++)
                {
                    float a0 = s * Mathf.PI * 2f / segments;
                    float a1 = (s + 1) * Mathf.PI * 2f / segments;
                    float am = (a0 + a1) * 0.5f;
                    for (int i = 0; i < count; i++)
                    {
                        var p0 = profile[i];
                        var p1 = profile[(i + 1) % profile.Count];
                        Vector3 L(Vector2 p, float a) => new(p.x * Mathf.Sin(a), p.y, p.x * Mathf.Cos(a));
                        var out2 = new Vector2(p1.y - p0.y, -(p1.x - p0.x));
                        var midLocal = L((p0 + p1) * 0.5f, am);
                        var outLocal = new Vector3(out2.x * Mathf.Sin(am), out2.y, out2.x * Mathf.Cos(am)).normalized;
                        var outward = place(midLocal + outLocal * 0.01f) - place(midLocal);
                        Quad(place(L(p0, a0)), place(L(p0, a1)), place(L(p1, a1)), place(L(p1, a0)), cell, outward);
                    }
                }
            }

            /// <summary>
            /// 경로를 따라가는 관. 단면은 sides 각형, 반지름 radiusN(경로 옆 방향)·radiusB(hint 쪽).
            /// hint 는 단면 방향을 잡는 기준(경로와 나란하지 않게). 열린 관은 끝을 막는다.
            /// </summary>
            public void Tube(IReadOnlyList<Vector3> path, float radiusN, float radiusB, int sides, Vector3 hint, Cell cell, bool closed)
            {
                int n = path.Count;
                var rings = new Vector3[n][];
                for (int i = 0; i < n; i++)
                {
                    Vector3 prev = closed ? path[(i - 1 + n) % n] : path[Mathf.Max(i - 1, 0)];
                    Vector3 next = closed ? path[(i + 1) % n] : path[Mathf.Min(i + 1, n - 1)];
                    var tangent = (next - prev).normalized;
                    var nAxis = Vector3.Cross(tangent, hint).normalized;
                    var bAxis = Vector3.Cross(nAxis, tangent).normalized;
                    rings[i] = new Vector3[sides];
                    for (int k = 0; k < sides; k++)
                    {
                        float a = (k + 0.5f) * Mathf.PI * 2f / sides;
                        rings[i][k] = path[i] + nAxis * (Mathf.Cos(a) * radiusN) + bAxis * (Mathf.Sin(a) * radiusB);
                    }
                }

                int segmentsCount = closed ? n : n - 1;
                for (int i = 0; i < segmentsCount; i++)
                {
                    var r0 = rings[i];
                    var r1 = rings[(i + 1) % n];
                    var mid = (path[i] + path[(i + 1) % n]) * 0.5f;
                    for (int k = 0; k < sides; k++)
                    {
                        int k1 = (k + 1) % sides;
                        var faceMid = (r0[k] + r0[k1] + r1[k] + r1[k1]) * 0.25f;
                        Quad(r0[k], r0[k1], r1[k1], r1[k], cell, faceMid - mid);
                    }
                }
                if (closed) return;
                Cap(rings[0], path[0], path[0] - path[1], cell);
                Cap(rings[n - 1], path[n - 1], path[n - 1] - path[n - 2], cell);
            }

            private void Cap(Vector3[] ring, Vector3 center, Vector3 outward, Cell cell)
            {
                for (int k = 0; k < ring.Length; k++) Tri(ring[k], ring[(k + 1) % ring.Length], center, cell, outward);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
