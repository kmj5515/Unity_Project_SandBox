using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AvatarDress.Editor
{
    /// <summary>
    /// 평면 색 아틀라스를 쓰는 아이템에서 색 마스크와 재색칠 머티리얼을 자동으로 만든다.
    ///
    /// 1) 아이템 메시가 덮는 UV 영역의 텍셀만 모은다(같은 텍스처를 쓰는 다른 아이템 색은 섞이지 않음).
    /// 2) 비슷한 색끼리 묶고, 넓은 순서로 최대 3개를 색 채널로 고른다(메인·보조·포인트).
    /// 3) 각 텍셀을 가장 가까운 색 묶음에 배정해 마스크 PNG(R·G·B = 채널 1·2·3)를 쓴다.
    ///    채널로 뽑히지 않은 작은 색(4번째 이하)은 마스크 0 → 원본 그대로.
    /// 4) 원래 머티리얼을 복사해 셰이더만 "AvatarDress/Dress Lit" 로 바꾸고 마스크·원래색을 넣는다.
    ///    Dress Lit 은 URP Lit 과 속성 이름이 같아 텍스처·매끄러움 등은 그대로 옮겨진다.
    /// 같은 경로로 다시 만들면 덮어쓴다(GUID 유지).
    /// </summary>
    public static class DressColorMaskBuilder
    {
        public const string ShaderName = "AvatarDress/Dress Lit";

        /// <summary>
        /// 같은 색으로 볼 거리(sRGB 0~255 유클리드). 압축·안티앨리어싱 오차와 텍스처에 그려진 명암(같은 남색의 밝은/어두운 면)을 한 채널로 묶는다.
        /// 명암은 재색칠 공식(밝기 비율)이 그대로 살린다. 흰색과 연회색(≈45) 처럼 디자인상 다른 색은 나뉜다.
        /// </summary>
        private const float MergeDistance = 40f;
        /// <summary>메시 영역에서 이 비율보다 좁은 색은 채널로 뽑지 않는다(외곽선·작은 장식).</summary>
        private const float MinShare = 0.03f;
        /// <summary>UV 섬 가장자리에서 밉맵·쌍선형 보간이 바깥을 읽어도 되도록 마스크를 넓히는 픽셀 수.</summary>
        private const int Dilate = 2;

        private static readonly string[] ChannelNames = { "메인", "보조", "포인트" };

        public readonly struct Result
        {
            public readonly Material Material;
            public readonly DressColorChannel[] Channels;

            public Result(Material material, DressColorChannel[] channels)
            {
                Material = material;
                Channels = channels;
            }
        }

        /// <summary>
        /// renderer 의 메시·첫 머티리얼로 마스크와 머티리얼을 만든다. 실패하면 Material 이 null.
        /// maskPath/materialPath 는 Assets/ 로 시작하는 저장 경로.
        /// </summary>
        public static Result Build(Renderer renderer, string maskPath, string materialPath)
        {
            var mesh = GetMesh(renderer);
            var source = renderer.sharedMaterial;
            var shader = Shader.Find(ShaderName);
            if (mesh == null || source == null || shader == null)
            {
                Debug.LogError($"[AvatarDress] 색 마스크: '{renderer.name}' 의 메시/머티리얼 또는 셰이더 '{ShaderName}' 가 없습니다.", renderer);
                return default;
            }

            var baseMap = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") as Texture2D : null;
            if (baseMap == null)
            {
                Debug.LogWarning($"[AvatarDress] 색 마스크: '{source.name}' 에 _BaseMap 이 없어 색 채널 없이 둡니다.", source);
                return default;
            }

            var pixels = ReadPixels(baseMap, out int width, out int height);
            var covered = Rasterize(mesh, width, height);
            var clusters = Cluster(pixels, covered);
            int coveredCount = 0;
            foreach (var c in covered) if (c) coveredCount++;

            // 넓은 순서로 최대 3개.
            var channels = new List<int>();
            for (int i = 0; i < clusters.Count && channels.Count < DressColors.MaxChannels; i++)
            {
                if (clusters[i].Count < coveredCount * MinShare) break;
                channels.Add(i);
            }

            var dilated = DilateMask(covered, width, height, Dilate);
            var mask = new Color32[pixels.Length];
            for (int p = 0; p < pixels.Length; p++)
            {
                if (!dilated[p]) continue;
                int nearest = Nearest(clusters, pixels[p]);
                int channel = channels.IndexOf(nearest);
                if (channel < 0) continue;
                mask[p] = new Color32(channel == 0 ? (byte)255 : (byte)0, channel == 1 ? (byte)255 : (byte)0, channel == 2 ? (byte)255 : (byte)0, 255);
            }

            var maskTexture = WriteMask(mask, width, height, maskPath, baseMap);
            var material = WriteMaterial(source, shader, materialPath, maskTexture, clusters, channels);

            var result = new DressColorChannel[channels.Count];
            for (int i = 0; i < channels.Count; i++)
                result[i] = new DressColorChannel { Name = ChannelNames[i], DefaultColor = clusters[channels[i]].Color };
            return new Result(material, result);
        }

        /// <summary>렌더러들이 덮는 영역에서 가장 넓은 색 묶음의 색(예: 피부 기본색). 읽을 수 없으면 null.</summary>
        public static Color? DominantColor(IReadOnlyList<Renderer> renderers)
        {
            if (!TryReadRegion(renderers, out var pixels, out var covered, out _, out _, out _)) return null;
            var clusters = Cluster(pixels, covered);
            return clusters.Count > 0 ? clusters[0].Color : null;
        }

        /// <summary>
        /// 외형 색(피부 등) 한 가지용. 렌더러들(같은 머티리얼)이 덮는 영역 중 sourceColor 와 거리 tolerance 이내인 텍셀만 마스크 R 에 넣는다.
        /// 아이템 Build 와 달리 색을 묶지 않는다 — 그라데이션으로 칠한 피부도 한 채널이 되고, 텍스처에 그려진 눈·머리카락처럼 먼 색은 원본으로 남는다.
        /// sourceColor 를 여러 머티리얼에 똑같이 주면 같은 목표색에서 경계 색이 맞는다. 실패하면 null.
        /// </summary>
        public static Material BuildRegion(IReadOnlyList<Renderer> renderers, Color sourceColor, float tolerance,
            string maskPath, string materialPath)
        {
            var shader = Shader.Find(ShaderName);
            var source = renderers is { Count: > 0 } && renderers[0] != null ? renderers[0].sharedMaterial : null;
            if (shader == null || source == null)
            {
                Debug.LogError($"[AvatarDress] 색 영역: 머티리얼 또는 셰이더 '{ShaderName}' 가 없습니다.");
                return null;
            }
            if (!TryReadRegion(renderers, out var pixels, out var covered, out int width, out int height, out var baseMap)) return null;

            var reference = new Vector3(sourceColor.r * 255f, sourceColor.g * 255f, sourceColor.b * 255f);
            var inside = new bool[pixels.Length];
            for (int p = 0; p < pixels.Length; p++)
            {
                if (!covered[p]) continue;
                var c = pixels[p];
                inside[p] = Vector3.Distance(reference, new Vector3(c.r, c.g, c.b)) <= tolerance;
            }

            // 넓히기는 이미 피부인 텍셀 주변의 "덮인" 텍셀까지만 — 다른 색 영역을 먹지 않도록.
            var dilated = DilateMask(inside, width, height, Dilate);
            var mask = new Color32[pixels.Length];
            for (int p = 0; p < pixels.Length; p++)
            {
                bool on = inside[p] || (dilated[p] && !covered[p]);
                if (on) mask[p] = new Color32(255, 0, 0, 255);
            }

            var maskTexture = WriteMask(mask, width, height, maskPath, baseMap);
            var clusters = new List<ColorCluster> { new() { Center = reference, Count = 1 } };
            return WriteMaterial(source, shader, materialPath, maskTexture, clusters, new List<int> { 0 });
        }

        private static bool TryReadRegion(IReadOnlyList<Renderer> renderers, out Color32[] pixels, out bool[] covered,
            out int width, out int height, out Texture2D baseMap)
        {
            pixels = null; covered = null; width = height = 0; baseMap = null;
            if (renderers == null || renderers.Count == 0 || renderers[0] == null) return false;
            var material = renderers[0].sharedMaterial;
            baseMap = material != null && material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") as Texture2D : null;
            if (baseMap == null)
            {
                Debug.LogWarning($"[AvatarDress] 색 영역: '{renderers[0].name}' 의 머티리얼에 _BaseMap 이 없습니다.", renderers[0]);
                return false;
            }

            pixels = ReadPixels(baseMap, out width, out height);
            covered = new bool[width * height];
            foreach (var r in renderers)
            {
                var mesh = r != null ? GetMesh(r) : null;
                if (mesh == null) continue;
                var part = Rasterize(mesh, width, height);
                for (int i = 0; i < covered.Length; i++) covered[i] |= part[i];
            }
            return true;
        }

        private static Mesh GetMesh(Renderer renderer) => renderer switch
        {
            SkinnedMeshRenderer smr => smr.sharedMesh,
            MeshRenderer mr when mr.TryGetComponent(out MeshFilter filter) => filter.sharedMesh,
            _ => null,
        };

        // ───────────────────────── 텍스처 읽기 ─────────────────────────

        /// <summary>원본 텍스처의 sRGB 픽셀. PNG/JPG 는 파일을 그대로 읽어 압축 오차가 없고, 그 밖의 형식은 GPU 로 복사해 읽는다.</summary>
        private static Color32[] ReadPixels(Texture2D texture, out int width, out int height)
        {
            var path = AssetDatabase.GetAssetPath(texture);
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is ".png" or ".jpg" or ".jpeg")
            {
                var file = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    file.LoadImage(File.ReadAllBytes(path));
                    width = file.width;
                    height = file.height;
                    return file.GetPixels32();
                }
                finally
                {
                    Object.DestroyImmediate(file);
                }
            }

            width = texture.width;
            height = texture.height;
            var rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            try
            {
                Graphics.Blit(texture, rt);
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(copy);
            }
        }

        // ───────────────────────── UV 영역 ─────────────────────────

        /// <summary>메시 삼각형을 UV 공간에 그려 덮는 텍셀을 표시한다. UV 가 0~1 을 넘으면 반복(wrap)으로 접는다.</summary>
        private static bool[] Rasterize(Mesh mesh, int width, int height)
        {
            var covered = new bool[width * height];
            var uvs = mesh.uv;
            if (uvs.Length == 0) return covered;
            var tris = mesh.triangles;

            for (int t = 0; t < tris.Length; t += 3)
            {
                var a = Scale(uvs[tris[t]], width, height);
                var b = Scale(uvs[tris[t + 1]], width, height);
                var c = Scale(uvs[tris[t + 2]], width, height);
                int minX = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)));
                int maxX = Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)));
                int minY = Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)));
                int maxY = Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)));
                float area = Edge(a, b, c);
                bool degenerate = Mathf.Abs(area) < 1e-6f;

                for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    bool inside;
                    if (degenerate)
                    {
                        inside = (p - a).sqrMagnitude <= 1f;
                    }
                    else
                    {
                        float w0 = Edge(b, c, p) / area, w1 = Edge(c, a, p) / area, w2 = Edge(a, b, p) / area;
                        // 가는 삼각형이 텍셀 중심을 비켜가도 빠지지 않게 반 텍셀 정도 여유를 둔다.
                        const float slack = -0.02f;
                        inside = w0 >= slack && w1 >= slack && w2 >= slack;
                    }
                    if (!inside) continue;
                    int wx = ((x % width) + width) % width;
                    int wy = ((y % height) + height) % height;
                    covered[wy * width + wx] = true;
                }
            }
            return covered;
        }

        private static Vector2 Scale(Vector2 uv, int width, int height) => new(uv.x * width, uv.y * height);

        private static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        private static bool[] DilateMask(bool[] mask, int width, int height, int radius)
        {
            var result = (bool[])mask.Clone();
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!mask[y * width + x]) continue;
                for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    result[ny * width + nx] = true;
                }
            }
            return result;
        }

        // ───────────────────────── 색 묶기 ─────────────────────────

        private sealed class ColorCluster
        {
            public Vector3 Sum;
            public int Count;
            public Vector3 Center;
            public Color Color => new(Center.x / 255f, Center.y / 255f, Center.z / 255f, 1f);
        }

        /// <summary>덮인 텍셀의 색을 넓은 순서로 묶는다. 많은 색부터 기존 묶음에 가까우면 합치고 아니면 새 묶음.</summary>
        private static List<ColorCluster> Cluster(Color32[] pixels, bool[] covered)
        {
            var counts = new Dictionary<int, int>();
            for (int p = 0; p < pixels.Length; p++)
            {
                if (!covered[p]) continue;
                var c = pixels[p];
                int key = (c.r << 16) | (c.g << 8) | c.b;
                counts.TryGetValue(key, out int n);
                counts[key] = n + 1;
            }

            var unique = new List<KeyValuePair<int, int>>(counts);
            unique.Sort((x, y) => y.Value.CompareTo(x.Value));

            var clusters = new List<ColorCluster>();
            foreach (var (key, count) in unique)
            {
                var color = new Vector3((key >> 16) & 255, (key >> 8) & 255, key & 255);
                ColorCluster best = null;
                float bestDistance = MergeDistance;
                foreach (var cluster in clusters)
                {
                    float d = Vector3.Distance(cluster.Center, color);
                    if (d >= bestDistance) continue;
                    best = cluster;
                    bestDistance = d;
                }

                if (best == null)
                {
                    clusters.Add(new ColorCluster { Sum = color * count, Count = count, Center = color });
                    continue;
                }
                // 중심은 가장 많은 색(첫 색)에 고정한다 — 그 색이 곧 "원래색" 이라 텍스처 그대로 재현된다.
                best.Sum += color * count;
                best.Count += count;
            }

            clusters.Sort((x, y) => y.Count.CompareTo(x.Count));
            return clusters;
        }

        private static int Nearest(List<ColorCluster> clusters, Color32 c)
        {
            var color = new Vector3(c.r, c.g, c.b);
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < clusters.Count; i++)
            {
                float d = (clusters[i].Center - color).sqrMagnitude;
                if (d >= bestDistance) continue;
                best = i;
                bestDistance = d;
            }
            return best;
        }

        // ───────────────────────── 저장 ─────────────────────────

        private static Texture2D WriteMask(Color32[] mask, int width, int height, string path, Texture2D baseMap)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            try
            {
                texture.SetPixels32(mask);
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.sRGBTexture = false;       // 마스크는 색이 아니라 0/1 값
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.mipmapEnabled = true;      // 베이스 맵과 같은 밉 레벨에서 경계가 맞도록
                importer.wrapMode = baseMap.wrapMode;
                importer.filterMode = baseMap.filterMode;
                importer.textureCompression = TextureImporterCompression.Compressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material WriteMaterial(Material source, Shader shader, string path, Texture2D mask,
            List<ColorCluster> clusters, List<int> channels)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(source) { name = Path.GetFileNameWithoutExtension(path) };
                material.shader = shader;
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                // 덮어쓸 때도 원본 머티리얼 값에서 다시 시작한다(GUID 는 유지).
                material.shader = source.shader;
                material.CopyPropertiesFromMaterial(source);
                material.shader = shader;
            }

            material.SetTexture("_DressMask", mask);
            for (int i = 0; i < DressColors.MaxChannels; i++)
            {
                var color = i < channels.Count ? clusters[channels[i]].Color : Color.white;
                material.SetColor($"_DressSource{i + 1}", color);
                material.SetColor(DressColors.PropertyName(i), color);
            }
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
