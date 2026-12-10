using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PerfHud
{
    /// <summary>
    /// "AI에게 물어보기"의 상대. 보고서 글을 받아 조언 글을 돌려준다.
    /// 패키지는 특정 AI 서비스를 모른다. 프로젝트가 구현해서 <c>PerfHudController.AdvisorClient</c>에 넣는다.
    /// </summary>
    public interface IPerfAdvisorClient
    {
        Task<string> AskAsync(string instructions, string report, CancellationToken cancellationToken);
    }

    /// <summary>
    /// AI에게 보낼 글을 만든다. 숫자 요약과 규칙 진단만 담는다. 씬·오브젝트 이름 같은 프로젝트 내용은 넣지 않는다.
    /// </summary>
    public static class AdvisorReport
    {
        /// <summary>AI에게 주는 지시. 어떤 AI 서비스를 쓰든 같은 지시를 쓴다.</summary>
        public const string Instructions =
            "당신은 Unity 게임 성능 최적화 전문가입니다. 개발자가 게임을 실행하는 중에 성능 HUD가 모은 수치를 보냅니다.\n" +
            "수치와 규칙 기반 진단을 보고, 지금 가장 먼저 해 볼 일을 한국어로 알려 주세요.\n" +
            "- 3~5개 항목, 중요한 것부터. 항목마다 한 줄 이유와 한 줄 확인 방법(어떤 Unity 도구의 어디를 볼지).\n" +
            "- 받은 수치로 알 수 없는 것(어떤 스크립트, 어떤 에셋)은 지어내지 말고, 무엇을 확인하면 알 수 있는지 말하세요.\n" +
            "- 규칙 진단이 틀려 보이면 그렇다고 말하세요.\n" +
            "- 에디터에서 잰 값이면 에디터 오버헤드가 섞여 있다는 점을 고려하세요.\n" +
            "- 짧게. 전체 15줄 이내, 마크다운 제목 없이.";

        public static string Build(in PerfStats recent, in PerfStats window, float budgetMs,
            IReadOnlyList<PerfFinding> findings, MemoryTrend memory, string environment, PerfThresholds thresholds = null)
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(1024);
            var t = thresholds ?? PerfThresholds.Default;

            sb.AppendLine("## 환경");
            sb.AppendLine(string.IsNullOrEmpty(environment) ? "(알 수 없음)" : environment.Trim());
            sb.Append("목표 프레임 시간: ").Append(PerfFormat.Ms(budgetMs)).AppendLine("ms");
            sb.AppendLine();

            AppendStats(sb, "최근 1초", recent, ci);
            AppendStats(sb, $"최근 {window.Seconds.ToString("0", ci)}초 (진단 구간)", window, ci);

            sb.AppendLine("## 메모리 추세");
            if (memory != null && memory.TryGetGrowth(t.MemoryWindowSeconds, t.MemoryEdgeSeconds, out long growth, out float span))
                sb.Append(span.ToString("0", ci)).Append("초 동안 바닥 메모리 변화: ").Append(growth >= 0 ? "+" : "-").AppendLine(PerfFormat.Bytes(growth >= 0 ? growth : -growth));
            else
                sb.AppendLine("아직 기록이 짧음");
            sb.AppendLine();

            sb.AppendLine("## 규칙 기반 진단");
            if (findings == null || findings.Count == 0) sb.AppendLine("없음");
            else
                foreach (var f in findings)
                    sb.Append("- [").Append(f.Severity).Append("] ").Append(f.Title).Append(": ").AppendLine(f.Evidence);

            return sb.ToString();
        }

        private static void AppendStats(StringBuilder sb, string title, in PerfStats s, CultureInfo ci)
        {
            sb.Append("## ").AppendLine(title);
            if (s.Frames == 0)
            {
                sb.AppendLine("표본 없음").AppendLine();
                return;
            }

            sb.Append("FPS ").Append(s.Fps.ToString("0", ci))
              .Append(", 가장 느린 1% FPS ").Append(s.LowFps1Percent.ToString("0", ci))
              .Append(", 프레임 평균/중앙/최대 ").Append(PerfFormat.Ms(s.AvgFrameMs)).Append('/').Append(PerfFormat.Ms(s.MedianFrameMs)).Append('/').Append(PerfFormat.Ms(s.MaxFrameMs)).AppendLine("ms");
            sb.Append("CPU 메인 ").Append(PerfFormat.Ms(s.AvgMainThreadMs))
              .Append("ms, 렌더 스레드 ").Append(PerfFormat.Ms(s.AvgRenderThreadMs))
              .Append("ms, Present 대기 ").Append(PerfFormat.Ms(s.AvgPresentWaitMs))
              .Append("ms, GPU ").Append(PerfFormat.Ms(s.AvgGpuMs)).Append("ms, 판정 ").Append(Bottleneck.Classify(s)).AppendLine();
            sb.Append("GC 할당 평균 ").Append(PerfFormat.Bytes(s.AvgAllocBytes)).Append("/프레임, 할당 프레임 비율 ")
              .Append(PerfSample.Has(s.AllocFrameRatio) ? (s.AllocFrameRatio * 100f).ToString("0", ci) + "%" : "-")
              .Append(", GC 횟수 ").Append(s.GcCount).AppendLine();
            sb.Append("튄 프레임 ").Append(s.Spikes).Append("개 (기준 ").Append(PerfFormat.Ms(s.SpikeThresholdMs)).Append("ms), 그중 GC와 겹침 ").Append(s.SpikesWithGc).AppendLine("개");
            sb.Append("배치 ").Append(PerfFormat.Count(s.AvgBatches))
              .Append(", SetPass ").Append(PerfFormat.Count(s.AvgSetPassCalls))
              .Append(", 삼각형 ").Append(PerfFormat.Count(s.AvgTriangles)).AppendLine();
            sb.AppendLine();
        }
    }
}
