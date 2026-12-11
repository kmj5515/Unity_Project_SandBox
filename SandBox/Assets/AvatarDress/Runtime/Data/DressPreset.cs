using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 코디 프리셋(착용 아이템 + 채널 색 + 외형 값). JSON 문자열과만 오가고, 어디에 저장할지는 게임이 정한다.
    /// 필드 이름이 곧 JSON 키라서 소문자 public 필드로 둔다.
    /// <code>
    /// { "version":1,
    ///   "items":[{"itemId":"chibi.top.hoodie","colors":["#D94141","#F4F4F4"],"pattern":"dot_big","patternColor":"#FFFFFF"}],
    ///   "appearance":{"colors":[{"id":"skin","color":"#FFE3D8"}],"scales":[{"id":"height","value":0.5}]} }
    /// </code>
    /// </summary>
    [Serializable]
    public sealed class DressPreset
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public List<Item> items = new();
        public AppearanceValues appearance = new();

        [Serializable]
        public sealed class Item
        {
            public string itemId;
            /// <summary>채널 순서대로 "#RRGGBB". 비거나 모자라면 그 채널은 아이템 기본색.</summary>
            public List<string> colors = new();
            /// <summary>무늬 id(DressPatterns). 비면 무늬 없음.</summary>
            public string pattern;
            /// <summary>무늬 색 "#RRGGBB". 비면 DressPatterns.DefaultColor.</summary>
            public string patternColor;
        }

        [Serializable]
        public sealed class AppearanceValues
        {
            public List<ColorValue> colors = new();
            public List<ScaleValue> scales = new();
        }

        [Serializable]
        public sealed class ColorValue
        {
            public string id;
            public string color;
        }

        [Serializable]
        public sealed class ScaleValue
        {
            public string id;
            public float value;
        }

        public string ToJson(bool pretty = false) => JsonUtility.ToJson(this, pretty);

        /// <summary>JSON 이 비었거나 깨졌으면 false. 빠진 필드는 기본값으로 채운다.</summary>
        public static bool TryParse(string json, out DressPreset preset)
        {
            preset = null;
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                preset = JsonUtility.FromJson<DressPreset>(json);
            }
            catch (ArgumentException)
            {
                return false;
            }
            if (preset == null) return false;

            preset.items ??= new List<Item>();
            preset.appearance ??= new AppearanceValues();
            preset.appearance.colors ??= new List<ColorValue>();
            preset.appearance.scales ??= new List<ScaleValue>();
            if (preset.version > CurrentVersion)
                Debug.LogWarning($"[DressPreset] 더 새 버전({preset.version})의 프리셋입니다. 아는 필드만 읽습니다.");
            return true;
        }

        public static string ToHex(Color color) => "#" + ColorUtility.ToHtmlStringRGB(color);

        /// <summary>"#RRGGBB" 또는 "RRGGBB".</summary>
        public static bool TryParseHex(string hex, out Color color)
        {
            color = default;
            if (string.IsNullOrEmpty(hex)) return false;
            if (hex[0] != '#') hex = "#" + hex;
            return ColorUtility.TryParseHtmlString(hex, out color);
        }
    }
}
