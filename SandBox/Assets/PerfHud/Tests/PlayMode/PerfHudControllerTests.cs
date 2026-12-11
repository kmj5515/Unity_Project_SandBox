using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace PerfHud.Tests
{
    public sealed class PerfHudControllerTests
    {
        private GameObject go;
        private PanelSettings panelSettings;
        private readonly List<IPerfHudPanel> registered = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var p in registered) PerfHudPanels.Unregister(p);
            registered.Clear();
            PerfHudController.AdvisorClient = null;
            if (go) Object.Destroy(go);
            if (panelSettings) Object.Destroy(panelSettings);
        }

        private PerfHudController CreateHud()
        {
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            go = new GameObject("PerfHud");
            go.SetActive(false);
            go.AddComponent<UIDocument>().panelSettings = panelSettings;
            var hud = go.AddComponent<PerfHudController>();
            go.SetActive(true);
            return hud;
        }

        private void Register(IPerfHudPanel panel)
        {
            PerfHudPanels.Register(panel);
            registered.Add(panel);
        }

        // ───────────── 측정 ─────────────

        [UnityTest]
        public IEnumerator Sampler_DoesNotAllocate()
        {
            using var sampler = new PerfSampler();
            for (int i = 0; i < 5; i++)
            {
                sampler.Sample(Time.unscaledTime, 16f); // 처음 몇 번은 내부 준비가 있을 수 있다
                yield return null;
            }

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) sampler.Sample(Time.unscaledTime, 16f);
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.EqualTo(0), "매 프레임 부르는 측정은 할당하면 안 된다");
        }

        [UnityTest]
        public IEnumerator Sampler_InEditor_ReportsFrameTimingAndMemory()
        {
            using var sampler = new PerfSampler();
            PerfSample last = default;
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                last = sampler.Sample(Time.unscaledTime, Time.unscaledDeltaTime * 1000f);
            }

            Assert.That(sampler.HasFrameTiming, Is.True, "에디터에서는 FrameTimingManager가 항상 켜져 있다");
            Assert.That(last.TotalMemoryBytes, Is.GreaterThan(0));
            Assert.That(PerfSample.Has(last.GcAllocBytes), Is.True, "에디터에서는 GC 할당 카운터가 나온다");
        }

        // ───────────── 모드와 갱신 ─────────────

        [UnityTest]
        public IEnumerator Hud_RecordsWhileOff_AndCyclesModes()
        {
            var hud = CreateHud();
            Assert.That(hud.Mode, Is.EqualTo(PerfHudMode.Off));

            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(hud.History.Count, Is.GreaterThan(0), "꺼져 있어도 기록은 쌓인다");

            hud.CycleMode();
            Assert.That(hud.Mode, Is.EqualTo(PerfHudMode.Compact));
            hud.CycleMode();
            Assert.That(hud.Mode, Is.EqualTo(PerfHudMode.Full));
            hud.CycleMode();
            Assert.That(hud.Mode, Is.EqualTo(PerfHudMode.Off));
            Assert.That(hud.Recent.Frames, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator Hud_KeepsUpdating_WhileTimeIsStopped()
        {
            var hud = CreateHud();
            float old = Time.timeScale;
            Time.timeScale = 0f;
            try
            {
                for (int i = 0; i < 5; i++) yield return null;
                int count = hud.History.Count;
                for (int i = 0; i < 5; i++) yield return null;
                Assert.That(hud.History.Count, Is.GreaterThan(count));
            }
            finally
            {
                Time.timeScale = old;
            }
        }

        // ───────────── 패널 탭 ─────────────

        private sealed class FakePanel : IPerfHudPanel
        {
            public int Builds;
            public int Refreshes;
            public int VisibleRefreshes;
            public bool Throw;
            public string Title => "게임";

            public void Build(VisualElement root)
            {
                Builds++;
                root.Add(new Label("panel"));
            }

            public void Refresh(float now, bool visible)
            {
                if (Throw) throw new System.InvalidOperationException("panel bug");
                Refreshes++;
                if (visible) VisibleRefreshes++;
            }
        }

        [UnityTest]
        public IEnumerator Panel_IsRefreshedWhileHidden_AndBuiltOnlyWhenShown()
        {
            var panel = new FakePanel();
            Register(panel);
            var hud = CreateHud();
            hud.Mode = PerfHudMode.Full;

            yield return new WaitForSecondsRealtime(0.6f);
            Assert.That(panel.Refreshes, Is.GreaterThan(0), "숨겨져 있어도 관찰은 이어진다");
            Assert.That(panel.VisibleRefreshes, Is.EqualTo(0));
            Assert.That(panel.Builds, Is.EqualTo(0), "보이기 전에는 만들지 않는다");

            hud.NextTab();
            Assert.That(panel.Builds, Is.EqualTo(1));
            Assert.That(panel.VisibleRefreshes, Is.GreaterThan(0));

            hud.NextTab(); // 다시 성능 탭
            hud.NextTab();
            Assert.That(panel.Builds, Is.EqualTo(1), "한 번 만든 화면은 다시 만들지 않는다");
        }

        [UnityTest]
        public IEnumerator Panel_ThatThrows_DoesNotStopTheHud()
        {
            Register(new FakePanel { Throw = true });
            LogAssert.ignoreFailingMessages = true; // 패널 예외는 콘솔에 남긴다(HUD를 만들 때부터 나므로 먼저 켠다)
            try
            {
                var hud = CreateHud();
                int count = hud.History.Count;
                yield return new WaitForSecondsRealtime(0.6f);
                Assert.That(hud.History.Count, Is.GreaterThan(count));
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }
        }

        // ───────────── AI에게 물어보기 ─────────────

        private sealed class FakeAdvisor : IPerfAdvisorClient
        {
            public readonly TaskCompletionSource<string> Answer = new();
            public string Instructions;
            public string Report;
            public int Calls;

            public Task<string> AskAsync(string instructions, string report, CancellationToken cancellationToken)
            {
                Calls++;
                Instructions = instructions;
                Report = report;
                cancellationToken.Register(() => Answer.TrySetCanceled());
                return Answer.Task;
            }
        }

        [UnityTest]
        public IEnumerator Ask_SendsReport_ShowsAnswer_AndIgnoresDoubleClick()
        {
            var advisor = new FakeAdvisor();
            PerfHudController.AdvisorClient = advisor;
            var hud = CreateHud();
            hud.Mode = PerfHudMode.Full;
            for (int i = 0; i < 10; i++) yield return null;

            hud.Ask();
            hud.Ask();
            Assert.That(hud.IsAsking, Is.True);
            Assert.That(advisor.Calls, Is.EqualTo(1), "답을 기다리는 동안 다시 보내지 않는다");
            StringAssert.Contains("## 환경", advisor.Report);
            StringAssert.Contains("규칙 기반 진단", advisor.Report);
            Assert.That(advisor.Instructions, Is.EqualTo(AdvisorReport.Instructions));

            advisor.Answer.SetResult("  GPU부터 보세요  ");
            yield return null;
            Assert.That(hud.IsAsking, Is.False);
            Assert.That(hud.LastAdvice, Is.EqualTo("GPU부터 보세요"));
        }

        [UnityTest]
        public IEnumerator Ask_Failure_IsShownAsMessage()
        {
            var advisor = new FakeAdvisor();
            PerfHudController.AdvisorClient = advisor;
            var hud = CreateHud();
            yield return null;

            hud.Ask();
            LogAssert.ignoreFailingMessages = true;
            advisor.Answer.SetException(new System.Exception("401 인증 실패"));
            yield return null;
            LogAssert.ignoreFailingMessages = false;

            Assert.That(hud.IsAsking, Is.False);
            StringAssert.Contains("401 인증 실패", hud.LastAdvice);
        }

        [UnityTest]
        public IEnumerator Ask_IsCancelled_WhenHudIsDisabled()
        {
            var advisor = new FakeAdvisor();
            PerfHudController.AdvisorClient = advisor;
            var hud = CreateHud();
            yield return null;

            hud.Ask();
            go.SetActive(false);
            yield return null;

            Assert.That(advisor.Answer.Task.IsCanceled, Is.True);
            Assert.That(hud.IsAsking, Is.False);
            Assert.That(hud.LastAdvice, Is.Null);
        }
    }
}
