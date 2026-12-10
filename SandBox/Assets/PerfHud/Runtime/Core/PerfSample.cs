namespace PerfHud
{
    /// <summary>
    /// 한 프레임의 측정값. 이 플랫폼·빌드에서 잴 수 없는 값은 -1(<see cref="Missing"/>)이다.
    /// 시간은 ms, 메모리는 바이트.
    /// </summary>
    public struct PerfSample
    {
        public const float Missing = -1f;

        /// <summary>측정한 시각(초, timeScale과 무관).</summary>
        public float Time;

        /// <summary>프레임 전체 시간. 대기 시간 포함.</summary>
        public float FrameMs;
        public float MainThreadMs;
        public float RenderThreadMs;
        /// <summary>메인 스레드가 Present(vsync·목표 프레임)를 기다린 시간.</summary>
        public float PresentWaitMs;
        public float GpuMs;

        public long GcAllocBytes;
        /// <summary>이 프레임에 GC가 돌았다.</summary>
        public bool GcCollected;

        public long TotalMemoryBytes;
        public long GcHeapBytes;
        public long GfxMemoryBytes;

        public long Batches;
        public long SetPassCalls;
        public long Triangles;

        public static bool Has(float value) => value >= 0f;
        public static bool Has(long value) => value >= 0;

        /// <summary>프레임 시간만 아는 표본. 나머지는 전부 Missing.</summary>
        public static PerfSample FrameOnly(float time, float frameMs) => new()
        {
            Time = time,
            FrameMs = frameMs,
            MainThreadMs = Missing,
            RenderThreadMs = Missing,
            PresentWaitMs = Missing,
            GpuMs = Missing,
            GcAllocBytes = -1,
            TotalMemoryBytes = -1,
            GcHeapBytes = -1,
            GfxMemoryBytes = -1,
            Batches = -1,
            SetPassCalls = -1,
            Triangles = -1,
        };
    }
}
