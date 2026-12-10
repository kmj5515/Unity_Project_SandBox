using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PerfHud
{
    /// <summary>
    /// HUD 화면. UXML·USS 없이 코드로 만든다(패키지를 넣기만 하면 되게).
    /// 클릭을 받는 것은 탭과 "AI에게 물어보기" 버튼뿐이다. 나머지는 picking을 꺼서 게임 입력을 가로채지 않는다.
    /// 진단 줄은 재사용한다(모자라면 늘리고 남으면 숨긴다).
    /// </summary>
    public sealed class PerfHudView
    {
        public static readonly Color TextColor = new(0.9f, 0.92f, 0.95f);
        public static readonly Color DimColor = new(0.58f, 0.61f, 0.66f);
        public static readonly Color GoodColor = new(0.43f, 0.86f, 0.51f);
        public static readonly Color WarnColor = new(1f, 0.78f, 0.31f);
        public static readonly Color BadColor = new(1f, 0.37f, 0.33f);
        private static readonly Color BackColor = new(0.04f, 0.05f, 0.07f, 0.86f);
        private static readonly Color TabOnColor = new(1f, 1f, 1f, 0.16f);

        private readonly VisualElement compact;
        private readonly Label compactText;
        private readonly VisualElement full;
        private readonly VisualElement tabBar;
        private readonly VisualElement pages;
        private readonly VisualElement perfPage;

        private readonly Label fpsLine;
        private readonly FrameGraph graph;
        private readonly Label timeLine;
        private readonly Label memoryLine;
        private readonly Label gcLine;
        private readonly Label renderLine;
        private readonly Label noteLine;

        private readonly VisualElement findingsRoot;
        private readonly Label noFindings;
        private readonly List<FindingRow> findingRows = new();
        private readonly Button askButton;
        private readonly Label adviceText;

        private readonly List<Button> tabs = new();
        private readonly List<VisualElement> panelPages = new();
        private readonly List<bool> panelBuilt = new();
        private int selectedTab;

        public event Action AskClicked;
        public event Action<int> TabClicked;

        public PerfHudView(VisualElement root)
        {
            root.pickingMode = PickingMode.Ignore;

            // ── 한 줄 모드 ──
            compact = Box(root);
            compact.style.position = Position.Absolute;
            compact.style.left = 8;
            compact.style.top = 6;
            compact.style.paddingLeft = compact.style.paddingRight = 8;
            compact.style.paddingTop = compact.style.paddingBottom = 3;
            compact.style.backgroundColor = BackColor;
            SetRadius(compact, 4);
            compactText = Text(compact, "", 13, TextColor);
            compactText.style.whiteSpace = WhiteSpace.NoWrap;

            // ── 전체 모드 ──
            full = Box(root);
            full.style.position = Position.Absolute;
            full.style.left = 8;
            full.style.top = 6;
            full.style.minWidth = 560;
            full.style.paddingLeft = full.style.paddingRight = 12;
            full.style.paddingTop = full.style.paddingBottom = 10;
            full.style.backgroundColor = BackColor;
            SetRadius(full, 6);

            var header = Box(full);
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 6;
            var title = Text(header, "성능 HUD", 15, TextColor);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginRight = 12;
            tabBar = Box(header);
            tabBar.style.flexDirection = FlexDirection.Row;
            tabBar.style.flexGrow = 1;
            Text(header, "F9 모드 · Shift+F9 탭", 11, DimColor);

            pages = Box(full);

            perfPage = Box(pages);
            perfPage.style.width = 536;
            fpsLine = Text(perfPage, "", 14, TextColor);
            fpsLine.style.unityFontStyleAndWeight = FontStyle.Bold;
            graph = new FrameGraph();
            graph.style.height = 56;
            graph.style.marginTop = 4;
            graph.style.marginBottom = 4;
            graph.style.backgroundColor = new Color(1f, 1f, 1f, 0.05f);
            perfPage.Add(graph);
            timeLine = Text(perfPage, "", 12, TextColor);
            memoryLine = Text(perfPage, "", 12, TextColor);
            gcLine = Text(perfPage, "", 12, TextColor);
            renderLine = Text(perfPage, "", 12, TextColor);
            noteLine = Text(perfPage, "", 11, DimColor);
            noteLine.style.whiteSpace = WhiteSpace.Normal;

            var findingsBox = Box(perfPage);
            findingsBox.style.marginTop = 8;
            findingsBox.style.paddingTop = 6;
            findingsBox.style.borderTopWidth = 1;
            findingsBox.style.borderTopColor = new Color(1f, 1f, 1f, 0.12f);
            var findingsHead = Text(findingsBox, "진단", 13, DimColor);
            findingsHead.style.marginBottom = 2;
            findingsRoot = Box(findingsBox);
            noFindings = Text(findingsRoot, "문제 없음", 12, GoodColor);

            var askRow = Box(findingsBox);
            askRow.style.flexDirection = FlexDirection.Row;
            askRow.style.justifyContent = Justify.FlexEnd;
            askRow.style.marginTop = 6;
            askButton = new Button(() => AskClicked?.Invoke()) { text = "AI에게 물어보기" };
            askButton.style.fontSize = 12;
            askButton.focusable = false; // 게임패드·키보드 포커스를 가져가지 않게
            askRow.Add(askButton);
            adviceText = Text(findingsBox, "", 12, TextColor);
            adviceText.style.whiteSpace = WhiteSpace.Normal;
            adviceText.style.marginTop = 4;

            SetMode(PerfHudMode.Off);
        }

        public void SetMode(PerfHudMode mode)
        {
            compact.style.display = mode == PerfHudMode.Compact ? DisplayStyle.Flex : DisplayStyle.None;
            full.style.display = mode == PerfHudMode.Full ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ───────────── 탭 ─────────────

        /// <summary>탭 0은 성능, 1부터는 등록된 패널.</summary>
        public void SetPanels(IReadOnlyList<IPerfHudPanel> panels)
        {
            tabBar.Clear();
            tabs.Clear();
            foreach (var page in panelPages) page.RemoveFromHierarchy();
            panelPages.Clear();
            panelBuilt.Clear();

            AddTab("성능", 0);
            for (int i = 0; i < panels.Count; i++)
            {
                AddTab(panels[i].Title, i + 1);
                var page = Box(pages);
                panelPages.Add(page);
                panelBuilt.Add(false);
            }

            // 패널이 하나도 없으면 탭 줄 자체가 필요 없다.
            tabBar.style.visibility = panels.Count > 0 ? Visibility.Visible : Visibility.Hidden;
            SelectTab(Mathf.Clamp(selectedTab, 0, panels.Count), panels);
        }

        public int SelectedTab => selectedTab;
        public int TabCount => tabs.Count;

        public void SelectTab(int index, IReadOnlyList<IPerfHudPanel> panels)
        {
            selectedTab = Mathf.Clamp(index, 0, tabs.Count - 1);
            perfPage.style.display = selectedTab == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < panelPages.Count; i++)
            {
                bool on = selectedTab == i + 1;
                panelPages[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (on && !panelBuilt[i])
                {
                    panelBuilt[i] = true;
                    panels[i].Build(panelPages[i]);
                }
            }
            for (int i = 0; i < tabs.Count; i++)
                tabs[i].style.backgroundColor = i == selectedTab ? TabOnColor : Color.clear;
        }

        private void AddTab(string label, int index)
        {
            var tab = new Button(() => TabClicked?.Invoke(index)) { text = label, focusable = false };
            tab.style.fontSize = 12;
            tab.style.marginLeft = 0;
            tab.style.marginRight = 4;
            tab.style.paddingLeft = tab.style.paddingRight = 8;
            tab.style.color = TextColor;
            tab.style.borderTopWidth = tab.style.borderBottomWidth = tab.style.borderLeftWidth = tab.style.borderRightWidth = 0;
            tabBar.Add(tab);
            tabs.Add(tab);
        }

        // ───────────── 성능 표시 ─────────────

        public void ShowCompact(in PerfStats recent, float budgetMs, int findingCount, long totalMemory)
        {
            string warn = findingCount > 0 ? $"  진단 {findingCount}" : "";
            compactText.text =
                $"FPS {recent.Fps:0}  {PerfFormat.Ms(recent.AvgFrameMs)}ms  CPU {PerfFormat.Ms(recent.AvgMainThreadMs)}  GPU {PerfFormat.Ms(recent.AvgGpuMs)}  " +
                $"GC {PerfFormat.Bytes(recent.AvgAllocBytes)}  메모리 {PerfFormat.Bytes(totalMemory)}{warn}";
            compactText.style.color = HealthColor(recent.AvgFrameMs, budgetMs);
        }

        public void ShowPerf(in PerfStats recent, in PerfStats window, float budgetMs, SampleHistory history, in PerfSample latest, string note)
        {
            fpsLine.text = $"FPS {recent.Fps:0}   (가장 느린 1%: {window.LowFps1Percent:0})   프레임 {PerfFormat.Ms(recent.AvgFrameMs)}ms / 목표 {PerfFormat.Ms(budgetMs)}ms";
            fpsLine.style.color = HealthColor(recent.AvgFrameMs, budgetMs);
            graph.Show(history, budgetMs);
            timeLine.text = $"CPU 메인 {PerfFormat.Ms(recent.AvgMainThreadMs)}   렌더 {PerfFormat.Ms(recent.AvgRenderThreadMs)}   GPU {PerfFormat.Ms(recent.AvgGpuMs)}   " +
                            $"Present 대기 {PerfFormat.Ms(recent.AvgPresentWaitMs)}  (ms)   판정 {KindName(Bottleneck.Classify(recent))}";
            memoryLine.text = $"메모리 {PerfFormat.Bytes(latest.TotalMemoryBytes)}   (GC 힙 {PerfFormat.Bytes(latest.GcHeapBytes)}, 그래픽 {PerfFormat.Bytes(latest.GfxMemoryBytes)})";
            gcLine.text = $"GC 할당 {PerfFormat.Bytes(recent.AvgAllocBytes)}/프레임   GC {window.GcCount}회/{window.Seconds:0}초   튄 프레임 {window.Spikes}개";
            renderLine.text = $"배치 {PerfFormat.Count(recent.AvgBatches)}   SetPass {PerfFormat.Count(recent.AvgSetPassCalls)}   삼각형 {PerfFormat.Count(recent.AvgTriangles)}";
            noteLine.text = note ?? "";
            noteLine.style.display = string.IsNullOrEmpty(note) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void ShowFindings(IReadOnlyList<PerfFinding> findings)
        {
            noFindings.style.display = findings.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < findings.Count; i++)
            {
                if (i == findingRows.Count) findingRows.Add(new FindingRow(findingsRoot));
                findingRows[i].Set(findings[i]);
            }
            for (int i = findings.Count; i < findingRows.Count; i++) findingRows[i].Hide();
        }

        /// <param name="available">AI 상대가 연결돼 있다. 없으면 버튼을 숨긴다.</param>
        public void ShowAdvice(bool available, bool busy, string text)
        {
            askButton.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
            askButton.SetEnabled(!busy);
            askButton.text = busy ? "AI가 생각하는 중..." : "AI에게 물어보기";
            adviceText.text = text ?? "";
            adviceText.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public static Color HealthColor(float frameMs, float budgetMs)
        {
            if (frameMs <= 0f || budgetMs <= 0f) return TextColor;
            if (frameMs <= budgetMs * 1.05f) return GoodColor;
            return frameMs <= budgetMs * 1.5f ? WarnColor : BadColor;
        }

        private static string KindName(BottleneckKind kind) => kind switch
        {
            BottleneckKind.Gpu => "GPU",
            BottleneckKind.MainThread => "CPU 메인",
            BottleneckKind.RenderThread => "렌더 스레드",
            BottleneckKind.PresentLimited => "vsync 대기",
            BottleneckKind.Balanced => "고르게 바쁨",
            _ => "알 수 없음",
        };

        private sealed class FindingRow
        {
            private readonly VisualElement root;
            private readonly Label title;
            private readonly Label evidence;
            private readonly Label suggestion;

            public FindingRow(VisualElement parent)
            {
                root = Box(parent);
                root.style.marginBottom = 4;
                title = Text(root, "", 13, WarnColor);
                title.style.unityFontStyleAndWeight = FontStyle.Bold;
                evidence = Text(root, "", 12, TextColor);
                evidence.style.whiteSpace = WhiteSpace.Normal;
                suggestion = Text(root, "", 12, DimColor);
                suggestion.style.whiteSpace = WhiteSpace.Normal;
            }

            public void Set(in PerfFinding finding)
            {
                root.style.display = DisplayStyle.Flex;
                string mark = finding.Severity switch
                {
                    PerfSeverity.Critical => "[심각]",
                    PerfSeverity.Warning => "[경고]",
                    _ => "[참고]",
                };
                title.text = $"{mark} {finding.Title}";
                title.style.color = finding.Severity switch
                {
                    PerfSeverity.Critical => BadColor,
                    PerfSeverity.Warning => WarnColor,
                    _ => TextColor,
                };
                evidence.text = finding.Evidence;
                suggestion.text = "→ " + finding.Suggestion;
            }

            public void Hide() => root.style.display = DisplayStyle.None;
        }

        // ───────────── 요소 도우미 ─────────────

        internal static VisualElement Box(VisualElement parent)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            parent.Add(box);
            return box;
        }

        internal static Label Text(VisualElement parent, string text, int size, Color color)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.style.fontSize = size;
            label.style.color = color;
            label.style.marginLeft = label.style.marginRight = 0;
            label.style.paddingLeft = label.style.paddingRight = 0;
            parent.Add(label);
            return label;
        }

        private static void SetRadius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
        }
    }
}
