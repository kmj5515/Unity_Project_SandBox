using System.Globalization;

namespace PerfHud
{
    /// <summary>화면과 진단 문구에 쓰는 숫자 표기. 측정 불가(-1)는 "-".</summary>
    public static class PerfFormat
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public static string Ms(float ms) => PerfSample.Has(ms) ? ms.ToString("0.0", Invariant) : "-";

        public static string Bytes(long bytes) => PerfSample.Has(bytes) ? Bytes((double)bytes) : "-";

        public static string Bytes(float bytes) => PerfSample.Has(bytes) ? Bytes((double)bytes) : "-";

        public static string Count(float value)
        {
            if (!PerfSample.Has(value)) return "-";
            if (value >= 1_000_000f) return (value / 1_000_000f).ToString("0.0", Invariant) + "M";
            if (value >= 10_000f) return (value / 1_000f).ToString("0", Invariant) + "K";
            return value.ToString("0", Invariant);
        }

        private static string Bytes(double bytes)
        {
            if (bytes < 1024) return bytes.ToString("0", Invariant) + "B";
            if (bytes < 1024 * 1024) return (bytes / 1024).ToString("0.0", Invariant) + "KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024 * 1024)).ToString("0.0", Invariant) + "MB";
            return (bytes / (1024L * 1024 * 1024)).ToString("0.00", Invariant) + "GB";
        }
    }
}
