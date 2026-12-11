using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 화면 설정: 해상도, 창 모드(전체 화면/창), 수직 동기화, 그래픽 품질. 바꾸면 바로 적용한다.
    /// 해상도·창 모드는 Unity 플레이어가 스스로 기억하고, 품질·수직 동기화는 PlayerPrefs에 남겨 시작할 때 다시 적용한다.
    /// 목록 만들기·단계 이동은 정적 함수라 엔진 없이 테스트한다. 에디터에서는 해상도·창 모드가 Game 뷰에 영향을 주지 않는다.
    /// </summary>
    public sealed class DisplaySettings
    {
        public const string QualityKey = "Display.Quality";
        public const string VSyncKey = "Display.VSync";

        public readonly struct Size : IEquatable<Size>
        {
            public Size(int width, int height)
            {
                Width = width;
                Height = height;
            }

            public int Width { get; }
            public int Height { get; }

            public bool Equals(Size other) => Width == other.Width && Height == other.Height;
            public override bool Equals(object obj) => obj is Size other && Equals(other);
            public override int GetHashCode() => Width * 100003 + Height;
            public override string ToString() => $"{Width} × {Height}";
        }

        public DisplaySettings() => Refresh();

        public IReadOnlyList<Size> Resolutions { get; private set; } = Array.Empty<Size>();
        public int ResolutionIndex { get; private set; }
        public bool Fullscreen { get; private set; }
        public bool VSync { get; private set; }
        public int Quality { get; private set; }

        public string ResolutionLabel => Resolutions.Count > 0 ? Resolutions[ResolutionIndex].ToString() : "—";
        public string ModeLabel => Fullscreen ? "전체 화면" : "창 모드";
        public string VSyncLabel => VSync ? "켬" : "끔";
        public string QualityLabel => QualityName(QualitySettings.names, Quality);

        /// <summary>해상도·창 모드를 바꾼 뒤 확인을 기다리는 시간(초). 그동안 유지를 누르지 않으면 되돌린다.</summary>
        public const float ConfirmSeconds = 10f;

        /// <summary>해상도·창 모드를 바꾸고 아직 유지·되돌리기를 정하지 않았으면 true.</summary>
        public bool HasPendingScreenChange => pending.HasValue;

        /// <summary>되돌리기까지 남은 시간(초). 대기 중이 아니면 0.</summary>
        public float PendingSecondsLeft { get; private set; }

        // 확인 전의(되돌아갈) 해상도 번호와 창 모드.
        private (int Index, bool Fullscreen)? pending;

        /// <summary>지금 화면 상태를 다시 읽는다(설정 화면을 열 때). 확인을 기다리는 중이면 해상도·창 모드는 그대로 둔다.</summary>
        public void Refresh()
        {
            if (!pending.HasValue)
            {
                var current = new Size(Screen.width, Screen.height);
                Resolutions = BuildResolutions(Screen.resolutions.Select(r => new Size(r.width, r.height)), current);
                ResolutionIndex = Math.Max(0, IndexOf(Resolutions, current));
                Fullscreen = Screen.fullScreenMode != FullScreenMode.Windowed;
            }
            VSync = QualitySettings.vSyncCount > 0;
            Quality = QualitySettings.GetQualityLevel();
        }

        public void StepResolution(int direction)
        {
            if (Resolutions.Count == 0) return;
            int next = Step(ResolutionIndex, Resolutions.Count, direction);
            if (next == ResolutionIndex) return;
            BeginScreenChange();
            ResolutionIndex = next;
            ApplyScreen();
        }

        public void ToggleFullscreen()
        {
            BeginScreenChange();
            Fullscreen = !Fullscreen;
            ApplyScreen();
        }

        /// <summary>바꾼 해상도·창 모드를 그대로 쓴다.</summary>
        public void KeepScreen()
        {
            pending = null;
            PendingSecondsLeft = 0f;
        }

        /// <summary>확인 전 해상도·창 모드로 되돌린다. 대기 중이 아니면 아무것도 하지 않는다.</summary>
        public void RevertScreen()
        {
            if (!pending.HasValue) return;
            (ResolutionIndex, Fullscreen) = pending.Value;
            pending = null;
            PendingSecondsLeft = 0f;
            ApplyScreen();
        }

        /// <summary>확인 대기 시간을 줄인다(실제 시간). 다 지나면 되돌리고 true.</summary>
        public bool TickPending(float unscaledDeltaTime)
        {
            if (!pending.HasValue) return false;
            PendingSecondsLeft -= Math.Max(0f, unscaledDeltaTime);
            if (PendingSecondsLeft > 0f) return false;
            RevertScreen();
            return true;
        }

        // 연달아 바꿔도 되돌아갈 곳은 처음 확인된 화면이다. 바꿀 때마다 시간은 새로 센다.
        private void BeginScreenChange()
        {
            pending ??= (ResolutionIndex, Fullscreen);
            PendingSecondsLeft = ConfirmSeconds;
        }

        public void ToggleVSync()
        {
            VSync = !VSync;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            PlayerPrefs.SetInt(VSyncKey, VSync ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void StepQuality(int direction)
        {
            int next = Step(Quality, QualitySettings.names.Length, direction);
            if (next == Quality) return;
            Quality = next;
            QualitySettings.SetQualityLevel(Quality, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0; // 품질 단계마다 수직 동기화 값이 따로 있어서 다시 맞춘다
            PlayerPrefs.SetInt(QualityKey, Quality);
            PlayerPrefs.Save();
        }

        private void ApplyScreen()
        {
            if (Resolutions.Count == 0) return;
            var size = Resolutions[ResolutionIndex];
            Screen.SetResolution(size.Width, size.Height, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        // ───── 순수 함수(테스트 대상) ─────

        /// <summary>해상도 목록: 크기만 보고(주사율 무시) 중복을 없애 작은 것부터. 지금 크기가 없으면 넣는다.</summary>
        public static IReadOnlyList<Size> BuildResolutions(IEnumerable<Size> available, Size current)
        {
            var set = new HashSet<Size>(available.Where(s => s.Width > 0 && s.Height > 0));
            if (current.Width > 0 && current.Height > 0) set.Add(current);
            return set.OrderBy(s => (long)s.Width * s.Height).ThenBy(s => s.Width).ToArray();
        }

        public static int IndexOf(IReadOnlyList<Size> list, Size size)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].Equals(size)) return i;
            return -1;
        }

        /// <summary>목록 안에서 한 칸 이동. 양 끝에서 멈춘다(돌아가지 않는다).</summary>
        public static int Step(int index, int count, int direction)
        {
            if (count <= 0) return 0;
            return Math.Clamp(index + Math.Sign(direction), 0, count - 1);
        }

        /// <summary>품질 단계 이름. 이 프로젝트의 Mobile/PC는 낮음/높음으로 보여 준다.</summary>
        public static string QualityName(IReadOnlyList<string> names, int index)
        {
            if (names == null || index < 0 || index >= names.Count) return "—";
            return names[index] switch
            {
                "Mobile" => "낮음",
                "PC" => "높음",
                var other => other,
            };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySaved()
        {
            if (PlayerPrefs.HasKey(QualityKey))
            {
                int q = PlayerPrefs.GetInt(QualityKey);
                if (q >= 0 && q < QualitySettings.names.Length) QualitySettings.SetQualityLevel(q, true);
            }
            if (PlayerPrefs.HasKey(VSyncKey)) QualitySettings.vSyncCount = PlayerPrefs.GetInt(VSyncKey) != 0 ? 1 : 0;
        }
    }
}
