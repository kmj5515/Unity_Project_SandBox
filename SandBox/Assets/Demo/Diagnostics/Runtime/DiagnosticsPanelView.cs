using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Demo.Diagnostics
{
    /// <summary>
    /// 게임 진단 탭의 화면. 성능 HUD(F9)의 탭 안에 그린다. 창 테두리·배경·제목은 HUD가 그린다.
    /// UXML 없이 코드로 만든다(디버그 도구 하나 때문에 에셋을 늘리지 않으려고).
    /// 모든 요소의 picking을 꺼서 클릭·포커스를 받지 않는다. 게임과 UI 스택의 입력에 끼어들지 않는다.
    /// 줄(Row)은 재사용한다. 갱신할 때마다 요소를 새로 만들지 않고 모자라면 늘리고 남으면 숨긴다.
    /// </summary>
    public sealed class DiagnosticsPanelView
    {
        public static readonly Color AssetColor = new(0.45f, 0.72f, 1f);
        public static readonly Color AudioColor = new(0.5f, 0.86f, 0.55f);
        public static readonly Color UIColor = new(1f, 0.71f, 0.37f);
        private static readonly Color TextColor = new(0.9f, 0.92f, 0.95f);
        private static readonly Color DimColor = new(0.55f, 0.58f, 0.63f);

        private readonly Column assets, audio, ui;
        private readonly List<Label> logLines = new();

        public DiagnosticsPanelView(VisualElement root, int logCapacity)
        {
            var panel = Box(root);
            panel.style.flexGrow = 1; // HUD 전체 화면 크기를 그대로 쓴다

            var columns = Box(panel);
            columns.style.flexDirection = FlexDirection.Row;
            assets = new Column(columns, "에셋 로더", AssetColor);
            audio = new Column(columns, "오디오", AudioColor);
            ui = new Column(columns, "UI 스택", UIColor);

            var logBox = Box(panel);
            logBox.style.marginTop = 8;
            logBox.style.paddingTop = 6;
            logBox.style.borderTopWidth = 1;
            logBox.style.borderTopColor = new Color(1f, 1f, 1f, 0.12f);
            Text(logBox, "타임라인 (최근 순)", 17, DimColor);
            for (int i = 0; i < logCapacity; i++)
            {
                var line = Text(logBox, "", 16, TextColor);
                line.style.display = DisplayStyle.None;
                logLines.Add(line);
            }
        }

        public Column Assets => assets;
        public Column Audio => audio;
        public Column UI => ui;

        public void ShowLog(DiagnosticsLog log, float now)
        {
            for (int i = 0; i < logLines.Count; i++)
            {
                var line = logLines[i];
                if (i >= log.Count)
                {
                    line.style.display = DisplayStyle.None;
                    continue;
                }

                var entry = log[i];
                line.style.display = DisplayStyle.Flex;
                line.text = $"{now - entry.Time,5:0.0}초 전  {entry.Message}";
                line.style.color = ColorOf(entry.Source);
            }
        }

        public static Color ColorOf(DiagnosticsSource source) => source switch
        {
            DiagnosticsSource.Asset => AssetColor,
            DiagnosticsSource.Audio => AudioColor,
            _ => UIColor,
        };

        /// <summary>시스템 하나를 보여 주는 열: 머리말, 요약 몇 줄, 항목 줄들.</summary>
        public sealed class Column
        {
            private readonly Label summary;
            private readonly VisualElement rowsRoot;
            private readonly List<Row> rows = new();
            private int used;

            internal Column(VisualElement parent, string title, Color color)
            {
                var root = Box(parent);
                root.style.flexGrow = 1;
                root.style.flexBasis = 0;
                root.style.marginRight = 16;
                root.style.minWidth = 0;            // 긴 이름이 열을 밀어내지 않게
                root.style.overflow = Overflow.Hidden;

                var head = Text(root, title, 18, color);
                head.style.unityFontStyleAndWeight = FontStyle.Bold;
                summary = Text(root, "", 16, TextColor);
                summary.style.marginBottom = 4;
                summary.style.whiteSpace = WhiteSpace.Normal;
                rowsRoot = Box(root);
            }

            public void SetSummary(string text) => summary.text = text;

            /// <summary>줄 채우기 시작. 이어서 AddRow를 부르고 EndRows로 남은 줄을 숨긴다.</summary>
            public void BeginRows() => used = 0;

            /// <param name="bar">0~1이면 막대를 그린다(해제까지 남은 비율). 음수면 막대를 숨긴다.</param>
            public void AddRow(string name, string info, Color color, float bar = -1f)
            {
                if (used == rows.Count) rows.Add(new Row(rowsRoot));
                rows[used++].Set(name, info, color, bar);
            }

            public void EndRows()
            {
                for (int i = used; i < rows.Count; i++) rows[i].Hide();
            }
        }

        private sealed class Row
        {
            private readonly VisualElement root;
            private readonly Label name;
            private readonly Label info;
            private readonly VisualElement barBack;
            private readonly VisualElement barFill;

            public Row(VisualElement parent)
            {
                root = Box(parent);
                root.style.flexDirection = FlexDirection.Row;
                root.style.alignItems = Align.Center;
                root.style.minHeight = 24; // 글자 크기에 맞춰 늘어나게(고정 높이면 줄이 겹친다)

                name = Text(root, "", 16, TextColor);
                name.style.flexGrow = 1;
                name.style.flexShrink = 1;
                name.style.minWidth = 0; // 줄임표(…)가 나오려면 최소 너비를 풀어야 한다
                name.style.overflow = Overflow.Hidden;
                name.style.textOverflow = TextOverflow.Ellipsis;
                name.style.whiteSpace = WhiteSpace.NoWrap;

                info = Text(root, "", 15, DimColor);
                info.style.flexShrink = 0;
                info.style.marginLeft = 6;
                info.style.unityTextAlign = TextAnchor.MiddleRight;

                barBack = Box(root);
                barBack.style.width = 50;
                barBack.style.height = 5;
                barBack.style.marginLeft = 6;
                barBack.style.flexShrink = 0;
                barBack.style.backgroundColor = new Color(1f, 1f, 1f, 0.12f);
                barFill = Box(barBack);
                barFill.style.height = Length.Percent(100);
                barFill.style.backgroundColor = new Color(1f, 0.55f, 0.35f);
            }

            public void Set(string nameText, string infoText, Color color, float bar)
            {
                root.style.display = DisplayStyle.Flex;
                name.text = nameText;
                name.style.color = color;
                info.text = infoText;
                barBack.style.visibility = bar >= 0f ? Visibility.Visible : Visibility.Hidden;
                if (bar >= 0f) barFill.style.width = Length.Percent(Mathf.Clamp01(bar) * 100f);
            }

            public void Hide() => root.style.display = DisplayStyle.None;
        }

        private static VisualElement Box(VisualElement parent)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            parent.Add(box);
            return box;
        }

        private static Label Text(VisualElement parent, string text, int size, Color color)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.style.fontSize = size;
            label.style.color = color;
            label.style.marginLeft = label.style.marginRight = 0;
            label.style.paddingLeft = label.style.paddingRight = 0;
            parent.Add(label);
            return label;
        }
    }
}
