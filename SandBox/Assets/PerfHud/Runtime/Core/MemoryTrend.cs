using System;

namespace PerfHud
{
    /// <summary>
    /// 메모리 사용량을 몇 분 동안 띄엄띄엄(기본 1초마다) 모은다. 누수 의심을 판단할 때 쓴다.
    /// GC 메모리는 톱니 모양(쌓였다가 수거)이라 한 점끼리 비교하면 틀린다.
    /// 그래서 앞쪽 구간의 최솟값과 뒤쪽 구간의 최솟값을 비교한다. 수거 뒤에도 바닥이 올라가면 진짜로 늘어난 것이다.
    /// </summary>
    public sealed class MemoryTrend
    {
        private readonly float interval;
        private readonly float[] times;
        private readonly long[] values;
        private int start;
        private int count;

        public MemoryTrend(float intervalSeconds = 1f, int capacity = 600)
        {
            if (intervalSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(intervalSeconds));
            if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity));
            interval = intervalSeconds;
            times = new float[capacity];
            values = new long[capacity];
        }

        public int Count => count;

        /// <summary>가장 오래된 점부터 가장 최근 점까지의 시간(초).</summary>
        public float SpanSeconds => count < 2 ? 0f : TimeAt(count - 1) - TimeAt(0);

        /// <summary>직전 점에서 interval이 지났을 때만 기록한다. 음수(측정 불가)는 무시한다.</summary>
        public void Add(float time, long bytes)
        {
            if (bytes < 0) return;
            if (count > 0 && time - TimeAt(count - 1) < interval) return;

            if (count < times.Length)
            {
                int i = (start + count) % times.Length;
                times[i] = time;
                values[i] = bytes;
                count++;
            }
            else
            {
                times[start] = time;
                values[start] = bytes;
                start = (start + 1) % times.Length;
            }
        }

        public void Clear()
        {
            start = 0;
            count = 0;
        }

        /// <summary>
        /// 최근 windowSeconds 동안, 처음 edgeSeconds 구간의 최솟값 대비 마지막 edgeSeconds 구간의 최솟값 증가량.
        /// 기록이 windowSeconds만큼 쌓이지 않았으면 false.
        /// </summary>
        public bool TryGetGrowth(float windowSeconds, float edgeSeconds, out long growthBytes, out float spanSeconds)
        {
            growthBytes = 0;
            spanSeconds = 0f;
            if (count < 2) return false;

            float end = TimeAt(count - 1);
            float from = end - windowSeconds;
            if (TimeAt(0) > from + interval) return false; // 아직 창 전체만큼 쌓이지 않음

            int first = 0;
            while (first < count && TimeAt(first) < from) first++;
            if (count - first < 2) return false;

            float firstTime = TimeAt(first);
            long headMin = long.MaxValue, tailMin = long.MaxValue;
            for (int i = first; i < count; i++)
            {
                float t = TimeAt(i);
                long v = ValueAt(i);
                if (t <= firstTime + edgeSeconds && v < headMin) headMin = v;
                if (t >= end - edgeSeconds && v < tailMin) tailMin = v;
            }

            growthBytes = tailMin - headMin;
            spanSeconds = end - firstTime;
            return true;
        }

        private float TimeAt(int index) => times[(start + index) % times.Length];
        private long ValueAt(int index) => values[(start + index) % values.Length];
    }
}
