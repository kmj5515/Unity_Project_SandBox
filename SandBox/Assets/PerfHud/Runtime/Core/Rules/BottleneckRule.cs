namespace PerfHud
{
    /// <summary>
    /// 목표 프레임을 못 맞출 때 어디가 붙잡는지 알려 준다(GPU, 메인 스레드, 렌더 스레드).
    /// 목표를 맞추고 있으면 조용하다. 병목은 늘 어딘가에 있지만, 목표 안이면 고칠 이유가 없다.
    /// </summary>
    public sealed class BottleneckRule : IPerfRule
    {
        public string Id => "bottleneck";

        public bool Check(in PerfContext context, out PerfFinding finding)
        {
            finding = default;
            var s = context.Stats;
            var t = context.Thresholds;
            float budget = context.BudgetMs;
            if (s.Frames == 0 || budget <= 0f || s.AvgFrameMs <= budget * t.FrameMissFactor) return false;

            var severity = s.AvgFrameMs > budget * t.FrameCriticalFactor ? PerfSeverity.Critical : PerfSeverity.Warning;
            string evidence =
                $"프레임 {PerfFormat.Ms(s.AvgFrameMs)}ms (목표 {PerfFormat.Ms(budget)}ms) · " +
                $"CPU 메인 {PerfFormat.Ms(s.AvgMainThreadMs)} · 렌더 {PerfFormat.Ms(s.AvgRenderThreadMs)} · GPU {PerfFormat.Ms(s.AvgGpuMs)}";

            switch (Bottleneck.Classify(s))
            {
                case BottleneckKind.Gpu:
                    finding = new PerfFinding(Id, severity, "GPU 병목", evidence,
                        "해상도(렌더 스케일), 그림자 거리·해상도, 후처리, 반투명 겹침을 줄여 보세요. Frame Debugger로 비싼 패스를 찾습니다.");
                    return true;
                case BottleneckKind.MainThread:
                    finding = new PerfFinding(Id, severity, "CPU 메인 스레드 병목", evidence,
                        "Profiler CPU 탭의 Hierarchy를 Self ms로 정렬해 무거운 스크립트를 찾으세요. Update 몰림, 물리, 애니메이션을 의심합니다.");
                    return true;
                case BottleneckKind.RenderThread:
                    finding = new PerfFinding(Id, severity, "렌더 스레드 병목", evidence,
                        "드로우콜과 SetPass를 줄이세요. SRP Batcher 호환, GPU 인스턴싱, 머티리얼 수 정리가 효과가 큽니다.");
                    return true;
                case BottleneckKind.Balanced:
                    finding = new PerfFinding(Id, severity, "CPU·GPU 모두 바쁨", evidence,
                        "한쪽만 줄여서는 안 빨라집니다. 시간이 더 긴 쪽부터 줄이세요.");
                    return true;
                case BottleneckKind.PresentLimited:
                    finding = new PerfFinding(Id, severity, "vsync 대기로 느림", evidence,
                        "작업은 목표 안인데 화면 갱신을 기다립니다. QualitySettings.vSyncCount와 Application.targetFrameRate가 목표와 맞는지 확인하세요.");
                    return true;
                default:
                    finding = new PerfFinding(Id, severity, "목표 프레임 미달", evidence,
                        "이 플랫폼은 GPU 시간을 알려 주지 않아 원인을 나누지 못했습니다. Profiler로 CPU와 GPU를 각각 확인하세요.");
                    return true;
            }
        }
    }
}
