using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Weather.UI
{
    /// <summary>
    /// 하루 시간 막대. 배경은 그 계절의 하늘색(밤 남색 → 노을 주황 → 낮 하늘색)이고,
    /// 손잡이는 낮이면 해, 밤이면 달이다. 누르거나 끌면 시간이 바뀐다.
    /// </summary>
    public sealed class SkyTimeBar : VisualElement
    {
        private const int Segments = 48;

        private static readonly Color Night = new(0.07f, 0.09f, 0.2f);
        private static readonly Color Dusk = new(0.95f, 0.55f, 0.35f);
        private static readonly Color Day = new(0.45f, 0.72f, 0.97f);

        private readonly VisualElement track;
        private readonly VisualElement knob;
        private Season season;
        private float hours;

        /// <summary>사용자가 끌어서 바꾼 시간(0~24).</summary>
        public event Action<float> HoursChanged;

        public SkyTimeBar()
        {
            AddToClassList("wa-timebar");

            track = new VisualElement { name = "sky-track", pickingMode = PickingMode.Ignore };
            track.AddToClassList("wa-timebar__track");
            track.generateVisualContent += DrawSky;
            Add(track);

            knob = new VisualElement { name = "sky-knob", pickingMode = PickingMode.Ignore };
            knob.AddToClassList("wa-timebar__knob");
            Add(knob);

            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<GeometryChangedEvent>(_ => PlaceKnob());
        }

        public float Hours => hours;
        public Season Season => season;
        public bool IsDay => SkyModel.SunElevation(hours, season) > 0f;

        public void SetValue(float value, Season currentSeason)
        {
            value = Mathf.Repeat(value, 24f);
            if (currentSeason != season)
            {
                season = currentSeason;
                track.MarkDirtyRepaint();
            }
            if (Mathf.Abs(value - hours) < 0.001f && knob.ClassListContains(IsDay ? "wa-sun" : "wa-moon")) return;
            hours = value;
            knob.EnableInClassList("wa-sun", IsDay);
            knob.EnableInClassList("wa-moon", !IsDay);
            PlaceKnob();
        }

        /// <summary>막대 위 x(px) → 시간. 끝은 23.99시로 막아 0시로 넘어가지 않게 한다.</summary>
        public static float HourAt(float x, float width)
        {
            if (width <= 0f) return 0f;
            return Mathf.Clamp(x / width, 0f, 1f) * 23.99f;
        }

        /// <summary>그 시각·계절의 하늘색. 해 높이로 밤·노을·낮을 섞는다.</summary>
        public static Color SkyColor(float hour, Season season)
        {
            float e = SkyModel.SunElevation(hour, season);
            if (e <= -8f) return Night;
            if (e <= 0f) return Color.Lerp(Night, Dusk, (e + 8f) / 8f);
            if (e <= 15f) return Color.Lerp(Dusk, Day, e / 15f);
            return Day;
        }

        private void PlaceKnob()
        {
            float w = track.layout.width;
            if (float.IsNaN(w)) return;
            knob.style.left = track.layout.x + hours / 24f * w;
        }

        private void DrawSky(MeshGenerationContext ctx)
        {
            var r = track.contentRect;
            if (r.width <= 0f || r.height <= 0f) return;

            var mesh = ctx.Allocate((Segments + 1) * 2, Segments * 6);
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                Color c = SkyColor(t * 24f, season);
                float x = r.x + t * r.width;
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, r.y, Vertex.nearZ), tint = c });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, r.yMax, Vertex.nearZ), tint = c });
            }
            for (int i = 0; i < Segments; i++)
            {
                ushort tl = (ushort)(i * 2), bl = (ushort)(i * 2 + 1), tr = (ushort)(i * 2 + 2), br = (ushort)(i * 2 + 3);
                mesh.SetNextIndex(tl);
                mesh.SetNextIndex(tr);
                mesh.SetNextIndex(br);
                mesh.SetNextIndex(tl);
                mesh.SetNextIndex(br);
                mesh.SetNextIndex(bl);
            }
        }

        private void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            this.CapturePointer(e.pointerId);
            Drag(e.localPosition.x);
            e.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent e)
        {
            if (!this.HasPointerCapture(e.pointerId)) return;
            Drag(e.localPosition.x);
            e.StopPropagation();
        }

        private void OnPointerUp(PointerUpEvent e)
        {
            if (!this.HasPointerCapture(e.pointerId)) return;
            this.ReleasePointer(e.pointerId);
            e.StopPropagation();
        }

        private void Drag(float localX)
        {
            float value = HourAt(localX - track.layout.x, track.layout.width);
            SetValue(value, season);
            HoursChanged?.Invoke(value);
        }
    }
}
