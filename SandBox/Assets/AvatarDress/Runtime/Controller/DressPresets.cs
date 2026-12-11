using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>프리셋 적용 결과.</summary>
    public readonly struct PresetApplyResult
    {
        public PresetApplyResult(int applied, int failed, IReadOnlyList<string> missingItemIds)
        {
            Applied = applied;
            Failed = failed;
            MissingItemIds = missingItemIds;
        }

        /// <summary>장착(또는 이미 장착)되어 색까지 반영된 아이템 수.</summary>
        public int Applied { get; }
        /// <summary>로드 실패·취소·밀려남으로 반영되지 못한 아이템 수.</summary>
        public int Failed { get; }
        /// <summary>카탈로그에 없어 건너뛴 itemId.</summary>
        public IReadOnlyList<string> MissingItemIds { get; }
    }

    /// <summary>현재 아바타 ↔ DressPreset 변환.</summary>
    public static class DressPresets
    {
        /// <summary>현재 착용 아이템·채널 색과 외형 값을 프리셋으로 만든다. appearance 는 없어도 된다.</summary>
        public static DressPreset Capture(DressController dress, AvatarAppearance appearance = null)
        {
            var preset = new DressPreset();
            if (dress != null)
            {
                foreach (var slot in dress.OccupiedSlots)
                {
                    if (!dress.TryGetEquipped(slot, out var equipped)) continue;
                    var item = new DressPreset.Item { itemId = equipped.Definition.ItemId };
                    foreach (var color in equipped.Colors) item.colors.Add(DressPreset.ToHex(color));
                    if (equipped.Pattern != null)
                    {
                        item.pattern = equipped.Pattern.Id;
                        item.patternColor = DressPreset.ToHex(equipped.PatternColor);
                    }
                    preset.items.Add(item);
                }
                // 딕셔너리 순서에 기대지 않도록 정렬해 같은 상태면 같은 JSON 이 나오게 한다.
                preset.items.Sort((a, b) => string.CompareOrdinal(a.itemId, b.itemId));
            }

            if (appearance != null)
            {
                foreach (var p in appearance.Colors)
                {
                    if (p != null && appearance.TryGetColor(p.Id, out var color))
                        preset.appearance.colors.Add(new DressPreset.ColorValue { id = p.Id, color = DressPreset.ToHex(color) });
                }
                foreach (var p in appearance.Scales)
                {
                    if (p != null && appearance.TryGetValue(p.Id, out var value))
                        preset.appearance.scales.Add(new DressPreset.ScaleValue { id = p.Id, value = value });
                }
            }
            return preset;
        }

        /// <summary>
        /// 프리셋대로 입힌다.
        ///  - 외형: 모두 기본값으로 되돌린 뒤 프리셋 값을 넣는다(즉시).
        ///  - 아이템: 프리셋에 없는 슬롯은 벗기고, 프리셋 아이템을 한꺼번에 장착한 뒤 채널 색을 넣는다.
        ///    색이 빠진 채널은 아이템 기본색. 카탈로그에 없는 itemId 는 경고 후 건너뛴다.
        /// </summary>
        public static async UniTask<PresetApplyResult> ApplyAsync(
            DressPreset preset, DressCatalog catalog, DressController dress, AvatarAppearance appearance = null,
            CancellationToken ct = default)
        {
            var missing = new List<string>();
            if (preset == null || dress == null) return new PresetApplyResult(0, 0, missing);

            if (appearance != null) ApplyAppearance(preset.appearance, appearance);

            // 1. itemId → 정의. 같은 슬롯이 여러 번 나오면 뒤의 것이 이긴다(EquipMany 와 같은 규칙).
            var resolved = new List<(DressItemDefinition def, DressPreset.Item data)>();
            var targetSlots = new HashSet<SlotDefinition>();
            foreach (var data in preset.items)
            {
                if (data == null) continue;
                var def = catalog != null ? catalog.Find(data.itemId) : null;
                if (def == null || def.Slot == null)
                {
                    Debug.LogWarning($"[DressPresets] 카탈로그에 없는 아이템 '{data.itemId}' 은 건너뜁니다.");
                    missing.Add(data.itemId);
                    continue;
                }
                resolved.Add((def, data));
                targetSlots.Add(def.Slot);
            }

            // 2. 프리셋에 없는 슬롯은 벗긴다. 비울 수 없는 슬롯(머리카락 등)은 지금 것을 둔다.
            var toRemove = new List<SlotDefinition>();
            foreach (var slot in dress.OccupiedSlots)
            {
                if (!targetSlots.Contains(slot) && !slot.Required) toRemove.Add(slot);
            }
            foreach (var slot in toRemove) dress.Unequip(slot);

            // 3. 병렬 장착 → 4. 색.
            var defs = new List<DressItemDefinition>(resolved.Count);
            foreach (var r in resolved) defs.Add(r.def);
            var results = await dress.EquipManyAsync(defs, ct);

            int applied = 0, failed = 0;
            for (int i = 0; i < resolved.Count; i++)
            {
                var (def, data) = resolved[i];
                bool ok = (results[i] is EquipResult.Applied or EquipResult.AlreadyEquipped)
                          && dress.TryGetEquipped(def.Slot, out var equipped) && equipped.Definition == def;
                if (!ok)
                {
                    failed++;
                    continue;
                }
                ApplyItemColors(dress, def, data);
                applied++;
            }
            return new PresetApplyResult(applied, failed, missing);
        }

        private static void ApplyItemColors(DressController dress, DressItemDefinition def, DressPreset.Item data)
        {
            var channels = def.ColorChannels;
            for (int c = 0; c < channels.Count && c < DressColors.MaxChannels; c++)
            {
                var color = channels[c] != null ? channels[c].DefaultColor : Color.white;
                if (data.colors != null && c < data.colors.Count && !DressPreset.TryParseHex(data.colors[c], out color))
                {
                    Debug.LogWarning($"[DressPresets] '{def.ItemId}' 의 색 '{data.colors[c]}' 을 읽지 못해 기본색을 씁니다.");
                    color = channels[c] != null ? channels[c].DefaultColor : Color.white;
                }
                dress.SetColor(def.Slot, c, color);
            }
            ApplyItemPattern(dress, def, data);
        }

        /// <summary>무늬가 없거나 모르는 무늬·무늬를 못 쓰는 아이템이면 무늬를 지운다(이미 입고 있던 아이템의 무늬가 남지 않게).</summary>
        private static void ApplyItemPattern(DressController dress, DressItemDefinition def, DressPreset.Item data)
        {
            DressPattern pattern = null;
            if (!string.IsNullOrEmpty(data.pattern))
            {
                pattern = DressPatterns.Find(data.pattern);
                if (pattern == null)
                    Debug.LogWarning($"[DressPresets] 모르는 무늬 '{data.pattern}' 은 건너뜁니다.");
                else if (!def.SupportsPattern)
                    pattern = null;
            }

            var color = DressPatterns.DefaultColor;
            if (pattern != null && !string.IsNullOrEmpty(data.patternColor) && !DressPreset.TryParseHex(data.patternColor, out color))
                color = DressPatterns.DefaultColor;
            dress.SetPattern(def.Slot, pattern, color);
        }

        private static void ApplyAppearance(DressPreset.AppearanceValues values, AvatarAppearance appearance)
        {
            appearance.ResetAll();
            if (values == null) return;
            if (values.colors != null)
            {
                foreach (var v in values.colors)
                {
                    if (v == null) continue;
                    if (!DressPreset.TryParseHex(v.color, out var color) || !appearance.SetColor(v.id, color))
                        Debug.LogWarning($"[DressPresets] 외형 색 '{v.id}'='{v.color}' 을 적용하지 못했습니다.");
                }
            }
            if (values.scales != null)
            {
                foreach (var v in values.scales)
                {
                    if (v != null && !appearance.SetValue(v.id, v.value))
                        Debug.LogWarning($"[DressPresets] 외형 값 '{v.id}' 이 아바타에 없습니다.");
                }
            }
        }
    }
}
