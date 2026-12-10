using System.Globalization;

namespace PerfHud
{
    /// <summary>
    /// 거의 모든 프레임에서 GC 할당이 생긴다. 지금 느리지 않아도 결국 GC 끊김으로 돌아온다.
    /// 비율로 판단하는 이유: 가끔(예: 초당 몇 번) 할당하는 코드는 정상이다. HUD 자신도 글자를 바꿀 때 할당한다.
    /// </summary>
    public sealed class PerFrameAllocationRule : IPerfRule
    {
        public string Id => "alloc-per-frame";

        public bool Check(in PerfContext context, out PerfFinding finding)
        {
            finding = default;
            var s = context.Stats;
            var t = context.Thresholds;
            if (s.AllocFrameRatio < t.AllocFrameRatio || s.AvgAllocBytes < t.AllocBytesPerFrame) return false;

            finding = new PerfFinding(Id, PerfSeverity.Warning, "매 프레임 할당",
                $"프레임의 {(s.AllocFrameRatio * 100f).ToString("0", CultureInfo.InvariantCulture)}%에서 할당 · 평균 {PerfFormat.Bytes(s.AvgAllocBytes)}/프레임 · " +
                $"GC {s.GcCount}회/{s.Seconds.ToString("0", CultureInfo.InvariantCulture)}초",
                "Profiler CPU 탭에서 GC Alloc 열로 정렬하세요. 문자열 조합, LINQ, 람다 캡처, 박싱이 흔한 원인입니다.");
            return true;
        }
    }

    /// <summary>튄 프레임 대부분이 GC가 돈 프레임과 겹친다. 끊김의 원인은 GC다.</summary>
    public sealed class GcHitchRule : IPerfRule
    {
        public string Id => "gc-hitch";

        public bool Check(in PerfContext context, out PerfFinding finding)
        {
            finding = default;
            var s = context.Stats;
            if (s.SpikesWithGc < context.Thresholds.GcHitchSpikes || s.SpikesWithGc * 2 < s.Spikes) return false;

            finding = new PerfFinding(Id, PerfSeverity.Warning, "GC 때문에 끊김",
                $"튄 프레임 {s.Spikes}개 중 {s.SpikesWithGc}개가 GC와 겹침 · 최대 {PerfFormat.Ms(s.MaxFrameMs)}ms (기준 {PerfFormat.Ms(s.SpikeThresholdMs)}ms)",
                "할당을 줄이는 것이 근본 해결입니다. 당장은 Player Settings의 Incremental GC를 켜면 한 번에 멈추는 시간이 나뉩니다.");
            return true;
        }
    }

    /// <summary>GC와 무관하게 프레임이 자주 튄다.</summary>
    public sealed class HitchRule : IPerfRule
    {
        public string Id => "hitch";

        public bool Check(in PerfContext context, out PerfFinding finding)
        {
            finding = default;
            var s = context.Stats;
            int withoutGc = s.Spikes - s.SpikesWithGc;
            if (withoutGc < context.Thresholds.HitchSpikes || s.SpikesWithGc * 2 >= s.Spikes) return false;

            finding = new PerfFinding(Id, PerfSeverity.Warning, "끊김",
                $"튄 프레임 {s.Spikes}개/{s.Seconds.ToString("0", CultureInfo.InvariantCulture)}초 · 최대 {PerfFormat.Ms(s.MaxFrameMs)}ms (기준 {PerfFormat.Ms(s.SpikeThresholdMs)}ms) · 가장 느린 1% {PerfFormat.Ms(s.P99FrameMs)}ms",
                "GC 때문은 아닙니다. 동기 로딩, Instantiate 몰림, 셰이더 첫 컴파일(Shader Warmup), 물리 몰림을 의심하세요. Profiler에서 튄 프레임을 직접 눌러 봅니다.");
            return true;
        }
    }
}
