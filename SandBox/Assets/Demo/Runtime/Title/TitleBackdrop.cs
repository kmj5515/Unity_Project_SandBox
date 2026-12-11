using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// 타이틀 배경을 코드로 그린다(이미지 없음). 밤에서 노을로 내려오는 하늘, 달, 반짝이는 별, 천천히 흐르는 구름,
    /// 겹친 언덕 실루엣과 창에 불이 켜진 작은 집. 가운데(메뉴 쪽)와 가장자리는 어둡게 눌러 글이 잘 읽히게 한다.
    /// 층을 넷으로 나눠(하늘 / 별·구름 / 땅 / 불빛·그늘) 움직이는 층만 다시 그린다. 나머지는 크기가 바뀔 때만 다시 만든다.
    /// 시간은 실제 시간(realtimeSinceStartup)이라 일시 정지(timeScale 0)에도 움직인다. 입력은 받지 않는다(pickingMode Ignore).
    /// </summary>
    [UxmlElement]
    public partial class TitleBackdrop : VisualElement
    {
        public const string UssClass = "title-backdrop";

        /// <summary>움직임 갱신 간격(ms). 약 30fps.</summary>
        public const int TickMs = 33;

        private const int StarCount = 110;
        private const int CloudCount = 5;
        private const int BlobsPerCloud = 4;
        private const int Segments = 20;
        private const int HillSamples = 64;
        private const float RefHeight = 1080f;
        private const float HouseU = 0.8f;
        private const int Seed = 5173;

        private struct SkyStop
        {
            public float V;
            public Color32 Color;
            public SkyStop(float v, Color32 color) { V = v; Color = color; }
        }

        private struct Hill
        {
            public float Base, A1, F1, P1, A2, F2, P2;
            public Color32 Color;
        }

        private struct Star
        {
            public float U, V, Radius, Alpha, Speed, Phase;
            public Color32 Color;
        }

        private struct Cloud
        {
            public float U, V, Scale, Speed;
            public Color32 Color;
        }

        private struct Blob
        {
            public float Dx, Dy, Rx, Ry;
            public byte Alpha;
        }

        // 위에서 아래로: 깊은 밤 → 남보라 → 지평선 노을
        private static readonly SkyStop[] Sky =
        {
            new(0.00f, new Color32(7, 9, 22, 255)),
            new(0.30f, new Color32(16, 20, 46, 255)),
            new(0.52f, new Color32(40, 36, 78, 255)),
            new(0.66f, new Color32(96, 62, 104, 255)),
            new(0.74f, new Color32(196, 112, 92, 255)),
            new(1.00f, new Color32(120, 64, 70, 255)),
        };

        // 먼 언덕부터. 높이는 화면 높이 비율(아래로 갈수록 큼).
        private static readonly Hill[] Hills =
        {
            new() { Base = 0.70f, A1 = 0.035f, F1 = 1.3f, P1 = 0.4f, A2 = 0.012f, F2 = 3.7f, P2 = 1.1f, Color = new Color32(52, 40, 74, 255) },
            new() { Base = 0.78f, A1 = 0.040f, F1 = 0.9f, P1 = 2.2f, A2 = 0.015f, F2 = 2.6f, P2 = 0.3f, Color = new Color32(32, 27, 52, 255) },
            new() { Base = 0.87f, A1 = 0.050f, F1 = 0.7f, P1 = 4.0f, A2 = 0.012f, F2 = 2.1f, P2 = 1.7f, Color = new Color32(17, 16, 30, 255) },
        };

        // 가운데 언덕 위 소나무(가로 위치, 높이 px@1080)
        private static readonly Vector2[] Pines =
        {
            new(0.07f, 46f), new(0.095f, 34f), new(0.12f, 40f), new(0.54f, 30f), new(0.565f, 42f), new(0.93f, 38f),
        };

        // 그늘: 가로(가장자리·가운데 메뉴 쪽이 어둡다) × 세로(위·아래가 어둡다). 값은 검정 불투명도.
        private static readonly Vector2[] ShadeColumns =
        {
            new(0.00f, 0.45f), new(0.18f, 0.12f), new(0.34f, 0.22f), new(0.50f, 0.50f), new(0.66f, 0.22f), new(0.82f, 0.12f), new(1.00f, 0.45f),
        };
        private static readonly Vector2[] ShadeRows = { new(0f, 0.30f), new(0.45f, 0.05f), new(1f, 0.40f) };

        private static readonly Color32 MoonColor = new(236, 230, 206, 255);
        private static readonly Color32 MoonGlow = new(200, 196, 230, 56);
        private static readonly Color32 WindowColor = new(255, 198, 112, 255);
        private static readonly Color32 WindowGlow = new(255, 160, 80, 70);
        private static readonly Color32 ShadeColor = new(4, 5, 10, 255);

        private static readonly Vector2[] Circle = BuildCircle(Segments);

        private readonly VisualElement motion;
        private readonly Star[] stars = new Star[StarCount];
        private readonly Cloud[] clouds = new Cloud[CloudCount];
        private readonly Blob[] blobs = new Blob[CloudCount * BlobsPerCloud];
        private readonly IVisualElementScheduledItem ticker;
        private bool animated = true;

        /// <summary>끄면 별·구름이 멈춘 한 장면으로 그린다.</summary>
        [UxmlAttribute]
        public bool Animated
        {
            get => animated;
            set
            {
                if (animated == value) return;
                animated = value;
                if (value) ticker.Resume();
                else ticker.Pause();
                motion.MarkDirtyRepaint();
            }
        }

        public TitleBackdrop()
        {
            AddToClassList(UssClass);
            pickingMode = PickingMode.Ignore;
            Fill(style);

            AddLayer(DrawSky);
            motion = AddLayer(DrawMotion);
            AddLayer(DrawLand);
            AddLayer(DrawLightAndShade);

            Generate();
            // 패널에 붙어 있을 때만 돈다(떨어지면 스케줄러가 멈추고 다시 붙으면 이어 간다).
            ticker = schedule.Execute(Tick).Every(TickMs);
        }

        private void Tick()
        {
            if (animated && resolvedStyle.display != DisplayStyle.None) motion.MarkDirtyRepaint();
        }

        private VisualElement AddLayer(Action<MeshGenerationContext> draw)
        {
            var layer = new VisualElement { pickingMode = PickingMode.Ignore };
            Fill(layer.style);
            layer.generateVisualContent += draw;
            Add(layer);
            return layer;
        }

        private static void Fill(IStyle s)
        {
            s.position = Position.Absolute;
            s.left = 0;
            s.top = 0;
            s.right = 0;
            s.bottom = 0;
        }

        // 별·구름 배치는 고정 시드로 한 번만 만든다(매번 같은 하늘).
        private void Generate()
        {
            var rng = new System.Random(Seed);
            float R() => (float)rng.NextDouble();

            Color32[] tints = { new(255, 255, 255, 255), new(200, 215, 255, 255), new(255, 236, 210, 255) };
            for (int i = 0; i < StarCount; i++)
            {
                float v = Mathf.Pow(R(), 1.5f) * 0.66f; // 위쪽에 더 많이
                bool bright = R() < 0.1f;
                stars[i] = new Star
                {
                    U = R(),
                    V = v,
                    Radius = bright ? 2.4f + R() * 0.8f : 1f + R() * 1.1f,
                    Alpha = (0.35f + R() * 0.6f) * Mathf.Pow(Mathf.Clamp01(1f - v / 0.7f), 0.7f), // 지평선 쪽은 흐리게
                    Speed = 0.6f + R() * 1.6f,
                    Phase = R() * Mathf.PI * 2f,
                    Color = tints[rng.Next(tints.Length)],
                };
            }

            for (int c = 0; c < CloudCount; c++)
            {
                float v = 0.10f + R() * 0.38f;
                // 높은 구름은 어둡고 낮은 구름은 노을빛을 받는다
                var color = Color32.Lerp(new Color32(70, 72, 112, 255), new Color32(176, 112, 132, 255), Mathf.InverseLerp(0.10f, 0.48f, v));
                clouds[c] = new Cloud { U = R(), V = v, Scale = 0.7f + R() * 0.6f, Speed = 5f + R() * 7f, Color = color };
                for (int b = 0; b < BlobsPerCloud; b++)
                {
                    float fromMiddle = Mathf.Abs(b - (BlobsPerCloud - 1) * 0.5f);
                    blobs[c * BlobsPerCloud + b] = new Blob
                    {
                        Dx = (b - (BlobsPerCloud - 1) * 0.5f) * 75f + (R() - 0.5f) * 40f,
                        Dy = (R() - 0.6f) * 20f - (fromMiddle < 1f ? 10f : 0f),
                        Rx = 110f + R() * 50f - fromMiddle * 15f,
                        Ry = 30f + R() * 14f,
                        Alpha = (byte)(26 + R() * 26),
                    };
                }
            }
        }

        // ───── 하늘(정적) ─────

        private static void DrawSky(MeshGenerationContext mgc)
        {
            var r = mgc.visualElement.contentRect;
            float w = r.width, h = r.height;
            if (w < 1f || h < 1f) return;

            var mesh = mgc.Allocate(Sky.Length * 2, (Sky.Length - 1) * 6);
            foreach (var stop in Sky)
            {
                mesh.SetNextVertex(V(0f, stop.V * h, stop.Color));
                mesh.SetNextVertex(V(w, stop.V * h, stop.Color));
            }
            for (int i = 0; i < Sky.Length - 1; i++) Quad(mesh, i * 2, i * 2 + 1, i * 2 + 3, i * 2 + 2);

            float s = h / RefHeight;
            var moon = new Vector2(w * 0.2f, h * 0.17f);
            mesh = mgc.Allocate(DiscVertices * 2, DiscIndices * 2);
            int v0 = 0;
            Disc(mesh, ref v0, moon, 120f * s, 120f * s, MoonGlow, 0.35f, 0.5f);
            // 달 원반: 바깥 1.5px만 투명으로 풀어 가장자리 계단을 없앤다
            float moonR = 17f * s + 1.5f;
            Disc(mesh, ref v0, moon, moonR, moonR, MoonColor, (moonR - 1.5f) / moonR, 1f);
        }

        // ───── 별·구름(움직임) ─────

        private void DrawMotion(MeshGenerationContext mgc)
        {
            var r = mgc.visualElement.contentRect;
            float w = r.width, h = r.height;
            if (w < 1f || h < 1f) return;
            double t = animated ? Time.realtimeSinceStartupAsDouble : 0.0;
            float s = h / RefHeight;

            var mesh = mgc.Allocate(StarCount * 4, StarCount * 6);
            for (int i = 0; i < StarCount; i++)
            {
                ref readonly var star = ref stars[i];
                float twinkle = animated ? 0.65f + 0.35f * Mathf.Sin((float)((t * star.Speed + star.Phase) % (Math.PI * 2.0))) : 1f;
                var color = star.Color;
                color.a = (byte)(255f * Mathf.Clamp01(star.Alpha * twinkle));
                float x = star.U * w, y = star.V * h, rad = star.Radius;
                int b = i * 4;
                mesh.SetNextVertex(V(x, y - rad, color));
                mesh.SetNextVertex(V(x + rad, y, color));
                mesh.SetNextVertex(V(x, y + rad, color));
                mesh.SetNextVertex(V(x - rad, y, color));
                Quad(mesh, b, b + 1, b + 2, b + 3);
            }

            mesh = mgc.Allocate(DiscVertices * blobs.Length, DiscIndices * blobs.Length);
            int v0 = 0;
            for (int c = 0; c < CloudCount; c++)
            {
                ref readonly var cloud = ref clouds[c];
                float k = cloud.Scale * s;
                float half = 300f * k;
                double span = w + half * 2f;
                float x = (float)((cloud.U * span + t * cloud.Speed * s) % span) - half;
                float y = cloud.V * h;
                for (int b = 0; b < BlobsPerCloud; b++)
                {
                    ref readonly var blob = ref blobs[c * BlobsPerCloud + b];
                    var color = cloud.Color;
                    color.a = blob.Alpha;
                    Disc(mesh, ref v0, new Vector2(x + blob.Dx * k, y + blob.Dy * k), blob.Rx * k, blob.Ry * k, color, 0.45f, 0.6f);
                }
            }
        }

        // ───── 땅(정적, Painter2D로 가장자리를 부드럽게) ─────

        private static void DrawLand(MeshGenerationContext mgc)
        {
            var r = mgc.visualElement.contentRect;
            float w = r.width, h = r.height;
            if (w < 1f || h < 1f) return;
            float s = h / RefHeight;
            var p = mgc.painter2D;

            for (int i = 0; i < Hills.Length; i++)
            {
                var hill = Hills[i];
                p.fillColor = hill.Color;
                p.BeginPath();
                p.MoveTo(new Vector2(0f, h));
                for (int k = 0; k <= HillSamples; k++)
                {
                    float u = k / (float)HillSamples;
                    p.LineTo(new Vector2(u * w, HillY(hill, u, h)));
                }
                p.LineTo(new Vector2(w, h));
                p.ClosePath();
                p.Fill();

                if (i == 1) DrawPines(p, hill, w, h, s);
            }

            DrawHouse(p, w, h, s);
        }

        private static void DrawPines(Painter2D p, Hill hill, float w, float h, float s)
        {
            p.fillColor = hill.Color;
            foreach (var pine in Pines)
            {
                float x = pine.x * w, ground = HillY(hill, pine.x, h) + 3f * s;
                float tall = pine.y * s, half = tall * 0.24f;
                p.BeginPath();
                p.MoveTo(new Vector2(x, ground - tall));
                p.LineTo(new Vector2(x + half * 0.8f, ground - tall * 0.5f));
                p.LineTo(new Vector2(x + half * 0.45f, ground - tall * 0.5f));
                p.LineTo(new Vector2(x + half, ground));
                p.LineTo(new Vector2(x - half, ground));
                p.LineTo(new Vector2(x - half * 0.45f, ground - tall * 0.5f));
                p.LineTo(new Vector2(x - half * 0.8f, ground - tall * 0.5f));
                p.ClosePath();
                p.Fill();
            }
        }

        // 가장 가까운 언덕 위의 집. 벽 아래는 언덕 속으로 묻어 비탈에서도 뜨지 않게 한다.
        private static void DrawHouse(Painter2D p, float w, float h, float s)
        {
            var near = Hills[Hills.Length - 1];
            var house = HouseLayout(w, h, s);
            float hw = house.Half, eave = 10f * s;

            p.fillColor = near.Color;
            p.BeginPath();
            p.MoveTo(new Vector2(house.X - hw, house.Base + 24f * s));
            p.LineTo(new Vector2(house.X - hw, house.WallTop));
            p.LineTo(new Vector2(house.X - hw - eave, house.WallTop));
            p.LineTo(new Vector2(house.X, house.WallTop - house.RoofH));
            p.LineTo(new Vector2(house.X + hw + eave, house.WallTop));
            p.LineTo(new Vector2(house.X + hw, house.WallTop));
            p.LineTo(new Vector2(house.X + hw, house.Base + 24f * s));
            p.ClosePath();
            p.Fill();

            // 굴뚝
            float cx0 = house.X + 22f * s, cx1 = house.X + 36f * s, cTop = house.WallTop - house.RoofH * 0.92f;
            p.BeginPath();
            p.MoveTo(new Vector2(cx0, house.WallTop));
            p.LineTo(new Vector2(cx0, cTop));
            p.LineTo(new Vector2(cx1, cTop));
            p.LineTo(new Vector2(cx1, house.WallTop));
            p.ClosePath();
            p.Fill();

            // 불 켜진 창(네 칸)
            var win = house.Window;
            p.fillColor = WindowColor;
            p.BeginPath();
            p.MoveTo(new Vector2(win.xMin, win.yMin));
            p.LineTo(new Vector2(win.xMax, win.yMin));
            p.LineTo(new Vector2(win.xMax, win.yMax));
            p.LineTo(new Vector2(win.xMin, win.yMax));
            p.ClosePath();
            p.Fill();
            p.strokeColor = near.Color;
            p.lineWidth = Mathf.Max(1f, 2.5f * s);
            p.BeginPath();
            p.MoveTo(new Vector2(win.center.x, win.yMin));
            p.LineTo(new Vector2(win.center.x, win.yMax));
            p.MoveTo(new Vector2(win.xMin, win.center.y));
            p.LineTo(new Vector2(win.xMax, win.center.y));
            p.Stroke();
        }

        // ───── 불빛·그늘(정적, 맨 위) ─────

        private static void DrawLightAndShade(MeshGenerationContext mgc)
        {
            var r = mgc.visualElement.contentRect;
            float w = r.width, h = r.height;
            if (w < 1f || h < 1f) return;
            float s = h / RefHeight;

            // 창 불빛 번짐
            var mesh = mgc.Allocate(DiscVertices, DiscIndices);
            int v0 = 0;
            Disc(mesh, ref v0, HouseLayout(w, h, s).Window.center, 95f * s, 75f * s, WindowGlow, 0.3f, 0.45f);

            // 그늘 격자: 가로·세로 값을 합친다(1 - (1-a)(1-b))
            int cols = ShadeColumns.Length, rows = ShadeRows.Length;
            mesh = mgc.Allocate(cols * rows, (cols - 1) * (rows - 1) * 6);
            foreach (var row in ShadeRows)
            {
                foreach (var col in ShadeColumns)
                {
                    var color = ShadeColor;
                    color.a = (byte)(255f * (1f - (1f - col.y) * (1f - row.y)));
                    mesh.SetNextVertex(V(col.x * w, row.x * h, color));
                }
            }
            for (int y = 0; y < rows - 1; y++)
            for (int x = 0; x < cols - 1; x++)
            {
                int tl = y * cols + x;
                Quad(mesh, tl, tl + 1, tl + cols + 1, tl + cols);
            }
        }

        // ───── 도우미 ─────

        private struct House
        {
            public float X, Base, WallTop, RoofH, Half;
            public Rect Window;
        }

        private static House HouseLayout(float w, float h, float s)
        {
            var near = Hills[Hills.Length - 1];
            float half = 55f * s, x = HouseU * w;
            float ground = Mathf.Max(HillY(near, (x - half) / w, h), HillY(near, (x + half) / w, h)) + 6f * s;
            float wallTop = ground - 64f * s;
            return new House
            {
                X = x,
                Base = ground,
                WallTop = wallTop,
                RoofH = 48f * s,
                Half = half,
                Window = new Rect(x - half * 0.62f, wallTop + 16f * s, 24f * s, 22f * s),
            };
        }

        private static float HillY(in Hill hill, float u, float h)
        {
            const float Tau = Mathf.PI * 2f;
            return h * (hill.Base - hill.A1 * Mathf.Sin(Tau * hill.F1 * u + hill.P1) - hill.A2 * Mathf.Sin(Tau * hill.F2 * u + hill.P2));
        }

        private static Vertex V(float x, float y, Color32 color) =>
            new() { position = new Vector3(x, y, Vertex.nearZ), tint = color };

        // 화면 좌표(아래로 +y)에서 시계 방향: a 왼위, b 오른위, c 오른아래, d 왼아래
        private static void Quad(MeshWriteData mesh, int a, int b, int c, int d)
        {
            mesh.SetNextIndex((ushort)a);
            mesh.SetNextIndex((ushort)b);
            mesh.SetNextIndex((ushort)c);
            mesh.SetNextIndex((ushort)a);
            mesh.SetNextIndex((ushort)c);
            mesh.SetNextIndex((ushort)d);
        }

        private const int DiscVertices = 1 + Segments * 2;
        private const int DiscIndices = Segments * 9;

        /// <summary>
        /// 부드러운 타원: 가운데 color → 안쪽 고리(innerAt 비율, 알파 innerAlpha 배) → 바깥 고리(알파 0).
        /// innerAlpha를 1로 두면 가장자리만 살짝 풀린 단단한 원(달)이 된다.
        /// </summary>
        private static void Disc(MeshWriteData mesh, ref int v0, Vector2 c, float rx, float ry, Color32 color, float innerAt, float innerAlpha)
        {
            var inner = color;
            inner.a = (byte)(color.a * innerAlpha);
            var outer = color;
            outer.a = 0;

            mesh.SetNextVertex(V(c.x, c.y, color));
            for (int i = 0; i < Segments; i++)
                mesh.SetNextVertex(V(c.x + Circle[i].x * rx * innerAt, c.y + Circle[i].y * ry * innerAt, inner));
            for (int i = 0; i < Segments; i++)
                mesh.SetNextVertex(V(c.x + Circle[i].x * rx, c.y + Circle[i].y * ry, outer));

            for (int i = 0; i < Segments; i++)
            {
                int j = (i + 1) % Segments;
                int ii = v0 + 1 + i, ij = v0 + 1 + j;         // 안쪽 고리
                int oi = ii + Segments, oj = ij + Segments;    // 바깥 고리
                mesh.SetNextIndex((ushort)v0);
                mesh.SetNextIndex((ushort)ii);
                mesh.SetNextIndex((ushort)ij);
                Quad(mesh, ii, oi, oj, ij);
            }
            v0 += DiscVertices;
        }

        private static Vector2[] BuildCircle(int segments)
        {
            var points = new Vector2[segments];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }
            return points;
        }
    }
}
