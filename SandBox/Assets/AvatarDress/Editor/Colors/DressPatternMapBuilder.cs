using UnityEditor;
using UnityEngine;

namespace AvatarDress.Editor
{
    /// <summary>
    /// 무늬용 위치·법선 맵을 굽는다. 아이템 메시의 UV 공간에 삼각형을 그려, 텍셀마다
    /// 기본 자세의 위치(기준 Transform 공간, 미터)와 법선을 적는다. 셰이더는 이 값으로 삼면 투영해 무늬를 그린다.
    ///  - 위치 맵: RGBAHalf(xyz = 위치, a = 1 덮임)
    ///  - 법선 맵: RGBA32(xyz = 법선 × 0.5 + 0.5)
    /// UV 섬 가장자리에서 쌍선형 보간이 바깥 텍셀을 읽어도 되도록 덮인 값을 바깥으로 몇 텍셀 번지게 한다.
    /// 밉맵은 만들지 않는다(서로 다른 섬의 위치가 섞이면 무늬가 깨진다).
    /// </summary>
    public static class DressPatternMapBuilder
    {
        private const int Dilate = 4;

        /// <summary>
        /// renderer 메시로 맵을 굽고 material 에 넣는다. space 는 위치를 잴 기준(보통 아바타/아이템 루트).
        /// size 는 맵 한 변(보통 베이스 맵과 같게). 실패하면 false.
        /// </summary>
        public static bool Build(Renderer renderer, Transform space, Material material, int size,
            string positionPath, string normalPath)
        {
            var mesh = renderer switch
            {
                SkinnedMeshRenderer smr => smr.sharedMesh,
                MeshRenderer mr when mr.TryGetComponent(out MeshFilter filter) => filter.sharedMesh,
                _ => null,
            };
            if (mesh == null || material == null || mesh.uv.Length == 0)
            {
                Debug.LogError($"[AvatarDress] 무늬 맵: '{renderer.name}' 의 메시·UV·머티리얼이 없습니다.", renderer);
                return false;
            }

            var toSpace = space.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var uvs = mesh.uv;
            var tris = mesh.triangles;

            var position = new Vector3[size * size];
            var normal = new Vector3[size * size];
            var covered = new bool[size * size];

            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                var p0 = toSpace.MultiplyPoint3x4(vertices[i0]);
                var p1 = toSpace.MultiplyPoint3x4(vertices[i1]);
                var p2 = toSpace.MultiplyPoint3x4(vertices[i2]);
                var face = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                Vector3 n0 = face, n1 = face, n2 = face;
                if (normals.Length == vertices.Length)
                {
                    n0 = toSpace.MultiplyVector(normals[i0]).normalized;
                    n1 = toSpace.MultiplyVector(normals[i1]).normalized;
                    n2 = toSpace.MultiplyVector(normals[i2]).normalized;
                }

                var a = uvs[i0] * size;
                var b = uvs[i1] * size;
                var c = uvs[i2] * size;
                float area = Edge(a, b, c);
                if (Mathf.Abs(area) < 1e-6f) continue;

                int minX = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)));
                int maxX = Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)));
                int minY = Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)));
                int maxY = Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)));
                for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float w0 = Edge(b, c, p) / area, w1 = Edge(c, a, p) / area, w2 = Edge(a, b, p) / area;
                    const float slack = -0.02f;
                    if (w0 < slack || w1 < slack || w2 < slack) continue;
                    int wx = ((x % size) + size) % size;
                    int wy = ((y % size) + size) % size;
                    int index = wy * size + wx;
                    position[index] = p0 * w0 + p1 * w1 + p2 * w2;
                    normal[index] = (n0 * w0 + n1 * w1 + n2 * w2).normalized;
                    covered[index] = true;
                }
            }

            Spread(position, normal, covered, size, Dilate);

            var posPixels = new Color[size * size];
            var nrmPixels = new Color32[size * size];
            for (int i = 0; i < posPixels.Length; i++)
            {
                var p = position[i];
                var n = normal[i];
                posPixels[i] = new Color(p.x, p.y, p.z, covered[i] ? 1f : 0f);
                nrmPixels[i] = new Color32(ToByte(n.x), ToByte(n.y), ToByte(n.z), 255);
            }

            var posTex = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true)
            {
                name = System.IO.Path.GetFileNameWithoutExtension(positionPath),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            posTex.SetPixels(posPixels);
            posTex.Apply(false);
            var nrmTex = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            {
                name = System.IO.Path.GetFileNameWithoutExtension(normalPath),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            nrmTex.SetPixels32(nrmPixels);
            nrmTex.Apply(false);

            var savedPos = SaveTexture(posTex, positionPath);
            var savedNrm = SaveTexture(nrmTex, normalPath);
            material.SetTexture(DressPatterns.PositionMapName, savedPos);
            material.SetTexture(DressPatterns.NormalMapName, savedNrm);
            material.SetVector(DressPatterns.PatternId, Vector4.zero);
            material.SetColor(DressPatterns.ColorId, DressPatterns.DefaultColor);
            EditorUtility.SetDirty(material);
            return true;
        }

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt((v * 0.5f + 0.5f) * 255f), 0, 255);

        private static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        /// <summary>덮이지 않은 텍셀을 덮인 이웃의 평균으로 한 겹씩 채운다.</summary>
        private static void Spread(Vector3[] position, Vector3[] normal, bool[] covered, int size, int rings)
        {
            var filled = (bool[])covered.Clone();
            for (int ring = 0; ring < rings; ring++)
            {
                var next = (bool[])filled.Clone();
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int index = y * size + x;
                    if (filled[index]) continue;
                    Vector3 p = Vector3.zero, n = Vector3.zero;
                    int count = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= size || ny >= size) continue;
                        int ni = ny * size + nx;
                        if (!filled[ni]) continue;
                        p += position[ni];
                        n += normal[ni];
                        count++;
                    }
                    if (count == 0) continue;
                    position[index] = p / count;
                    normal[index] = n.normalized;
                    next[index] = true;
                }
                filled = next;
            }
        }

        /// <summary>맵은 머티리얼만 참조하고 매번 다시 넣으므로 GUID 를 지킬 필요 없이 새로 만든다.</summary>
        private static Texture2D SaveTexture(Texture2D texture, string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }
    }
}
