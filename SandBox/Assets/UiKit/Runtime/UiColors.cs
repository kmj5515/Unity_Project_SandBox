using UnityEngine;

namespace UiKit
{
    /// <summary>
    /// UiTheme.uss의 색(--ui-*)을 코드에서 쓰는 판. 코드로 만드는 화면(문 안내, 이름표, NPC 대화창 등)은
    /// USS 변수를 못 받으니 여기 값을 쓴다. 값은 UiTheme.uss와 같아야 한다(UiColorsTests가 검사한다).
    /// </summary>
    public static class UiColors
    {
        public static readonly Color Dim = Rgba(5, 7, 12, 0.55f);
        public static readonly Color PanelBg = Rgba(20, 22, 32, 0.92f);
        public static readonly Color Surface = Rgba(255, 255, 255, 0.07f);
        public static readonly Color SurfaceHover = Rgba(255, 255, 255, 0.13f);
        public static readonly Color Border = Rgba(255, 255, 255, 0.08f);
        public static readonly Color Accent = Rgba(110, 190, 255);
        public static readonly Color Warm = Rgba(255, 200, 80);
        public static readonly Color OnAccent = Rgba(30, 30, 30);
        public static readonly Color Text = Rgba(240, 241, 247);
        public static readonly Color TextDim = Rgba(155, 160, 178);
        public static readonly Color Warn = Rgba(255, 140, 120);
        public static readonly Color Danger = Rgba(225, 85, 85);

        /// <summary>--ui-radius(px)</summary>
        public const float Radius = 14f;

        /// <summary>같은 색에 알파만 바꾼 것(게임 화면 위에 떠서 조금 더 비쳐야 할 때).</summary>
        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static Color Rgba(int r, int g, int b, float a = 1f) => new(r / 255f, g / 255f, b / 255f, a);
    }
}
