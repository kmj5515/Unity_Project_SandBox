using System;

namespace PerfHud
{
    /// <summary>
    /// 최근 프레임 표본을 담는 고정 크기 링 버퍼. 가득 차면 가장 오래된 것을 덮어쓴다.
    /// 매 프레임 Add하므로 할당하지 않는다. 인덱스 0이 가장 오래된 표본이다.
    /// </summary>
    public sealed class SampleHistory
    {
        private readonly PerfSample[] items;
        private int start;
        private int count;

        public SampleHistory(int capacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            items = new PerfSample[capacity];
        }

        public int Capacity => items.Length;
        public int Count => count;

        public ref readonly PerfSample this[int index]
        {
            get
            {
                if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
                return ref items[(start + index) % items.Length];
            }
        }

        public ref readonly PerfSample Latest => ref this[count - 1];

        public void Add(in PerfSample sample)
        {
            if (count < items.Length)
            {
                items[(start + count) % items.Length] = sample;
                count++;
            }
            else
            {
                items[start] = sample;
                start = (start + 1) % items.Length;
            }
        }

        public void Clear()
        {
            start = 0;
            count = 0;
        }

        /// <summary>Time이 fromTime 이상인 첫 표본의 인덱스. 없으면 Count.</summary>
        public int IndexFrom(float fromTime)
        {
            int i = count;
            while (i > 0 && this[i - 1].Time >= fromTime) i--;
            return i;
        }
    }
}
