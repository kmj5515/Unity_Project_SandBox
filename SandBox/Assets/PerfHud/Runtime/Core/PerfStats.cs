using System;

namespace PerfHud
{
    /// <summary>
    /// 한 구간(예: 최근 1초, 최근 10초)의 요약. 값이 없는 항목은 -1.
    /// </summary>
    public struct PerfStats
    {
        public int Frames;
        public float Seconds;

        public float AvgFrameMs;
        public float MedianFrameMs;
        /// <summary>가장 느린 1% 프레임의 경계(99번째 백분위).</summary>
        public float P99FrameMs;
        public float MaxFrameMs;

        public float AvgMainThreadMs;
        public float AvgRenderThreadMs;
        public float AvgPresentWaitMs;
        public float AvgGpuMs;

        /// <summary>프레임당 평균 할당. 측정 불가면 -1.</summary>
        public float AvgAllocBytes;
        /// <summary>할당이 있었던 프레임의 비율(0~1). 측정 불가면 -1.</summary>
        public float AllocFrameRatio;
        public int GcCount;

        public float AvgBatches;
        public float AvgSetPassCalls;
        public float AvgTriangles;

        /// <summary>튄 프레임으로 본 기준(ms).</summary>
        public float SpikeThresholdMs;
        public int Spikes;
        /// <summary>튄 프레임 중 앞뒤 한 프레임 안에 GC가 돈 것.</summary>
        public int SpikesWithGc;

        public float Fps => AvgFrameMs > 0f ? 1000f / AvgFrameMs : 0f;
        public float LowFps1Percent => P99FrameMs > 0f ? 1000f / P99FrameMs : 0f;
    }

    /// <summary>
    /// <see cref="SampleHistory"/>의 일부 구간을 요약한다. 백분위 계산용 배열을 미리 잡아 두어 할당하지 않는다.
    /// </summary>
    public sealed class PerfStatsCalculator
    {
        /// <summary>프레임이 튀었다고 보는 기준: 목표 시간의 이 배수와 중앙값의 SpikeMedianFactor배 중 큰 값.</summary>
        public const float SpikeBudgetFactor = 1.5f;
        public const float SpikeMedianFactor = 2f;

        private readonly float[] scratch;

        public PerfStatsCalculator(int capacity) => scratch = new float[capacity];

        /// <param name="fromTime">이 시각 이후의 표본만 본다.</param>
        /// <param name="budgetMs">목표 프레임 시간. 튄 프레임 기준에 쓴다.</param>
        public PerfStats Compute(SampleHistory history, float fromTime, float budgetMs)
        {
            var stats = new PerfStats
            {
                AvgMainThreadMs = -1f, AvgRenderThreadMs = -1f, AvgPresentWaitMs = -1f, AvgGpuMs = -1f,
                AvgAllocBytes = -1f, AllocFrameRatio = -1f,
                AvgBatches = -1f, AvgSetPassCalls = -1f, AvgTriangles = -1f,
            };

            int first = history.IndexFrom(fromTime);
            int n = Math.Min(history.Count - first, scratch.Length);
            first = history.Count - n;
            if (n <= 0) return stats;

            double frame = 0, main = 0, render = 0, wait = 0, gpu = 0, alloc = 0, batches = 0, setPass = 0, tris = 0;
            int mainN = 0, renderN = 0, waitN = 0, gpuN = 0, allocN = 0, allocFrames = 0, batchesN = 0, setPassN = 0, trisN = 0;
            float max = 0f;

            for (int i = 0; i < n; i++)
            {
                ref readonly var s = ref history[first + i];
                frame += s.FrameMs;
                scratch[i] = s.FrameMs;
                if (s.FrameMs > max) max = s.FrameMs;

                Accumulate(s.MainThreadMs, ref main, ref mainN);
                Accumulate(s.RenderThreadMs, ref render, ref renderN);
                Accumulate(s.PresentWaitMs, ref wait, ref waitN);
                Accumulate(s.GpuMs, ref gpu, ref gpuN);
                if (PerfSample.Has(s.GcAllocBytes))
                {
                    alloc += s.GcAllocBytes;
                    allocN++;
                    if (s.GcAllocBytes > 0) allocFrames++;
                }
                if (s.GcCollected) stats.GcCount++;
                Accumulate(s.Batches, ref batches, ref batchesN);
                Accumulate(s.SetPassCalls, ref setPass, ref setPassN);
                Accumulate(s.Triangles, ref tris, ref trisN);
            }

            stats.Frames = n;
            stats.Seconds = history[history.Count - 1].Time - history[first].Time;
            stats.AvgFrameMs = (float)(frame / n);
            stats.MaxFrameMs = max;
            stats.AvgMainThreadMs = Average(main, mainN);
            stats.AvgRenderThreadMs = Average(render, renderN);
            stats.AvgPresentWaitMs = Average(wait, waitN);
            stats.AvgGpuMs = Average(gpu, gpuN);
            stats.AvgAllocBytes = Average(alloc, allocN);
            stats.AllocFrameRatio = allocN > 0 ? (float)allocFrames / allocN : -1f;
            stats.AvgBatches = Average(batches, batchesN);
            stats.AvgSetPassCalls = Average(setPass, setPassN);
            stats.AvgTriangles = Average(tris, trisN);

            Array.Sort(scratch, 0, n);
            stats.MedianFrameMs = scratch[n / 2];
            stats.P99FrameMs = scratch[Math.Min(n - 1, (int)Math.Ceiling(n * 0.99) - 1)];

            stats.SpikeThresholdMs = Math.Max(budgetMs * SpikeBudgetFactor, stats.MedianFrameMs * SpikeMedianFactor);
            for (int i = 0; i < n; i++)
            {
                ref readonly var s = ref history[first + i];
                if (s.FrameMs <= stats.SpikeThresholdMs) continue;
                stats.Spikes++;
                if (GcNear(history, first + i)) stats.SpikesWithGc++;
            }
            return stats;
        }

        private static bool GcNear(SampleHistory history, int index)
        {
            for (int i = Math.Max(0, index - 1); i <= Math.Min(history.Count - 1, index + 1); i++)
                if (history[i].GcCollected) return true;
            return false;
        }

        private static void Accumulate(float value, ref double sum, ref int n)
        {
            if (!PerfSample.Has(value)) return;
            sum += value;
            n++;
        }

        private static void Accumulate(long value, ref double sum, ref int n)
        {
            if (!PerfSample.Has(value)) return;
            sum += value;
            n++;
        }

        private static float Average(double sum, int n) => n > 0 ? (float)(sum / n) : -1f;
    }
}
