using System.Collections.Generic;

namespace Demo.Diagnostics
{
    /// <summary>로그 한 줄이 어느 시스템에서 나왔는가. 오버레이가 색을 고르는 데 쓴다.</summary>
    public enum DiagnosticsSource
    {
        Asset,
        Audio,
        UI,
    }

    public readonly struct DiagnosticsLogEntry
    {
        public DiagnosticsLogEntry(float time, DiagnosticsSource source, string message)
        {
            Time = time;
            Source = source;
            Message = message;
        }

        public float Time { get; }
        public DiagnosticsSource Source { get; }
        public string Message { get; }
    }

    /// <summary>최근 N줄만 남기는 링 버퍼. 꽉 차면 가장 오래된 줄을 덮어쓴다.</summary>
    public sealed class DiagnosticsLog
    {
        private readonly DiagnosticsLogEntry[] buffer;
        private int next;

        public DiagnosticsLog(int capacity = 20)
        {
            buffer = new DiagnosticsLogEntry[capacity < 1 ? 1 : capacity];
        }

        public int Capacity => buffer.Length;
        public int Count { get; private set; }

        /// <summary>지금까지 쌓인 줄 수(덮어쓴 것 포함). 화면이 다시 그릴지 판단하는 데 쓴다.</summary>
        public int Version { get; private set; }

        public void Add(float time, DiagnosticsSource source, string message)
        {
            buffer[next] = new DiagnosticsLogEntry(time, source, message);
            next = (next + 1) % buffer.Length;
            if (Count < buffer.Length) Count++;
            Version++;
        }

        /// <summary>i = 0이 가장 최근 줄.</summary>
        public DiagnosticsLogEntry this[int i]
        {
            get
            {
                if ((uint)i >= (uint)Count) throw new System.ArgumentOutOfRangeException(nameof(i));
                int index = next - 1 - i;
                if (index < 0) index += buffer.Length;
                return buffer[index];
            }
        }

        public void CopyNewestFirst(List<DiagnosticsLogEntry> results)
        {
            results.Clear();
            for (int i = 0; i < Count; i++) results.Add(this[i]);
        }
    }
}
