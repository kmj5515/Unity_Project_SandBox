using System.Collections.Generic;
using NUnit.Framework;

namespace PerfHud.Tests
{
    public sealed class PerfCoreTests
    {
        private const float Budget = 16.67f;

        // ───────────── 도우미 ─────────────

        private static PerfSample Frame(float time, float frameMs, float main = 5f, float render = 3f, float gpu = 4f,
            float wait = 0f, long alloc = 0, bool gc = false, long setPass = 50)
        {
            var s = PerfSample.FrameOnly(time, frameMs);
            s.MainThreadMs = main;
            s.RenderThreadMs = render;
            s.GpuMs = gpu;
            s.PresentWaitMs = wait;
            s.GcAllocBytes = alloc;
            s.GcCollected = gc;
            s.SetPassCalls = setPass;
            s.Batches = setPass * 2;
            s.Triangles = 100_000;
            return s;
        }

        /// <summary>60fps로 seconds초 동안 같은 프레임을 채운다. make(i, time)로 프레임마다 바꿀 수 있다.</summary>
        private static SampleHistory Fill(float seconds, System.Func<int, float, PerfSample> make, int capacity = 2400)
        {
            var h = new SampleHistory(capacity);
            int frames = (int)System.Math.Round(seconds * 60);
            for (int i = 0; i < frames; i++) h.Add(make(i, i / 60f));
            return h;
        }

        private static PerfStats Stats(SampleHistory h) => new PerfStatsCalculator(h.Capacity).Compute(h, float.NegativeInfinity, Budget);

        private static PerfContext Context(in PerfStats s, MemoryTrend memory = null) => new(s, Budget, memory, null);

        // ───────────── 링 버퍼 ─────────────

        [Test]
        public void History_WhenFull_DropsOldest_AndKeepsOrder()
        {
            var h = new SampleHistory(3);
            for (int i = 0; i < 5; i++) h.Add(PerfSample.FrameOnly(i, i));

            Assert.That(h.Count, Is.EqualTo(3));
            Assert.That(h[0].Time, Is.EqualTo(2f));
            Assert.That(h.Latest.Time, Is.EqualTo(4f));
            Assert.That(h.IndexFrom(3f), Is.EqualTo(1));
            Assert.That(h.IndexFrom(10f), Is.EqualTo(3));
        }

        // ───────────── 통계 ─────────────

        [Test]
        public void Stats_AveragesFrames_AndFindsSlowestOnePercent()
        {
            // 100프레임 중 1개만 50ms. 평균은 조금 오르고, 가장 느린 1% 경계는 그 프레임이 된다.
            var h = Fill(100 / 60f, (i, t) => Frame(t, i == 50 ? 50f : 10f));
            var s = Stats(h);

            Assert.That(s.Frames, Is.EqualTo(100));
            Assert.That(s.AvgFrameMs, Is.EqualTo(10.4f).Within(0.01f));
            Assert.That(s.MedianFrameMs, Is.EqualTo(10f));
            Assert.That(s.P99FrameMs, Is.EqualTo(10f), "100개 중 99번째까지는 10ms");
            Assert.That(s.MaxFrameMs, Is.EqualTo(50f));
            Assert.That(s.Spikes, Is.EqualTo(1));
        }

        [Test]
        public void Stats_MissingValues_StayMissing_InsteadOfZero()
        {
            var h = new SampleHistory(10);
            for (int i = 0; i < 5; i++) h.Add(PerfSample.FrameOnly(i, 16f));
            var s = Stats(h);

            Assert.That(s.AvgGpuMs, Is.EqualTo(-1f));
            Assert.That(s.AvgAllocBytes, Is.EqualTo(-1f));
            Assert.That(s.AllocFrameRatio, Is.EqualTo(-1f));
            Assert.That(s.AvgSetPassCalls, Is.EqualTo(-1f));
            Assert.That(PerfFormat.Ms(s.AvgGpuMs), Is.EqualTo("-"));
        }

        [Test]
        public void Stats_OnlyLooksAtSamplesAfterFromTime()
        {
            var h = Fill(2f, (i, t) => Frame(t, t < 1f ? 40f : 10f));
            var s = new PerfStatsCalculator(h.Capacity).Compute(h, 1f, Budget);

            Assert.That(s.AvgFrameMs, Is.EqualTo(10f));
            Assert.That(s.Frames, Is.EqualTo(60));
        }

        [Test]
        public void Stats_SpikeNextToGc_CountsAsGcSpike()
        {
            // 스파이크 다음 프레임에 GC 표시가 있어도 같은 사건으로 본다(측정이 한 프레임 밀릴 수 있다).
            var h = Fill(1f, (i, t) => Frame(t, i is 10 or 30 ? 60f : 10f, gc: i is 11 or 45));
            var s = Stats(h);

            Assert.That(s.Spikes, Is.EqualTo(2));
            Assert.That(s.SpikesWithGc, Is.EqualTo(1));
            Assert.That(s.GcCount, Is.EqualTo(2));
        }

        // ───────────── 병목 판정 ─────────────

        [TestCase(30f, 10f, 5f, 29f, 0f, BottleneckKind.Gpu)]
        [TestCase(30f, 28f, 5f, 10f, 0f, BottleneckKind.MainThread)]
        [TestCase(30f, 10f, 27f, 10f, 0f, BottleneckKind.RenderThread)]
        [TestCase(16.7f, 6f, 4f, 5f, 10f, BottleneckKind.PresentLimited)]
        [TestCase(30f, 27f, 5f, 27f, 0f, BottleneckKind.Balanced)]
        [TestCase(30f, 27f, 5f, -1f, 0f, BottleneckKind.Indeterminate)]
        public void Bottleneck_FollowsUnityFrameTimingRule(float frame, float main, float render, float gpu, float wait, BottleneckKind expected)
        {
            var s = new PerfStats
            {
                AvgFrameMs = frame, AvgMainThreadMs = main, AvgRenderThreadMs = render, AvgGpuMs = gpu, AvgPresentWaitMs = wait,
            };
            Assert.That(Bottleneck.Classify(s), Is.EqualTo(expected));
        }

        [Test]
        public void BottleneckRule_IsQuiet_WhileTargetIsMet_EvenIfGpuIsTheBusiestPart()
        {
            var s = Stats(Fill(2f, (i, t) => Frame(t, 16f, main: 3f, gpu: 15f)));
            Assert.That(new BottleneckRule().Check(Context(s), out _), Is.False);
        }

        [Test]
        public void BottleneckRule_NamesGpu_AndGetsCritical_WhenFarOverBudget()
        {
            var s = Stats(Fill(2f, (i, t) => Frame(t, 30f, main: 8f, render: 6f, gpu: 29f)));
            Assert.That(new BottleneckRule().Check(Context(s), out var f), Is.True);
            Assert.That(f.Title, Is.EqualTo("GPU 병목"));
            Assert.That(f.Severity, Is.EqualTo(PerfSeverity.Critical));
            StringAssert.Contains("GPU 29.0", f.Evidence);
        }

        // ───────────── 할당·끊김 규칙 ─────────────

        [Test]
        public void AllocationRule_IgnoresOccasionalAllocations_LikeTheHudRefreshingText()
        {
            // 초당 4번(HUD 글자 갱신 주기)만 2KB 할당.
            var s = Stats(Fill(5f, (i, t) => Frame(t, 16f, alloc: i % 15 == 0 ? 2048 : 0)));
            Assert.That(new PerFrameAllocationRule().Check(Context(s), out _), Is.False);
        }

        [Test]
        public void AllocationRule_Fires_WhenAlmostEveryFrameAllocates()
        {
            var s = Stats(Fill(5f, (i, t) => Frame(t, 16f, alloc: i % 10 == 0 ? 0 : 1024)));
            Assert.That(new PerFrameAllocationRule().Check(Context(s), out var f), Is.True);
            StringAssert.Contains("90%", f.Evidence);
        }

        [Test]
        public void GcHitch_AndPlainHitch_DoNotFireTogether()
        {
            var gcSpikes = Stats(Fill(10f, (i, t) => Frame(t, i % 120 == 0 ? 80f : 10f, gc: i % 120 == 0)));
            var plainSpikes = Stats(Fill(10f, (i, t) => Frame(t, i % 120 == 0 ? 80f : 10f)));

            Assert.That(new GcHitchRule().Check(Context(gcSpikes), out _), Is.True);
            Assert.That(new HitchRule().Check(Context(gcSpikes), out _), Is.False);
            Assert.That(new GcHitchRule().Check(Context(plainSpikes), out _), Is.False);
            Assert.That(new HitchRule().Check(Context(plainSpikes), out _), Is.True);
        }

        [Test]
        public void SetPassRule_UsesThreshold_AndSkipsWhenNotMeasured()
        {
            var many = Stats(Fill(1f, (i, t) => Frame(t, 16f, setPass: 400)));
            var few = Stats(Fill(1f, (i, t) => Frame(t, 16f, setPass: 100)));
            var unknown = Stats(Fill(1f, (i, t) => Frame(t, 16f, setPass: -1)));

            Assert.That(new SetPassRule().Check(Context(many), out _), Is.True);
            Assert.That(new SetPassRule().Check(Context(few), out _), Is.False);
            Assert.That(new SetPassRule().Check(Context(unknown), out _), Is.False);
        }

        // ───────────── 메모리 추세 ─────────────

        [Test]
        public void MemoryTrend_SawtoothWithFlatFloor_IsNotGrowth()
        {
            // GC 톱니: 100MB에서 200MB까지 쌓였다가 다시 100MB로. 바닥은 그대로다.
            var m = new MemoryTrend();
            for (int sec = 0; sec <= 180; sec++) m.Add(sec, (100 + sec % 30 * 3) * MB);

            Assert.That(m.TryGetGrowth(120f, 15f, out long growth, out _), Is.True);
            Assert.That(growth, Is.EqualTo(0));
            Assert.That(new MemoryGrowthRule().Check(Context(default, m), out _), Is.False);
        }

        [Test]
        public void MemoryTrend_RisingFloor_IsGrowth()
        {
            var m = new MemoryTrend();
            for (int sec = 0; sec <= 180; sec++) m.Add(sec, (100 + sec + sec % 30 * 3) * MB);

            Assert.That(new MemoryGrowthRule().Check(Context(default, m), out var f), Is.True);
            StringAssert.Contains("2.0분", f.Evidence);
        }

        [Test]
        public void MemoryTrend_NeedsTheWholeWindow_AndSkipsSamplesInsideInterval()
        {
            var m = new MemoryTrend(intervalSeconds: 1f);
            for (int i = 0; i < 240; i++) m.Add(i * 0.25f, i * MB); // 60초, 0.25초마다

            Assert.That(m.Count, Is.EqualTo(60), "1초 간격만 기록");
            Assert.That(m.TryGetGrowth(120f, 15f, out _, out _), Is.False, "2분이 안 쌓였으면 판단하지 않음");
        }

        private const long MB = 1024 * 1024;

        // ───────────── 진단 목록(지속 시간) ─────────────

        private sealed class ToggleRule : IPerfRule
        {
            public bool On;
            public PerfSeverity Severity = PerfSeverity.Warning;
            public string Evidence = "e";
            public string Id { get; set; } = "toggle";

            public bool Check(in PerfContext context, out PerfFinding finding)
            {
                finding = new PerfFinding(Id, Severity, Id, Evidence, "s");
                return On;
            }
        }

        private sealed class ThrowingRule : IPerfRule
        {
            public string Id => "throws";
            public bool Check(in PerfContext context, out PerfFinding finding) => throw new System.InvalidOperationException();
        }

        [Test]
        public void Advisor_ShowsAfterTwoSeconds_AndHidesAfterTwoSecondsClear()
        {
            var rule = new ToggleRule { On = true };
            var advisor = new PerfAdvisor(new IPerfRule[] { rule });
            var ctx = Context(default);

            advisor.Evaluate(ctx, 0f);
            advisor.Evaluate(ctx, 1.9f);
            Assert.That(advisor.Findings, Is.Empty, "한 번 튄 것으로는 안 보임");
            advisor.Evaluate(ctx, 2f);
            Assert.That(advisor.Findings, Has.Count.EqualTo(1));

            rule.Evidence = "updated";
            advisor.Evaluate(ctx, 2.5f);
            Assert.That(advisor.Findings[0].Evidence, Is.EqualTo("updated"), "보이는 동안 숫자는 최신으로");

            rule.On = false;
            advisor.Evaluate(ctx, 3f);
            advisor.Evaluate(ctx, 4.9f);
            Assert.That(advisor.Findings, Has.Count.EqualTo(1), "잠깐 사라져도 남아 있음");
            advisor.Evaluate(ctx, 5f);
            Assert.That(advisor.Findings, Is.Empty);
        }

        [Test]
        public void Advisor_FlickeringCondition_NeverShows()
        {
            var rule = new ToggleRule();
            var advisor = new PerfAdvisor(new IPerfRule[] { rule });
            for (int i = 0; i < 40; i++)
            {
                rule.On = i % 2 == 0;
                advisor.Evaluate(Context(default), i * 0.25f);
            }
            Assert.That(advisor.Findings, Is.Empty);
        }

        [Test]
        public void Advisor_OrdersBySeverity_AndSurvivesAThrowingRule()
        {
            var info = new ToggleRule { On = true, Id = "info", Severity = PerfSeverity.Info };
            var critical = new ToggleRule { On = true, Id = "critical", Severity = PerfSeverity.Critical };
            var advisor = new PerfAdvisor(new IPerfRule[] { info, new ThrowingRule(), critical }, showAfterSeconds: 0f);

            advisor.Evaluate(Context(default), 0f);

            Assert.That(advisor.Findings, Has.Count.EqualTo(2));
            Assert.That(advisor.Findings[0].RuleId, Is.EqualTo("critical"));
            Assert.That(advisor.Findings[1].RuleId, Is.EqualTo("info"));
        }

        [Test]
        public void Advisor_DefaultRules_OnHealthyFrames_SayNothing()
        {
            var history = Fill(10f, (i, t) => Frame(t, 16.6f, main: 6f, render: 4f, gpu: 7f, wait: 9f, alloc: i % 15 == 0 ? 512 : 0));
            var advisor = new PerfAdvisor(showAfterSeconds: 0f);
            advisor.Evaluate(Context(Stats(history)), 0f);
            Assert.That(advisor.Findings, Is.Empty);
        }

        // ───────────── AI 보고서 ─────────────

        [Test]
        public void Report_HasNumbersAndFindings_ButOnlyWhatWasGiven()
        {
            var h = Fill(10f, (i, t) => Frame(t, 30f, main: 8f, render: 6f, gpu: 29f));
            var s = Stats(h);
            var findings = new List<PerfFinding> { new("bottleneck", PerfSeverity.Critical, "GPU 병목", "GPU 29.0ms", "…") };

            string report = AdvisorReport.Build(s, s, Budget, findings, new MemoryTrend(), "Windows, Direct3D11");

            StringAssert.Contains("Windows, Direct3D11", report);
            StringAssert.Contains("GPU 29.0ms", report);
            StringAssert.Contains("[Critical] GPU 병목", report);
            StringAssert.Contains("판정 Gpu", report);
            StringAssert.Contains("아직 기록이 짧음", report);
        }

        [Test]
        public void Report_WithNoSamples_StillBuilds()
        {
            string report = AdvisorReport.Build(default, default, Budget, null, null, null);
            StringAssert.Contains("표본 없음", report);
            StringAssert.Contains("규칙 기반 진단\n없음", report.Replace("\r\n", "\n"));
        }
    }
}
