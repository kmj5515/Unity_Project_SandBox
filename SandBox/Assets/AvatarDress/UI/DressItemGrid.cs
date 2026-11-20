using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace AvatarDress.UI
{
    /// <summary>셀 하나의 표시 상태.</summary>
    internal enum DressCellState
    {
        Normal,
        Selected,
        Loading,
        Failed,
    }

    /// <summary>
    /// 썸네일 그리드. ListView 의 한 줄 = 셀 N 개라서 보이는 줄만 만들어진다(가상화).
    /// 열 수는 영역 너비에 맞춰 자동으로 바뀐다. 목록의 null 항목은 "없음"(벗기) 셀이다.
    /// </summary>
    internal sealed class DressItemGrid
    {
        private const string NoneLabel = "없음";

        private readonly ListView list;
        private readonly float minCellWidth;
        private readonly Func<DressItemDefinition, DressCellState> stateOf;
        private readonly Func<DressItemDefinition, Sprite> iconOf;
        private readonly Action<DressItemDefinition> clicked;
        private readonly List<int> rows = new();
        private IReadOnlyList<DressItemDefinition> entries = Array.Empty<DressItemDefinition>();
        private int columns = 1;

        public DressItemGrid(VisualElement host, float cellSize, float minCellWidth,
            Func<DressItemDefinition, DressCellState> stateOf, Func<DressItemDefinition, Sprite> iconOf,
            Action<DressItemDefinition> clicked)
        {
            this.minCellWidth = Mathf.Max(40f, minCellWidth);
            this.stateOf = stateOf;
            this.iconOf = iconOf;
            this.clicked = clicked;

            list = new ListView
            {
                itemsSource = rows,
                fixedItemHeight = cellSize,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                selectionType = SelectionType.None,
                makeItem = MakeRow,
                bindItem = BindRow,
            };
            list.AddToClassList("dc-grid");
            host.Add(list);
            host.RegisterCallback<GeometryChangedEvent>(_ => UpdateColumns(host.contentRect.width));
        }

        public void SetItems(IReadOnlyList<DressItemDefinition> items)
        {
            entries = items ?? Array.Empty<DressItemDefinition>();
            RebuildRows();
            list.RefreshItems();
            list.ScrollToItem(0);
        }

        /// <summary>선택·로딩 표시가 바뀌었을 때. 보이는 줄만 다시 그린다.</summary>
        public void RefreshAll() => list.RefreshItems();

        /// <summary>아이콘 하나가 로드됐을 때 그 셀이 있는 줄만 다시 그린다.</summary>
        public void Refresh(DressItemDefinition item)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != item) continue;
                list.RefreshItem(i / columns);
                return;
            }
        }

        private void UpdateColumns(float width)
        {
            // 스크롤바 자리를 조금 남긴다.
            int next = Mathf.Max(1, Mathf.FloorToInt((width - 16f) / minCellWidth));
            if (next == columns) return;
            columns = next;
            RebuildRows();
            list.Rebuild(); // 줄 안의 셀 수가 바뀌므로 풀을 새로 만든다
        }

        private void RebuildRows()
        {
            rows.Clear();
            int count = (entries.Count + columns - 1) / columns;
            for (int i = 0; i < count; i++) rows.Add(i);
        }

        private VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("dc-grid-row");
            for (int i = 0; i < columns; i++)
            {
                var cell = new VisualElement();
                cell.AddToClassList("dc-cell");
                cell.style.flexGrow = 1;
                cell.style.flexBasis = 0;

                var icon = new VisualElement { name = "icon", pickingMode = PickingMode.Ignore };
                icon.AddToClassList("dc-cell-icon");
                var label = new Label { name = "name", pickingMode = PickingMode.Ignore };
                label.AddToClassList("dc-cell-name");
                var badge = new Label { name = "badge", pickingMode = PickingMode.Ignore };
                badge.AddToClassList("dc-cell-badge");
                cell.Add(icon);
                cell.Add(label);
                cell.Add(badge);

                cell.RegisterCallback<ClickEvent>(_ =>
                {
                    if (cell.userData is int index && index >= 0 && index < entries.Count) clicked(entries[index]);
                });
                row.Add(cell);
            }
            return row;
        }

        private void BindRow(VisualElement row, int rowIndex)
        {
            for (int i = 0; i < row.childCount; i++)
            {
                var cell = row[i];
                int index = rowIndex * columns + i;
                cell.userData = index;
                bool exists = index < entries.Count;
                cell.EnableInClassList("dc-empty", !exists);
                if (!exists) continue;

                var item = entries[index];
                var sprite = item != null ? iconOf(item) : null;
                var icon = cell.Q("icon");
                icon.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : new StyleBackground(StyleKeyword.None);

                var label = cell.Q<Label>("name");
                label.text = item == null ? NoneLabel : ShortName(item);
                label.style.display = sprite != null ? DisplayStyle.None : DisplayStyle.Flex;

                var state = stateOf(item);
                cell.EnableInClassList("dc-selected", state is DressCellState.Selected or DressCellState.Loading);
                cell.EnableInClassList("dc-loading", state == DressCellState.Loading);
                cell.EnableInClassList("dc-failed", state == DressCellState.Failed);
                cell.Q<Label>("badge").text = state switch
                {
                    DressCellState.Loading => "…",
                    DressCellState.Failed => "!",
                    _ => "",
                };
                cell.tooltip = item == null ? NoneLabel : item.ItemId;
            }
        }

        /// <summary>chibi.top.hoodie → hoodie</summary>
        public static string ShortName(DressItemDefinition item)
        {
            var id = string.IsNullOrEmpty(item.ItemId) ? item.name : item.ItemId;
            int dot = id.LastIndexOf('.');
            return dot >= 0 ? id.Substring(dot + 1) : id;
        }
    }
}
