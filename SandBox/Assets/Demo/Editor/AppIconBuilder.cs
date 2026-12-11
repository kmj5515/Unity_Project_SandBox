using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Demo.Editor
{
    /// <summary>
    /// 앱 아이콘(Assets/Demo/Art/Icon/AppIcon.png)을 코드로 그려 저장하고 기본·Standalone 아이콘으로 지정한다. 다시 실행하면 덮어쓴다.
    /// 그림: 둥근 사각 배지 안에 해 질 녘 하늘, 초승달, 겹친 언덕, 창문에 불 켜진 작은 집, 내리는 눈.
    /// 일괄 실행: -executeMethod Demo.Editor.AppIconBuilder.Build
    /// </summary>
    public static class AppIconBuilder
    {
        public const string IconFolder = "Assets/Demo/Art/Icon";
        public const string IconPath = IconFolder + "/AppIcon.png";
        public const int IconSize = 1024;

        // 팔레트(sRGB)
        private static readonly Color SkyTop = new Color32(36, 38, 92, 255);
        private static readonly Color SkyMid = new Color32(118, 82, 140, 255);
        private static readonly Color SkyHorizon = new Color32(246, 158, 128, 255);
        private static readonly Color MoonColor = new Color32(255, 242, 204, 255);
        private static readonly Color FarHill = new Color32(84, 92, 150, 255);
        private static readonly Color BackHill = new Color32(66, 116, 140, 255);
        private static readonly Color SnowHillTop = new Color32(240, 244, 252, 255);
        private static readonly Color SnowHillBottom = new Color32(196, 206, 236, 255);
        private static readonly Color Wall = new Color32(206, 120, 88, 255);
        private static readonly Color Roof = new Color32(122, 50, 72, 255);
        private static readonly Color Snow = new Color32(250, 252, 255, 255);
        private static readonly Color Door = new Color32(86, 46, 50, 255);
        private static readonly Color WindowLight = new Color32(255, 214, 102, 255);
        private static readonly Color WindowFrame = new Color32(150, 72, 58, 255);
        private static readonly Color Glow = new Color32(255, 200, 110, 255);

        // 눈송이 위치(0~1, 아래가 0). 집·달과 겹치지 않게 손으로 배치.
        private static readonly Vector2[] Flakes =
        {
            new(0.17f, 0.80f), new(0.30f, 0.88f), new(0.44f, 0.76f), new(0.56f, 0.90f),
            new(0.13f, 0.62f), new(0.26f, 0.70f), new(0.56f, 0.64f), new(0.86f, 0.52f),
            new(0.70f, 0.50f), new(0.18f, 0.48f), new(0.82f, 0.34f), new(0.64f, 0.40f),
            new(0.90f, 0.70f), new(0.38f, 0.68f), new(0.12f, 0.34f), new(0.64f, 0.31f),
        };

        [MenuItem("Tools/Demo/앱 아이콘 만들기")]
        private static void BuildFromMenu()
        {
            Build();
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon != null) EditorGUIUtility.PingObject(icon);
        }

        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Demo/Art")) AssetDatabase.CreateFolder("Assets/Demo", "Art");
            if (!AssetDatabase.IsValidFolder(IconFolder)) AssetDatabase.CreateFolder("Assets/Demo/Art", "Icon");

            var tex = CreateTexture(IconSize);
            try
            {
                File.WriteAllBytes(IconPath, tex.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }

            AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);
            ConfigureImporter(IconPath);

            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null)
            {
                Debug.LogError($"[AppIcon] 아이콘을 불러오지 못했습니다: {IconPath}");
                return;
            }

            AssignIcons(icon);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AppIcon] 앱 아이콘을 만들고 지정했습니다: {IconPath}");
        }

        /// <summary>그림을 담은 텍스처(RGBA32, sRGB, 밉맵 없음)를 만든다. 호출한 쪽에서 파괴한다.</summary>
        public static Texture2D CreateTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                name = "AppIcon",
                wrapMode = TextureWrapMode.Clamp,
            };
            tex.SetPixels32(Draw(size));
            tex.Apply(false);
            return tex;
        }

        /// <summary>size×size 아이콘 픽셀(아래 행부터, 직선 알파). 배지 바깥은 투명.</summary>
        public static Color32[] Draw(int size)
        {
            var pixels = new Color32[size * size];
            float aa = 1f / size;
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    pixels[y * size + x] = Shade(u, v, aa);
                }
            }
            return pixels;
        }

        // 한 픽셀의 색. 뒤에서 앞으로 겹쳐 칠한다.
        private static Color32 Shade(float u, float v, float aa)
        {
            var p = new Vector2(u, v);
            float badge = RoundedBox(p - new Vector2(0.5f, 0.5f), new Vector2(0.47f, 0.47f), 0.21f);
            float alpha = Cover(badge, aa);
            if (alpha <= 0f) return new Color32(0, 0, 0, 0);

            // 하늘: 위는 남보라, 지평선 쪽은 살구색
            float t = Mathf.InverseLerp(0.30f, 0.97f, v);
            var c = t > 0.5f
                ? Color.Lerp(SkyMid, SkyTop, (t - 0.5f) * 2f)
                : Color.Lerp(SkyHorizon, SkyMid, t * 2f);

            // 달: 은은한 빛무리 + 초승달
            var moonCenter = new Vector2(0.70f, 0.73f);
            float moonDisc = Circle(p - moonCenter, 0.13f);
            c = Color.Lerp(c, MoonColor, 0.22f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Max(moonDisc, 0f) / 0.10f)));
            float moon = Mathf.Max(moonDisc, -Circle(p - new Vector2(0.765f, 0.785f), 0.11f));
            c = Color.Lerp(c, MoonColor, Cover(moon, aa));

            // 먼 언덕 → 가까운 언덕
            c = Color.Lerp(c, FarHill, Cover(Hill(u, v, 0.45f, 0.045f, 1.3f, 0.15f), aa));
            c = Color.Lerp(c, BackHill, Cover(Hill(u, v, 0.36f, 0.055f, 0.9f, 0.62f), aa));

            // 창문 영역(불빛 번짐은 맨 뒤에 더한다)
            var windowCenter = new Vector2(0.345f, 0.375f);
            float windowBox = RoundedBox(p - windowCenter, new Vector2(0.048f, 0.048f), 0.012f);

            // 굴뚝(지붕 뒤)
            c = Color.Lerp(c, WindowFrame, Cover(RoundedBox(p - new Vector2(0.495f, 0.565f), new Vector2(0.026f, 0.045f), 0.006f), aa));
            c = Color.Lerp(c, Snow, Cover(RoundedBox(p - new Vector2(0.495f, 0.612f), new Vector2(0.034f, 0.014f), 0.012f), aa));

            // 집 벽·문·창문
            c = Color.Lerp(c, Wall, Cover(RoundedBox(p - new Vector2(0.40f, 0.35f), new Vector2(0.125f, 0.10f), 0.01f), aa));
            c = Color.Lerp(c, Door, Cover(RoundedBox(p - new Vector2(0.465f, 0.33f), new Vector2(0.036f, 0.065f), 0.014f), aa));
            c = Color.Lerp(c, WindowFrame, Cover(windowBox - 0.012f, aa));
            c = Color.Lerp(c, WindowLight, Cover(windowBox, aa));
            float mullion = Mathf.Min(Mathf.Abs(u - windowCenter.x), Mathf.Abs(v - windowCenter.y)) - 0.006f;
            c = Color.Lerp(c, WindowFrame, Cover(Mathf.Max(mullion, windowBox), aa));

            // 지붕 + 눈 덮인 윗부분
            float roof = Roof3(p);
            c = Color.Lerp(c, Roof, Cover(roof, aa));
            float capLine = 0.535f + 0.012f * Mathf.Sin(u * 70f);
            c = Color.Lerp(c, Snow, Cover(Mathf.Max(roof, capLine - v), aa));

            // 눈 덮인 앞 언덕(집 밑동을 덮는다) + 창문 불빛이 비친 자리
            float front = Hill(u, v, 0.265f, 0.04f, 0.9f, 0.85f);
            var snowGround = Color.Lerp(SnowHillBottom, SnowHillTop, Mathf.InverseLerp(0.03f, 0.30f, v));
            float lit = 1f - Mathf.SmoothStep(0f, 1f, (p - new Vector2(0.36f, 0.27f)).magnitude / 0.22f);
            snowGround = Color.Lerp(snowGround, Glow, 0.25f * lit);
            c = Color.Lerp(c, snowGround, Cover(front, aa));

            // 창문 주변 빛무리
            float halo = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Max(windowBox, 0f) / 0.07f);
            c = Color.Lerp(c, Glow, 0.18f * halo);

            // 내리는 눈
            for (int i = 0; i < Flakes.Length; i++)
                c = Color.Lerp(c, Snow, 0.92f * Cover(Circle(p - Flakes[i], 0.0105f), aa));

            // 배지 안쪽 테두리를 살짝 밝게(어두운 배경에서도 윤곽이 보이게)
            float rim = Mathf.Abs(badge + 0.008f) - 0.006f;
            c = Color.Lerp(c, Color.white, 0.14f * Cover(rim, aa));

            c.a = alpha;
            return c;
        }

        // 지붕 삼각형: 세 반평면의 교집합(꼭짓점 0.40,0.62 / 밑변 y=0.44, x 0.22~0.58, 45도 경사)
        private static float Roof3(Vector2 p)
        {
            const float invSqrt2 = 0.70710678f;
            float bottom = 0.44f - p.y;
            float left = (-(p.x - 0.22f) + (p.y - 0.44f)) * invSqrt2;
            float right = ((p.x - 0.58f) + (p.y - 0.44f)) * invSqrt2;
            return Mathf.Max(bottom, Mathf.Max(left, right));
        }

        // 사인 언덕의 근사 부호 거리(안쪽이 음수)
        private static float Hill(float u, float v, float baseY, float amp, float freq, float phase)
        {
            float w = 2f * Mathf.PI * freq;
            float h = baseY + amp * Mathf.Sin(w * u + phase * 2f * Mathf.PI);
            float slope = amp * w * Mathf.Cos(w * u + phase * 2f * Mathf.PI);
            return (v - h) / Mathf.Sqrt(1f + slope * slope);
        }

        private static float Circle(Vector2 p, float r) => p.magnitude - r;

        private static float RoundedBox(Vector2 p, Vector2 half, float r)
        {
            float qx = Mathf.Abs(p.x) - half.x + r;
            float qy = Mathf.Abs(p.y) - half.y + r;
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        // 부호 거리 → 픽셀 덮임 비율(경계 1픽셀 폭 smoothstep)
        private static float Cover(float d, float aa) => 1f - Mathf.SmoothStep(0f, 1f, d / aa + 0.5f);

        private static void ConfigureImporter(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = IconSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        // 기본 아이콘(Unknown) + Standalone 모든 크기 슬롯에 같은 텍스처를 넣는다.
        private static void AssignIcons(Texture2D icon)
        {
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);

            int count = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Any).Length;
            var icons = new Texture2D[count];
            for (int i = 0; i < count; i++) icons[i] = icon;
            if (count > 0) PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons, IconKind.Any);
        }
    }
}
