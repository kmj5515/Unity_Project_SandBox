using UnityEngine;
using UnityEngine.UIElements;

namespace UiKit
{
    /// <summary>
    /// 한 가지 색으로 칠한 둥근 아이콘을 벡터로 그린다(이미지 에셋 없음).
    /// 색은 USS의 <c>--ui-icon-color</c>, 없으면 글자색(<c>color</c>)을 따른다. 그래서 버튼이 선택돼 글자색이 바뀌면 아이콘도 같이 바뀐다.
    /// 48×48 격자로 그리고 실제 크기에 맞춰 늘린다.
    /// </summary>
    [UxmlElement]
    public sealed partial class UiIconElement : VisualElement
    {
        public const string UssClass = "ui-icon";

        private static readonly CustomStyleProperty<Color> IconColorProperty = new("--ui-icon-color");

        private UiIconKind kind;
        private Color? customColor;

        public UiIconElement() : this(UiIconKind.None) { }

        public UiIconElement(UiIconKind kind)
        {
            this.kind = kind;
            AddToClassList(UssClass);
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(OnStyleResolved);
        }

        [UxmlAttribute]
        public UiIconKind Kind
        {
            get => kind;
            set
            {
                if (kind == value) return;
                kind = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>지금 칠할 색.</summary>
        public Color IconColor => customColor ?? resolvedStyle.color;

        private void OnStyleResolved(CustomStyleResolvedEvent e)
        {
            customColor = e.customStyle.TryGetValue(IconColorProperty, out var c) ? c : null;
            MarkDirtyRepaint(); // 글자색이 바뀌었을 수도 있다(선택·호버)
        }

        private delegate Vector2 Map(float x, float y);

        private void Draw(MeshGenerationContext ctx)
        {
            if (kind == UiIconKind.None) return;
            var rect = contentRect;
            float s = Mathf.Min(rect.width, rect.height) / 48f;
            if (s <= 0f) return;
            var o = new Vector2(rect.x + (rect.width - 48f * s) * 0.5f, rect.y + (rect.height - 48f * s) * 0.5f);
            Vector2 P(float x, float y) => o + new Vector2(x, y) * s;

            var p = ctx.painter2D;
            var color = IconColor;
            p.fillColor = color;
            p.strokeColor = color;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            p.lineWidth = 4f * s;
            DrawKind(p, P, s);
        }

        private void DrawKind(Painter2D p, Map P, float s)
        {
            switch (kind)
            {
                case UiIconKind.Back:
                    Polyline(p, P(36, 24), P(13, 24));
                    Polyline(p, P(22, 14), P(12, 24), P(22, 34));
                    break;

                case UiIconKind.Check:
                    p.lineWidth = 5f * s;
                    Polyline(p, P(11, 25), P(20, 34), P(37, 14));
                    break;

                case UiIconKind.Dice:
                    p.lineWidth = 3.5f * s;
                    Polygon(p, stroke: true, P(10, 10), P(38, 10), P(38, 38), P(10, 38));
                    Dot(p, P(17, 17), 3.2f * s);
                    Dot(p, P(24, 24), 3.2f * s);
                    Dot(p, P(31, 31), 3.2f * s);
                    break;

                case UiIconKind.Sparkle:
                    Polygon(p, false, P(22, 6), P(26, 20), P(40, 24), P(26, 28), P(22, 42), P(18, 28), P(4, 24), P(18, 20));
                    Polygon(p, false, P(38, 4), P(39.5f, 9), P(44, 10.5f), P(39.5f, 12), P(38, 17), P(36.5f, 12), P(32, 10.5f), P(36.5f, 9));
                    break;

                case UiIconKind.Star:
                    Star(p, P(24, 25.5f), 19f * s, 8.5f * s);
                    break;

                case UiIconKind.Heart:
                    Dot(p, P(16.5f, 18), 8.5f * s);
                    Dot(p, P(31.5f, 18), 8.5f * s);
                    Polygon(p, false, P(8.6f, 21.5f), P(39.4f, 21.5f), P(24, 40));
                    break;

                case UiIconKind.Save:
                    Polygon(p, false, P(12, 7), P(36, 7), P(36, 42), P(24, 33), P(12, 42));
                    break;

                case UiIconKind.Trash:
                    Polyline(p, P(8, 13), P(40, 13));
                    p.lineWidth = 3f * s;
                    Polyline(p, P(19, 12), P(19, 7), P(29, 7), P(29, 12));
                    Polygon(p, false, P(12, 17), P(36, 17), P(33, 42), P(15, 42));
                    break;

                case UiIconKind.Undo:
                    p.BeginPath();
                    p.Arc(P(26, 26), 13f * s, 180f, 430f);
                    p.Stroke();
                    Polygon(p, false, P(6, 22), P(20, 22), P(13, 31));
                    break;

                case UiIconKind.Hanger:
                    p.lineWidth = 3.5f * s;
                    p.BeginPath();
                    p.Arc(P(24, 11), 4.5f * s, 160f, 450f);
                    p.Stroke();
                    Polygon(p, stroke: true, P(24, 16), P(43, 34), P(5, 34));
                    break;

                case UiIconKind.HangerShirt: // 옷걸이에 걸린 티셔츠
                    p.lineWidth = 3f * s;
                    p.BeginPath();
                    p.Arc(P(24, 8.5f), 3.5f * s, 160f, 450f);
                    p.Stroke();
                    Polyline(p, P(24, 12), P(24, 15));
                    Polygon(p, stroke: true, P(24, 15), P(41, 23), P(7, 23));
                    p.BeginPath();
                    p.MoveTo(P(15, 24));
                    p.LineTo(P(9, 29));
                    p.LineTo(P(12.5f, 33.5f));
                    p.LineTo(P(16, 31));
                    p.LineTo(P(16, 43));
                    p.LineTo(P(32, 43));
                    p.LineTo(P(32, 31));
                    p.LineTo(P(35.5f, 33.5f));
                    p.LineTo(P(39, 29));
                    p.LineTo(P(33, 24));
                    p.QuadraticCurveTo(P(24, 31), P(15, 24));
                    p.ClosePath();
                    FillAndRound(p);
                    break;

                case UiIconKind.Weather: // 해와 구름
                    p.lineWidth = 3f * s;
                    Ring(p, P(16, 17), 6f * s);
                    Polyline(p, P(16, 5), P(16, 8));
                    Polyline(p, P(4, 17), P(7, 17));
                    Polyline(p, P(7.5f, 8.5f), P(9.6f, 10.6f));
                    Polyline(p, P(24.5f, 8.5f), P(22.4f, 10.6f));
                    Polygon(p, false, P(17, 31), P(37, 31), P(37, 41), P(17, 41));
                    Dot(p, P(17, 35), 6f * s);
                    Dot(p, P(37, 35), 6f * s);
                    Dot(p, P(27, 28), 9f * s);
                    break;

                case UiIconKind.Gear: // 톱니바퀴: 굵은 고리 + 톱니 8개
                    p.lineWidth = 6f * s;
                    Ring(p, P(24, 24), 11f * s);
                    p.lineWidth = 7f * s;
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * 45f * Mathf.Deg2Rad;
                        var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        Polyline(p, P(24 + dir.x * 15f, 24 + dir.y * 15f), P(24 + dir.x * 18f, 24 + dir.y * 18f));
                    }
                    break;

                case UiIconKind.Info: // 동그라미 안 i
                    p.lineWidth = 3.5f * s;
                    Ring(p, P(24, 24), 18f * s);
                    Dot(p, P(24, 15), 3f * s);
                    p.lineWidth = 4.5f * s;
                    Polyline(p, P(24, 22), P(24, 34));
                    break;

                case UiIconKind.Shirt:
                    p.BeginPath();
                    p.MoveTo(P(17, 7));
                    p.LineTo(P(9, 10));
                    p.LineTo(P(3, 19));
                    p.LineTo(P(10, 24));
                    p.LineTo(P(13, 21));
                    p.LineTo(P(13, 41));
                    p.LineTo(P(35, 41));
                    p.LineTo(P(35, 21));
                    p.LineTo(P(38, 24));
                    p.LineTo(P(45, 19));
                    p.LineTo(P(39, 10));
                    p.LineTo(P(31, 7));
                    p.QuadraticCurveTo(P(24, 14), P(17, 7));
                    p.ClosePath();
                    FillAndRound(p);
                    break;

                case UiIconKind.Pants:
                    Polygon(p, false, P(12, 7), P(36, 7), P(39, 42), P(29, 42), P(24, 20), P(19, 42), P(9, 42));
                    break;

                case UiIconKind.Hat:
                    p.BeginPath();
                    p.MoveTo(P(10, 30));
                    p.Arc(P(24, 30), 14f * s, 180f, 360f);
                    p.ClosePath();
                    FillAndRound(p);
                    p.lineWidth = 5f * s;
                    Polyline(p, P(4, 32), P(44, 32));
                    break;

                case UiIconKind.Socks:
                    p.BeginPath();
                    p.MoveTo(P(17, 6));
                    p.LineTo(P(29, 6));
                    p.LineTo(P(29, 28));
                    p.QuadraticCurveTo(P(31, 41), P(20, 41));
                    p.LineTo(P(11, 41));
                    p.QuadraticCurveTo(P(5, 41), P(6, 35));
                    p.QuadraticCurveTo(P(7, 30), P(17, 29));
                    p.ClosePath();
                    FillAndRound(p);
                    break;

                case UiIconKind.Shoes:
                    p.BeginPath();
                    p.MoveTo(P(6, 34));
                    p.LineTo(P(6, 18));
                    p.QuadraticCurveTo(P(6, 14), P(10, 14));
                    p.LineTo(P(18, 14));
                    p.QuadraticCurveTo(P(20, 22), P(28, 24));
                    p.LineTo(P(38, 27));
                    p.QuadraticCurveTo(P(43, 29), P(43, 34));
                    p.ClosePath();
                    FillAndRound(p);
                    Polyline(p, P(5, 39), P(43, 39));
                    break;

                case UiIconKind.Glasses:
                    p.lineWidth = 3.5f * s;
                    Ring(p, P(14, 26), 8f * s);
                    Ring(p, P(34, 26), 8f * s);
                    p.BeginPath();
                    p.MoveTo(P(22, 25));
                    p.QuadraticCurveTo(P(24, 21), P(26, 25));
                    p.Stroke();
                    Polyline(p, P(6, 24), P(3, 18));
                    Polyline(p, P(42, 24), P(45, 18));
                    break;

                case UiIconKind.Ribbon:
                    Polygon(p, false, P(24, 24), P(7, 13), P(7, 35));
                    Polygon(p, false, P(24, 24), P(41, 13), P(41, 35));
                    Dot(p, P(24, 24), 5.5f * s);
                    break;

                case UiIconKind.Face:
                    p.lineWidth = 3.5f * s;
                    Ring(p, P(24, 24), 18f * s);
                    Dot(p, P(18, 21), 2.8f * s);
                    Dot(p, P(30, 21), 2.8f * s);
                    p.lineWidth = 3f * s;
                    p.BeginPath();
                    p.Arc(P(24, 26), 7f * s, 25f, 155f);
                    p.Stroke();
                    break;

                case UiIconKind.Hair:
                    p.BeginPath();
                    p.MoveTo(P(7, 27));
                    p.Arc(P(24, 27), 17f * s, 180f, 360f);
                    p.LineTo(P(41, 30));
                    p.LineTo(P(33, 24));
                    p.LineTo(P(26, 29));
                    p.LineTo(P(19, 24));
                    p.LineTo(P(12, 29));
                    p.LineTo(P(7, 30));
                    p.ClosePath();
                    FillAndRound(p);
                    p.lineWidth = 5f * s;
                    Polyline(p, P(9, 30), P(9, 41));
                    Polyline(p, P(39, 30), P(39, 41));
                    break;

                case UiIconKind.Eye:
                    p.lineWidth = 3.5f * s;
                    p.BeginPath();
                    p.MoveTo(P(5, 24));
                    p.BezierCurveTo(P(15, 9), P(33, 9), P(43, 24));
                    p.BezierCurveTo(P(33, 39), P(15, 39), P(5, 24));
                    p.ClosePath();
                    p.Stroke();
                    Dot(p, P(24, 24), 7f * s);
                    break;

                case UiIconKind.Eyebrow:
                    p.lineWidth = 6.5f * s;
                    p.BeginPath();
                    p.MoveTo(P(7, 30));
                    p.QuadraticCurveTo(P(22, 13), P(41, 25));
                    p.Stroke();
                    break;

                case UiIconKind.Mouth:
                    p.BeginPath();
                    p.MoveTo(P(8, 19));
                    p.QuadraticCurveTo(P(24, 23), P(40, 19));
                    p.QuadraticCurveTo(P(36, 39), P(24, 39));
                    p.QuadraticCurveTo(P(12, 39), P(8, 19));
                    p.ClosePath();
                    FillAndRound(p);
                    break;

                case UiIconKind.Body:
                    Dot(p, P(24, 13), 8f * s);
                    p.BeginPath();
                    p.MoveTo(P(9, 43));
                    p.Arc(P(24, 43), 15f * s, 180f, 360f);
                    p.ClosePath();
                    FillAndRound(p);
                    break;
            }
        }

        // ───── 도우미 ─────

        private static void FillAndRound(Painter2D p)
        {
            p.Fill();
            float width = p.lineWidth;
            p.lineWidth = Mathf.Max(width * 0.5f, 1f); // 모서리를 살짝 둥글게
            p.Stroke();
            p.lineWidth = width;
        }

        private static void Polyline(Painter2D p, params Vector2[] points)
        {
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
            p.Stroke();
        }

        private static void Polygon(Painter2D p, bool stroke, params Vector2[] points)
        {
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
            p.ClosePath();
            if (stroke) p.Stroke();
            else FillAndRound(p);
        }

        private static void Dot(Painter2D p, Vector2 center, float radius)
        {
            p.BeginPath();
            p.Arc(center, radius, 0f, 360f);
            p.Fill();
        }

        private static void Ring(Painter2D p, Vector2 center, float radius)
        {
            p.BeginPath();
            p.Arc(center, radius, 0f, 360f);
            p.ClosePath();
            p.Stroke();
        }

        private static void Star(Painter2D p, Vector2 center, float outer, float inner)
        {
            p.BeginPath();
            for (int i = 0; i < 10; i++)
            {
                float a = (-90f + i * 36f) * Mathf.Deg2Rad;
                float r = i % 2 == 0 ? outer : inner;
                var point = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                if (i == 0) p.MoveTo(point);
                else p.LineTo(point);
            }
            p.ClosePath();
            FillAndRound(p);
        }
    }
}
