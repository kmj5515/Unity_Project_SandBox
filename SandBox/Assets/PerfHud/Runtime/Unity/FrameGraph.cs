using UnityEngine;
using UnityEngine.UIElements;

namespace PerfHud
{
    /// <summary>
    /// 최근 프레임 시간을 막대로 그린다. 오른쪽이 최신. 목표 시간에 가로선을 긋는다.
    /// 막대 색: 목표 안 초록, 목표의 1.5배 안 노랑, 그 위 빨강. 세로 범위는 목표의 3배로 고정한다
    /// (범위가 매번 바뀌면 같은 높이가 다른 뜻이 되어 읽기 어렵다). 넘는 막대는 위에서 잘린다.
    /// </summary>
    public sealed class FrameGraph : VisualElement
    {
        public static readonly Color32 GoodColor = new(110, 220, 130, 255);
        public static readonly Color32 WarnColor = new(255, 200, 80, 255);
        public static readonly Color32 BadColor = new(255, 95, 85, 255);
        private static readonly Color32 BudgetLineColor = new(255, 255, 255, 110);

        private const float BarWidth = 2f;
        private const float RangeFactor = 3f;

        private SampleHistory history;
        private float budgetMs = 16.67f;

        public FrameGraph()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void Show(SampleHistory samples, float budget)
        {
            history = samples;
            budgetMs = budget;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            var rect = contentRect;
            if (history == null || history.Count == 0 || rect.width < 1f || rect.height < 1f || budgetMs <= 0f) return;

            int bars = Mathf.Min(history.Count, Mathf.FloorToInt(rect.width / BarWidth));
            float range = budgetMs * RangeFactor;
            var mesh = context.Allocate((bars + 1) * 4, (bars + 1) * 6);

            int first = history.Count - bars;
            float x = rect.width - bars * BarWidth;
            for (int i = 0; i < bars; i++, x += BarWidth)
            {
                float ms = history[first + i].FrameMs;
                float h = Mathf.Clamp01(ms / range) * rect.height;
                var color = ms <= budgetMs * 1.05f ? GoodColor : ms <= budgetMs * 1.5f ? WarnColor : BadColor;
                Quad(mesh, i, x, rect.height - h, BarWidth - 0.5f, h, color);
            }

            float lineY = rect.height - rect.height / RangeFactor;
            Quad(mesh, bars, 0f, lineY, rect.width, 1f, BudgetLineColor);
        }

        private static void Quad(MeshWriteData mesh, int index, float x, float y, float w, float h, Color32 color)
        {
            mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = color });
            mesh.SetNextVertex(new Vertex { position = new Vector3(x + w, y, Vertex.nearZ), tint = color });
            mesh.SetNextVertex(new Vertex { position = new Vector3(x + w, y + h, Vertex.nearZ), tint = color });
            mesh.SetNextVertex(new Vertex { position = new Vector3(x, y + h, Vertex.nearZ), tint = color });

            ushort v = (ushort)(index * 4);
            mesh.SetNextIndex(v);
            mesh.SetNextIndex((ushort)(v + 1));
            mesh.SetNextIndex((ushort)(v + 2));
            mesh.SetNextIndex(v);
            mesh.SetNextIndex((ushort)(v + 2));
            mesh.SetNextIndex((ushort)(v + 3));
        }
    }
}
