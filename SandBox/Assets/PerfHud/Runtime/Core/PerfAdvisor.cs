using System;
using System.Collections.Generic;

namespace PerfHud
{
    public enum PerfSeverity
    {
        Info,
        Warning,
        Critical,
    }

    /// <summary>진단 하나: 무엇이 문제인지(Title), 근거 숫자(Evidence), 해 볼 것(Suggestion).</summary>
    public readonly struct PerfFinding
    {
        public readonly string RuleId;
        public readonly PerfSeverity Severity;
        public readonly string Title;
        public readonly string Evidence;
        public readonly string Suggestion;

        public PerfFinding(string ruleId, PerfSeverity severity, string title, string evidence, string suggestion)
        {
            RuleId = ruleId;
            Severity = severity;
            Title = title;
            Evidence = evidence;
            Suggestion = suggestion;
        }
    }

    /// <summary>규칙이 판단할 때 보는 것.</summary>
    public readonly struct PerfContext
    {
        /// <summary>진단 구간(기본 최근 10초)의 요약.</summary>
        public readonly PerfStats Stats;
        public readonly float BudgetMs;
        public readonly MemoryTrend Memory;
        public readonly PerfThresholds Thresholds;

        public PerfContext(in PerfStats stats, float budgetMs, MemoryTrend memory, PerfThresholds thresholds)
        {
            Stats = stats;
            BudgetMs = budgetMs;
            Memory = memory;
            Thresholds = thresholds ?? PerfThresholds.Default;
        }
    }

    /// <summary>진단 규칙 하나. 조건이 맞으면 true와 진단 내용을 낸다. 상태를 갖지 않는다(지속 시간은 PerfAdvisor가 본다).</summary>
    public interface IPerfRule
    {
        string Id { get; }
        bool Check(in PerfContext context, out PerfFinding finding);
    }

    /// <summary>
    /// 규칙들을 돌려 지금 보여 줄 진단 목록을 만든다.
    /// 깜빡임을 막으려고, 조건이 showAfter초 이어져야 나타나고 hideAfter초 사라져 있어야 없어진다.
    /// 보이는 동안에는 숫자(Evidence)를 최신 값으로 바꾼다.
    /// </summary>
    public sealed class PerfAdvisor
    {
        private readonly IPerfRule[] rules;
        private readonly float showAfter;
        private readonly float hideAfter;
        private readonly float[] hitSince;
        private readonly float[] missSince;
        private readonly bool[] active;
        private readonly PerfFinding[] latest;
        private readonly List<PerfFinding> findings = new();

        public PerfAdvisor(IReadOnlyList<IPerfRule> rules = null, float showAfterSeconds = 2f, float hideAfterSeconds = 2f)
        {
            this.rules = rules != null ? new List<IPerfRule>(rules).ToArray() : DefaultRules();
            showAfter = showAfterSeconds;
            hideAfter = hideAfterSeconds;
            hitSince = new float[this.rules.Length];
            missSince = new float[this.rules.Length];
            active = new bool[this.rules.Length];
            latest = new PerfFinding[this.rules.Length];
            Reset();
        }

        public static IPerfRule[] DefaultRules() => new IPerfRule[]
        {
            new BottleneckRule(),
            new GcHitchRule(),
            new HitchRule(),
            new PerFrameAllocationRule(),
            new MemoryGrowthRule(),
            new SetPassRule(),
        };

        /// <summary>지금 보이는 진단. 심각한 것부터, 같으면 규칙 순서.</summary>
        public IReadOnlyList<PerfFinding> Findings => findings;

        public void Reset()
        {
            for (int i = 0; i < rules.Length; i++)
            {
                hitSince[i] = float.NaN;
                missSince[i] = float.NaN;
                active[i] = false;
            }
            findings.Clear();
        }

        public void Evaluate(in PerfContext context, float now)
        {
            for (int i = 0; i < rules.Length; i++)
            {
                bool hit;
                PerfFinding finding;
                try
                {
                    hit = rules[i].Check(context, out finding);
                }
                catch (Exception)
                {
                    // 규칙 하나의 버그가 HUD 전체를 멈추지 않게 한다. 그 규칙은 이번 판정에서 빠진다.
                    hit = false;
                    finding = default;
                }

                if (hit)
                {
                    missSince[i] = float.NaN;
                    if (float.IsNaN(hitSince[i])) hitSince[i] = now;
                    if (!active[i] && now - hitSince[i] >= showAfter) active[i] = true;
                    if (active[i]) latest[i] = finding;
                }
                else
                {
                    hitSince[i] = float.NaN;
                    if (!active[i]) continue;
                    if (float.IsNaN(missSince[i])) missSince[i] = now;
                    if (now - missSince[i] >= hideAfter) active[i] = false;
                }
            }

            findings.Clear();
            for (int severity = (int)PerfSeverity.Critical; severity >= (int)PerfSeverity.Info; severity--)
                for (int i = 0; i < rules.Length; i++)
                    if (active[i] && (int)latest[i].Severity == severity)
                        findings.Add(latest[i]);
        }
    }

    /// <summary>규칙 기준값. 모바일이면 SetPass 등을 낮춘다.</summary>
    public sealed class PerfThresholds
    {
        /// <summary>기준값을 안 넘겼을 때 쓰는 공용 기본값. 바꾸지 말고 새 인스턴스를 만들어 넘긴다.</summary>
        internal static readonly PerfThresholds Default = new();

        /// <summary>평균 프레임이 목표의 이 배수를 넘으면 "목표 미달"로 본다.</summary>
        public float FrameMissFactor = 1.1f;
        /// <summary>이 배수를 넘으면 심각.</summary>
        public float FrameCriticalFactor = 1.5f;

        /// <summary>할당 프레임 비율이 이 이상이고 평균이 AllocBytesPerFrame 이상이면 "매 프레임 할당".</summary>
        public float AllocFrameRatio = 0.8f;
        public float AllocBytesPerFrame = 256f;

        /// <summary>GC와 무관한 튄 프레임이 이 개수 이상이면 "끊김".</summary>
        public int HitchSpikes = 3;
        /// <summary>GC와 겹친 튄 프레임이 이 개수 이상이면 "GC 끊김".</summary>
        public int GcHitchSpikes = 2;

        public float MemoryWindowSeconds = 120f;
        public float MemoryEdgeSeconds = 15f;
        public long MemoryGrowthBytes = 50L * 1024 * 1024;

        public float SetPassCalls = 300f;
    }
}
