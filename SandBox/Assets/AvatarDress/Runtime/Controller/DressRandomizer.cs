using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace AvatarDress
{
    /// <summary>
    /// 랜덤 코디·랜덤 캐릭터를 프리셋으로 만든다. 적용은 DressPresets.ApplyAsync 로 한다.
    ///  - 랜덤 코디: CreateOutfit 결과를 appearance 없이 적용 → 피부·체형은 그대로.
    ///  - 랜덤 캐릭터: CreateOutfit + AddRandomAppearance 결과를 appearance 와 함께 적용.
    /// Random 을 받아서 시드를 고정하면 테스트에서 결과가 같다.
    /// </summary>
    public static class DressRandomizer
    {
        public static DressPreset CreateOutfit(DressCatalog catalog, DressRandomRules rules, DressColorPalette palette, Random rng)
        {
            var preset = new DressPreset();
            if (catalog == null || rules == null || rng == null) return preset;

            var candidates = new List<DressItemDefinition>();
            foreach (var entry in rules.Slots)
            {
                if (entry?.Slot == null) continue;
                // 확률 1 은 늘 채우고 0 은 늘 비운다(부동소수 경계에서 흔들리지 않게).
                if (entry.Chance < 1f && rng.NextDouble() >= entry.Chance) continue;

                catalog.GetItems(entry.Slot, candidates);
                if (candidates.Count == 0) continue;
                var def = candidates[rng.Next(candidates.Count)];

                var item = new DressPreset.Item { itemId = def.ItemId };
                if (rules.RandomItemColors && palette != null && palette.ItemColors.Count > 0)
                {
                    int count = Mathf.Min(def.ColorChannels.Count, DressColors.MaxChannels);
                    for (int c = 0; c < count; c++) item.colors.Add(DressPreset.ToHex(Pick(palette.ItemColors, rng)));
                }
                // 확률이 0 이거나 무늬를 못 쓰는 아이템이면 난수를 뽑지 않는다(같은 시드의 기존 결과가 바뀌지 않게).
                if (rules.PatternChance > 0f && def.SupportsPattern && rng.NextDouble() < rules.PatternChance)
                {
                    item.pattern = DressPatterns.All[rng.Next(DressPatterns.All.Count)].Id;
                    item.patternColor = DressPreset.ToHex(palette != null && palette.ItemColors.Count > 0
                        ? Pick(palette.ItemColors, rng)
                        : DressPatterns.DefaultColor);
                }
                preset.items.Add(item);
            }
            return preset;
        }

        /// <summary>appearance 의 색 파라미터는 팔레트 피부색에서, 크기 파라미터는 규칙 범위에서 무작위로 고른다.</summary>
        public static void AddRandomAppearance(DressPreset preset, AvatarAppearance appearance, DressRandomRules rules,
            DressColorPalette palette, Random rng)
        {
            if (preset == null || appearance == null || rng == null) return;
            preset.appearance.colors.Clear();
            preset.appearance.scales.Clear();

            if (palette != null && palette.SkinColors.Count > 0)
            {
                foreach (var p in appearance.Colors)
                {
                    if (p == null) continue;
                    preset.appearance.colors.Add(new DressPreset.ColorValue { id = p.Id, color = DressPreset.ToHex(Pick(palette.SkinColors, rng)) });
                }
            }

            var range = rules != null ? rules.ScaleRange : new Vector2(0f, 1f);
            float min = Mathf.Clamp01(Mathf.Min(range.x, range.y));
            float max = Mathf.Clamp01(Mathf.Max(range.x, range.y));
            foreach (var p in appearance.Scales)
            {
                if (p == null) continue;
                float value = Mathf.Lerp(min, max, (float)rng.NextDouble());
                preset.appearance.scales.Add(new DressPreset.ScaleValue { id = p.Id, value = value });
            }
        }

        private static Color Pick(IReadOnlyList<Color> colors, Random rng) => colors[rng.Next(colors.Count)];
    }
}
