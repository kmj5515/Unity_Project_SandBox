using UnityEngine;
using UnityEngine.UIElements;

namespace Weather.UI
{
    /// <summary>날씨 아이콘(해·비구름·번개구름·눈구름)을 벡터로 그린다. 이미지 에셋이 필요 없다.</summary>
    public sealed class WeatherIconElement : VisualElement
    {
        private static readonly Color Sun = new(1f, 0.8f, 0.3f);
        private static readonly Color Cloud = new(0.86f, 0.89f, 0.95f);
        private static readonly Color DarkCloud = new(0.55f, 0.58f, 0.68f);
        private static readonly Color Drop = new(0.45f, 0.72f, 1f);
        private static readonly Color Bolt = new(1f, 0.85f, 0.3f);

        private WeatherKind kind;

        public WeatherIconElement(WeatherKind kind)
        {
            this.kind = kind;
            AddToClassList("wa-icon");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public WeatherKind Kind
        {
            get => kind;
            set
            {
                if (kind == value) return;
                kind = value;
                MarkDirtyRepaint();
            }
        }

        // 48×48 기준 좌표로 그리고 실제 크기에 맞춰 늘린다.
        private void Draw(MeshGenerationContext ctx)
        {
            var rect = contentRect;
            float s = Mathf.Min(rect.width, rect.height) / 48f;
            if (s <= 0f) return;
            var o = new Vector2(rect.x + (rect.width - 48f * s) * 0.5f, rect.y + (rect.height - 48f * s) * 0.5f);
            Vector2 P(float x, float y) => o + new Vector2(x, y) * s;

            var p = ctx.painter2D;
            p.lineCap = LineCap.Round;

            switch (kind)
            {
                case WeatherKind.Clear:
                    p.strokeColor = Sun;
                    p.lineWidth = 3f * s;
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        p.BeginPath();
                        p.MoveTo(P(24f, 24f) + dir * 14f * s);
                        p.LineTo(P(24f, 24f) + dir * 20f * s);
                        p.Stroke();
                    }
                    Circle(p, P(24f, 24f), 9f * s, Sun);
                    break;

                case WeatherKind.Rain:
                    CloudShape(p, P, 0f, Cloud);
                    p.strokeColor = Drop;
                    p.lineWidth = 2.6f * s;
                    for (int i = 0; i < 3; i++) Line(p, P(16f + i * 8f, 34f), P(13f + i * 8f, 42f));
                    break;

                case WeatherKind.Storm:
                    CloudShape(p, P, 0f, DarkCloud);
                    p.fillColor = Bolt;
                    p.BeginPath();
                    p.MoveTo(P(26f, 26f));
                    p.LineTo(P(18f, 37f));
                    p.LineTo(P(24f, 37f));
                    p.LineTo(P(20f, 46f));
                    p.LineTo(P(31f, 33f));
                    p.LineTo(P(25f, 33f));
                    p.LineTo(P(29f, 26f));
                    p.ClosePath();
                    p.Fill();
                    break;

                case WeatherKind.Snow:
                    CloudShape(p, P, 0f, Cloud);
                    for (int i = 0; i < 3; i++)
                    {
                        Circle(p, P(15f + i * 9f, 36f), 2.2f * s, Color.white);
                        Circle(p, P(19.5f + i * 9f, 43f), 2.2f * s, Color.white);
                    }
                    break;
            }
        }

        private delegate Vector2 Map(float x, float y);

        private static void CloudShape(Painter2D p, Map P, float dy, Color color)
        {
            float s = (P(1f, 0f) - P(0f, 0f)).x;
            Circle(p, P(17f, 22f + dy), 7f * s, color);
            Circle(p, P(26f, 17f + dy), 9f * s, color);
            Circle(p, P(34f, 22f + dy), 7f * s, color);
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(P(12f, 22f + dy));
            p.LineTo(P(39f, 22f + dy));
            p.LineTo(P(39f, 29f + dy));
            p.LineTo(P(12f, 29f + dy));
            p.ClosePath();
            p.Fill();
            Circle(p, P(13f, 25.5f + dy), 3.5f * s, color);
            Circle(p, P(38f, 25.5f + dy), 3.5f * s, color);
        }

        private static void Circle(Painter2D p, Vector2 center, float radius, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.Arc(center, radius, 0f, 360f);
            p.Fill();
        }

        private static void Line(Painter2D p, Vector2 a, Vector2 b)
        {
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }
    }
}
