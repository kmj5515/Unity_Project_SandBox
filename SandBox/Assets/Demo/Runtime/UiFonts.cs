using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>
    /// 런타임 UI Toolkit 화면에 한글 글꼴을 입힌다. 지정한 폰트 에셋이 없으면 OS 글꼴에서 처음 찾은 것을 쓴다.
    /// OS 글꼴 에셋은 한 번만 만들어 모든 화면이 함께 쓴다.
    /// </summary>
    public static class UiFonts
    {
        public static readonly string[] DefaultFamilies = { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" };

        private static FontAsset osFont;
        private static bool warned;

        public static void Apply(VisualElement root, FontAsset font, string[] osFamilies)
        {
            if (root == null) return;
            var fa = font != null ? font : GetOsFont(osFamilies ?? DefaultFamilies);
            if (fa != null) root.style.unityFontDefinition = FontDefinition.FromSDFFont(fa);
        }

        private static FontAsset GetOsFont(string[] families)
        {
            if (osFont != null) return osFont;
            foreach (var family in families)
            {
                if (string.IsNullOrEmpty(family)) continue;
                var fa = FontAsset.CreateFontAsset(family, "Regular");
                if (fa == null) continue;
                fa.hideFlags = HideFlags.DontSave;
                return osFont = fa;
            }
            if (!warned)
            {
                warned = true;
                Debug.LogWarning("[UI] 한글 글꼴을 찾지 못했습니다. 화면 컴포넌트의 Font 칸에 한글 폰트 에셋을 넣어 주세요.");
            }
            return null;
        }
    }
}
