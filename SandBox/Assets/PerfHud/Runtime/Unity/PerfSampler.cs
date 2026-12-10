using System;
using Unity.Profiling;
using UnityEngine;

namespace PerfHud
{
    /// <summary>
    /// 매 프레임 한 번 불러서 <see cref="PerfSample"/>을 만든다. 할당하지 않는다.
    ///
    /// 어디서 읽나:
    ///  - 프레임 시간: Time.unscaledDeltaTime. GC 시점과 같은 프레임에 맞추려고 FrameTimingManager(4프레임 늦음) 대신 쓴다.
    ///  - CPU 메인·렌더 스레드, Present 대기, GPU: FrameTimingManager. 에디터·개발 빌드는 항상 켜져 있고,
    ///    릴리스 빌드는 Player Settings의 Frame Timing Stats가 켜져 있어야 한다. 4프레임 늦지만 구간 평균에만 쓰므로 괜찮다.
    ///    GPU 시간을 지원하지 않는 플랫폼(WebGL, Linux OpenGL 등)은 0을 돌려주므로 Missing으로 둔다.
    ///  - 메모리·렌더링 카운터: ProfilerRecorder. "GC Allocated In Frame"·"Gfx Used Memory"는 개발 빌드에서만 나온다.
    ///  - GC가 돌았는지: GC.CollectionCount(0)의 변화.
    /// </summary>
    public sealed class PerfSampler : IDisposable
    {
        private readonly FrameTiming[] timings = new FrameTiming[1];
        private ProfilerRecorder gcAlloc;
        private ProfilerRecorder totalUsed;
        private ProfilerRecorder gcUsed;
        private ProfilerRecorder gfxUsed;
        private ProfilerRecorder batches;
        private ProfilerRecorder setPass;
        private ProfilerRecorder triangles;
        private int lastGcCount;

        public PerfSampler()
        {
            gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            totalUsed = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            gcUsed = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Used Memory");
            gfxUsed = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
            batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            lastGcCount = GC.CollectionCount(0);
        }

        /// <summary>CPU·GPU 나눔 시간을 한 번이라도 받았다.</summary>
        public bool HasFrameTiming { get; private set; }

        /// <summary>GPU 시간을 한 번이라도 받았다.</summary>
        public bool HasGpuTime { get; private set; }

        public PerfSample Sample(float now, float frameMs)
        {
            var s = PerfSample.FrameOnly(now, frameMs);

            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].cpuFrameTime > 0)
            {
                var t = timings[0];
                HasFrameTiming = true;
                s.MainThreadMs = (float)t.cpuMainThreadFrameTime;
                s.RenderThreadMs = t.cpuRenderThreadFrameTime > 0 ? (float)t.cpuRenderThreadFrameTime : PerfSample.Missing;
                s.PresentWaitMs = (float)t.cpuMainThreadPresentWaitTime;
                if (t.gpuFrameTime > 0)
                {
                    s.GpuMs = (float)t.gpuFrameTime;
                    HasGpuTime = true;
                }
            }

            s.GcAllocBytes = Read(gcAlloc);
            s.TotalMemoryBytes = Read(totalUsed);
            s.GcHeapBytes = Read(gcUsed);
            s.GfxMemoryBytes = Read(gfxUsed);
            s.Batches = Read(batches);
            s.SetPassCalls = Read(setPass);
            s.Triangles = Read(triangles);

            int gcCount = GC.CollectionCount(0);
            s.GcCollected = gcCount != lastGcCount;
            lastGcCount = gcCount;
            return s;
        }

        public void Dispose()
        {
            gcAlloc.Dispose();
            totalUsed.Dispose();
            gcUsed.Dispose();
            gfxUsed.Dispose();
            batches.Dispose();
            setPass.Dispose();
            triangles.Dispose();
        }

        private static long Read(in ProfilerRecorder recorder) => recorder.Valid ? recorder.LastValue : -1;
    }
}
