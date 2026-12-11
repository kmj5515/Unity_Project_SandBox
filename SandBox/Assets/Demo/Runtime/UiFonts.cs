using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Demo
{
    /// <summary>런타임 UI Toolkit 화면의 한글 글꼴. 실제 처리는 UiKit.OsFonts가 한다.</summary>
    public static class UiFonts
    {
        public static string[] DefaultFamilies => UiKit.OsFonts.DefaultFamilies;

        public static void Apply(VisualElement root, FontAsset font, string[] osFamilies)
            => UiKit.OsFonts.Apply(root, font, osFamilies);
    }
}
