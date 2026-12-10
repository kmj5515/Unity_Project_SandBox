using System.Globalization;

namespace PerfHud
{
    /// <summary>
    /// 몇 분 동안 메모리 바닥이 계속 오른다. GC가 수거한 뒤에도 줄지 않으면 누수를 의심한다.
    /// 로딩 직후처럼 정상적으로 느는 구간도 걸릴 수 있어서 심각도는 경고에 둔다.
    /// </summary>
    public sealed class MemoryGrowthRule : IPerfRule
    {
        public string Id => "memory-growth";

        public bool Check(in PerfContext context, out PerfFinding finding)
        {
            finding = default;
            var t = context.Thresholds;
            if (context.Memory == null) return false;
            if (!context.Memory.TryGetGrowth(t.MemoryWindowSeconds, t.MemoryEdgeSeconds, out long growth, out float span)) return false;
            if (growth < t.MemoryGrowthBytes) return false;

            finding = new PerfFinding(Id, PerfSeverity.Warning, "메모리가 계속 늘어남",
                $"{(span / 60f).ToString("0.0", CultureInfo.InvariantCulture)}분 동안 바닥 메모리 +{PerfFormat.Bytes(growth)}",
                "씬 전환 뒤에도 줄지 않으면 누수입니다. Memory Profiler로 스냅샷 두 개를 비교하세요. 이벤트 구독 해제, 정적 캐시, 해제하지 않은 Addressables 핸들을 확인합니다.");
            return true;
        }
    }

    /// <summary>SetPass(셰이더·머티리얼 전환)가 많다. 렌더 스레드 비용의 흔한 원인.</summary>
    public sealed class SetPassRule : IPerfRule
    {
        public string Id => "setpass";

        public bool Check(in PerfContext context, out PerfFinding finding)
        {
            finding = default;
            var s = context.Stats;
            float limit = context.Thresholds.SetPassCalls;
            if (!PerfSample.Has(s.AvgSetPassCalls) || s.AvgSetPassCalls < limit) return false;

            finding = new PerfFinding(Id, PerfSeverity.Info, "SetPass가 많음",
                $"SetPass {PerfFormat.Count(s.AvgSetPassCalls)} (기준 {PerfFormat.Count(limit)}) · 배치 {PerfFormat.Count(s.AvgBatches)}",
                "머티리얼과 셰이더 변형 수를 줄이세요. URP라면 SRP Batcher 호환인지 Frame Debugger에서 확인합니다.");
            return true;
        }
    }
}
