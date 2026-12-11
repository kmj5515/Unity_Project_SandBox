using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace UiKit.Tests
{
    /// <summary>UiColors(코드)와 UiTheme.uss(USS)의 색이 같은지 본다. 한쪽만 바꾸면 화면마다 색이 어긋난다.</summary>
    public class UiColorsTests
    {
        private const string ThemePath = "Assets/UiKit/Runtime/UiTheme.uss";

        private static Dictionary<string, Color> ReadTheme()
        {
            var text = File.ReadAllText(Path.GetFullPath(ThemePath));
            var result = new Dictionary<string, Color>();
            var rx = new Regex(@"--ui-([a-z-]+):\s*rgba?\(([^)]*)\)");
            foreach (Match m in rx.Matches(text))
            {
                var parts = m.Groups[2].Value.Split(',');
                float F(int i) => float.Parse(parts[i].Trim(), CultureInfo.InvariantCulture);
                result[m.Groups[1].Value] = new Color(F(0) / 255f, F(1) / 255f, F(2) / 255f, parts.Length > 3 ? F(3) : 1f);
            }
            return result;
        }

        [TestCase("dim"), TestCase("panel-bg"), TestCase("surface"), TestCase("surface-hover"), TestCase("border"),
         TestCase("accent"), TestCase("warm"), TestCase("on-accent"), TestCase("text"), TestCase("text-dim"),
         TestCase("warn"), TestCase("danger")]
        public void MatchesTheme(string name)
        {
            var theme = ReadTheme();
            Assert.IsTrue(theme.TryGetValue(name, out var expected), $"UiTheme.uss에 --ui-{name}이 없습니다.");
            var actual = name switch
            {
                "dim" => UiColors.Dim,
                "panel-bg" => UiColors.PanelBg,
                "surface" => UiColors.Surface,
                "surface-hover" => UiColors.SurfaceHover,
                "border" => UiColors.Border,
                "accent" => UiColors.Accent,
                "warm" => UiColors.Warm,
                "on-accent" => UiColors.OnAccent,
                "text" => UiColors.Text,
                "text-dim" => UiColors.TextDim,
                "warn" => UiColors.Warn,
                _ => UiColors.Danger,
            };
            Assert.That(Vector4.Distance(expected, actual), Is.LessThan(0.002f), $"--ui-{name}: USS {expected} / 코드 {actual}");
        }

        [Test]
        public void WithAlpha_KeepsRgb()
        {
            var c = UiColors.WithAlpha(UiColors.PanelBg, 0.5f);
            Assert.AreEqual(0.5f, c.a);
            Assert.AreEqual(UiColors.PanelBg.r, c.r);
        }
    }
}
