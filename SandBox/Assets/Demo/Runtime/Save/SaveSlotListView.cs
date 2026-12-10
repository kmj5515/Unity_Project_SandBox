using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// 저장 슬롯 목록(버튼 한 줄 = 슬롯 하나). 일시 정지 메뉴의 '저장'과 타이틀의 '불러오기'가 함께 쓴다.
    ///   저장용: 빈 칸은 바로 고르고, 차 있는 칸은 한 번 더 눌러야 덮어쓴다.
    ///   불러오기용: 빈 칸은 고를 수 없고, '삭제'도 한 번 더 눌러야 지운다.
    /// 스타일 클래스: slot-row(한 줄), slot, slot--empty, slot--armed, slot__name, slot__detail, slot__delete
    /// </summary>
    public sealed class SaveSlotListView
    {
        public enum Mode
        {
            Save,
            Load,
        }

        public readonly struct Row
        {
            public Row(string slot, SaveData data)
            {
                Slot = slot;
                Data = data;
            }

            public string Slot { get; }
            public SaveData Data { get; }
            public bool IsEmpty => Data == null;
        }

        private readonly VisualElement container;
        private readonly Mode mode;
        private readonly Dictionary<string, (Button button, Label detail, Button delete)> buttons = new();
        private readonly List<Row> rows = new();
        private string armedSlot;
        private string armedDelete;

        public SaveSlotListView(VisualElement container, Mode mode)
        {
            this.container = container ?? throw new ArgumentNullException(nameof(container));
            this.mode = mode;
        }

        /// <summary>슬롯을 확정했을 때(저장할 칸 / 불러올 칸).</summary>
        public event Action<string> Chosen;

        /// <summary>삭제를 확정했을 때(불러오기 모드).</summary>
        public event Action<string> DeleteConfirmed;

        public IReadOnlyList<Row> Rows => rows;
        public string ArmedSlot => armedSlot;
        public string ArmedDelete => armedDelete;

        public void Show(IEnumerable<Row> newRows)
        {
            container.Clear();
            buttons.Clear();
            rows.Clear();
            armedSlot = armedDelete = null;

            foreach (var row in newRows)
            {
                rows.Add(row);
                var slot = row.Slot;
                var button = new Button(() => Press(slot)) { name = "slot-" + slot };
                button.AddToClassList("slot");
                button.EnableInClassList("slot--empty", row.IsEmpty);
                button.SetEnabled(mode == Mode.Save || !row.IsEmpty);

                var name = new Label(SaveFormat.SlotName(slot));
                name.AddToClassList("slot__name");
                var detail = new Label(SaveFormat.Summary(row.Data));
                detail.AddToClassList("slot__detail");
                button.Add(name);
                button.Add(detail);

                // 삭제 버튼은 슬롯 버튼 안이 아니라 옆에 둔다(버튼 안의 버튼은 클릭이 겹친다).
                var line = new VisualElement();
                line.AddToClassList("slot-row");
                line.Add(button);

                Button delete = null;
                if (mode == Mode.Load && !row.IsEmpty)
                {
                    delete = new Button(() => PressDelete(slot)) { text = "삭제", name = "delete-" + slot };
                    delete.AddToClassList("slot__delete");
                    line.Add(delete);
                }

                container.Add(line);
                buttons[slot] = (button, detail, delete);
            }
        }

        /// <summary>고를 수 있는 첫 칸에 포커스(키보드·패드용).</summary>
        public void FocusFirst()
        {
            foreach (var row in rows)
                if (buttons.TryGetValue(row.Slot, out var b) && b.button.enabledSelf)
                {
                    b.button.Focus();
                    return;
                }
        }

        /// <summary>슬롯 버튼을 누른 것과 같다.</summary>
        public void Press(string slot)
        {
            int index = rows.FindIndex(r => r.Slot == slot);
            if (index < 0) return;
            var row = rows[index];
            DisarmDelete();

            if (mode == Mode.Load)
            {
                if (!row.IsEmpty) Chosen?.Invoke(slot);
                return;
            }

            // 저장: 빈 칸이거나 이미 한 번 눌러 둔 칸이면 확정.
            if (row.IsEmpty || armedSlot == slot)
            {
                Disarm();
                Chosen?.Invoke(slot);
                return;
            }
            Disarm();
            armedSlot = slot;
            SetArmed(slot, true, "덮어쓰려면 한 번 더 누르세요");
        }

        /// <summary>삭제 버튼을 누른 것과 같다. 두 번째에 확정.</summary>
        public void PressDelete(string slot)
        {
            if (mode != Mode.Load) return;
            Disarm();
            if (armedDelete == slot)
            {
                armedDelete = null;
                DeleteConfirmed?.Invoke(slot);
                return;
            }
            DisarmDelete();
            armedDelete = slot;
            if (buttons.TryGetValue(slot, out var b) && b.delete != null) b.delete.text = "정말 삭제?";
            SetArmed(slot, true, null);
        }

        private void Disarm()
        {
            if (armedSlot == null) return;
            SetArmed(armedSlot, false, null);
            armedSlot = null;
        }

        private void DisarmDelete()
        {
            if (armedDelete == null) return;
            if (buttons.TryGetValue(armedDelete, out var b) && b.delete != null) b.delete.text = "삭제";
            SetArmed(armedDelete, false, null);
            armedDelete = null;
        }

        private void SetArmed(string slot, bool armed, string message)
        {
            if (!buttons.TryGetValue(slot, out var b)) return;
            b.button.EnableInClassList("slot--armed", armed);
            var row = rows.Find(r => r.Slot == slot);
            b.detail.text = armed && message != null ? message : SaveFormat.Summary(row.Data);
        }
    }
}
