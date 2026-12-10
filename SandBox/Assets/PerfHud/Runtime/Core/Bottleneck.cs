namespace PerfHud
{
    public enum BottleneckKind
    {
        /// <summary>GPU 시간을 모른다(지원하지 않는 플랫폼·그래픽 API).</summary>
        Indeterminate,
        /// <summary>vsync나 목표 프레임에 맞춰 기다리는 중. 병목이 아니다.</summary>
        PresentLimited,
        Gpu,
        MainThread,
        RenderThread,
        /// <summary>CPU와 GPU가 비슷하게 바쁘다.</summary>
        Balanced,
    }

    /// <summary>
    /// 어디가 프레임을 붙잡는지 판정한다. Unity 문서(FrameTiming 스크립트 레퍼런스)의 예제 규칙을 따른다:
    /// 프레임 시간의 80% 이상을 쓰는 쪽이 병목이다. CPU 쪽은 메인과 렌더 스레드 중 더 긴 것을 고른다.
    /// 프레임마다가 아니라 구간 평균에 적용해서 한 프레임 튐에 흔들리지 않게 한다.
    /// </summary>
    public static class Bottleneck
    {
        public const float NearFullFrameRatio = 0.8f;
        public const float NonZeroPresentWaitMs = 0.5f;

        public static BottleneckKind Classify(in PerfStats stats)
        {
            float gpu = stats.AvgGpuMs;
            if (!PerfSample.Has(gpu) || gpu <= 0f || stats.AvgFrameMs <= 0f) return BottleneckKind.Indeterminate;

            float main = stats.AvgMainThreadMs;
            float render = stats.AvgRenderThreadMs;
            float near = NearFullFrameRatio * stats.AvgFrameMs;
            bool mainNear = main > near;
            bool renderNear = render > near;

            if (gpu > near && !mainNear && !renderNear) return BottleneckKind.Gpu;
            if (gpu < near && (mainNear || renderNear))
                return render > main ? BottleneckKind.RenderThread : BottleneckKind.MainThread;
            if (stats.AvgPresentWaitMs > NonZeroPresentWaitMs && gpu < near && !mainNear && !renderNear)
                return BottleneckKind.PresentLimited;
            return BottleneckKind.Balanced;
        }
    }
}
