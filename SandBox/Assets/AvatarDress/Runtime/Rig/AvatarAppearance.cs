using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 아이템 교체가 아닌 외형 값(피부색, 키, 머리 크기 등). 아바타 루트에 AvatarRig 와 함께 둔다.
    ///  - 색 파라미터: 지정한 렌더러들의 재색칠 채널에 MaterialPropertyBlock 으로 색을 넣는다(머티리얼은 Dress Lit + 마스크).
    ///  - 크기 파라미터: 0~1 값을 최소~최대 배율 사이로 바꿔 본 스케일에 곱한다. 장착 아이템은 같은 본에 묶여 함께 커진다.
    /// 파라미터는 Id 로 찾는다(프리셋 저장 키). 얼굴 파트처럼 메시를 바꾸는 외형은 슬롯·아이템으로 다룬다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AvatarAppearance : MonoBehaviour
    {
        [Serializable]
        public sealed class ColorParameter
        {
            [Tooltip("프리셋에 저장되는 키. 바꾸면 기존 프리셋의 값이 적용되지 않는다.")]
            public string Id;
            [Tooltip("UI 에 보일 이름. 예: 피부")]
            public string Name;
            public Color DefaultColor = Color.white;
            [Tooltip("재색칠 채널(0 = 마스크 R)")]
            [Range(0, DressColors.MaxChannels - 1)] public int Channel;
            [Tooltip("색을 넣을 렌더러. 머티리얼이 Dress Lit 이어야 한다.")]
            public List<Renderer> Renderers = new();
        }

        [Serializable]
        public sealed class ScaleParameter
        {
            [Tooltip("프리셋에 저장되는 키. 바꾸면 기존 프리셋의 값이 적용되지 않는다.")]
            public string Id;
            [Tooltip("UI 에 보일 이름. 예: 머리 크기")]
            public string Name;
            [Tooltip("이 본들의 원래 스케일에 배율을 곱한다.")]
            public List<Transform> Bones = new();
            [Tooltip("값 0 일 때 배율")]
            public Vector3 MinScale = new(0.9f, 0.9f, 0.9f);
            [Tooltip("값 1 일 때 배율")]
            public Vector3 MaxScale = new(1.1f, 1.1f, 1.1f);
            [Tooltip("처음 값(0~1). 최소·최대가 1 기준 대칭이면 0.5 가 원래 크기.")]
            [Range(0f, 1f)] public float DefaultValue = 0.5f;
        }

        [SerializeField] private List<ColorParameter> colors = new();
        [SerializeField] private List<ScaleParameter> scales = new();

        private readonly Dictionary<string, Color> colorValues = new();
        private readonly Dictionary<string, float> scaleValues = new();
        private readonly Dictionary<Transform, Vector3> originalScales = new();
        private MaterialPropertyBlock block;
        private bool initialized;

        /// <summary>값이 바뀌면 파라미터 Id 와 함께 호출.</summary>
        public event Action<string> Changed;

        public IReadOnlyList<ColorParameter> Colors => colors;
        public IReadOnlyList<ScaleParameter> Scales => scales;

        private void Awake() => EnsureInitialized();

        /// <summary>모든 값을 기본값으로 만들고 적용한다. 본 원래 스케일은 처음 한 번만 기억한다.</summary>
        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            foreach (var p in scales)
            {
                if (p?.Bones == null) continue;
                foreach (var bone in p.Bones)
                {
                    if (bone != null && !originalScales.ContainsKey(bone)) originalScales[bone] = bone.localScale;
                }
            }
            ResetAllWithoutNotify();
        }

        public bool SetColor(string id, Color color)
        {
            EnsureInitialized();
            var p = FindColor(id);
            if (p == null) return false;
            colorValues[p.Id] = color;
            ApplyColor(p, color);
            Changed?.Invoke(p.Id);
            return true;
        }

        public bool TryGetColor(string id, out Color color)
        {
            EnsureInitialized();
            color = default;
            var p = FindColor(id);
            return p != null && colorValues.TryGetValue(p.Id, out color);
        }

        /// <summary>value 는 0~1 로 잘린다.</summary>
        public bool SetValue(string id, float value)
        {
            EnsureInitialized();
            var p = FindScale(id);
            if (p == null) return false;
            value = Mathf.Clamp01(value);
            scaleValues[p.Id] = value;
            ApplyScale(p, value);
            Changed?.Invoke(p.Id);
            return true;
        }

        public bool TryGetValue(string id, out float value)
        {
            EnsureInitialized();
            value = 0f;
            var p = FindScale(id);
            return p != null && scaleValues.TryGetValue(p.Id, out value);
        }

        /// <summary>모든 파라미터를 기본값으로. Changed 는 파라미터마다 한 번씩.</summary>
        public void ResetAll()
        {
            EnsureInitialized();
            ResetAllWithoutNotify();
            foreach (var p in colors) if (p != null) Changed?.Invoke(p.Id);
            foreach (var p in scales) if (p != null) Changed?.Invoke(p.Id);
        }

        private void ResetAllWithoutNotify()
        {
            foreach (var p in colors)
            {
                if (p == null || string.IsNullOrEmpty(p.Id)) continue;
                colorValues[p.Id] = p.DefaultColor;
                ApplyColor(p, p.DefaultColor);
            }
            foreach (var p in scales)
            {
                if (p == null || string.IsNullOrEmpty(p.Id)) continue;
                scaleValues[p.Id] = p.DefaultValue;
                ApplyScale(p, p.DefaultValue);
            }
        }

        private void ApplyColor(ColorParameter p, Color color)
        {
            if (p.Renderers == null || p.Channel < 0 || p.Channel >= DressColors.MaxChannels) return;
            block ??= new MaterialPropertyBlock();
            foreach (var r in p.Renderers)
            {
                if (r == null) continue;
                // 다른 값(HideMask 등)이 같은 블록을 쓰므로 읽고 덧쓴다.
                r.GetPropertyBlock(block);
                block.SetColor(DressColors.PropertyId(p.Channel), color);
                r.SetPropertyBlock(block);
            }
        }

        private void ApplyScale(ScaleParameter p, float value)
        {
            if (p.Bones == null) return;
            var factor = Vector3.Lerp(p.MinScale, p.MaxScale, value);
            foreach (var bone in p.Bones)
            {
                if (bone == null || !originalScales.TryGetValue(bone, out var original)) continue;
                bone.localScale = Vector3.Scale(original, factor);
            }
        }

        private ColorParameter FindColor(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var p in colors) if (p != null && p.Id == id) return p;
            return null;
        }

        private ScaleParameter FindScale(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var p in scales) if (p != null && p.Id == id) return p;
            return null;
        }

        internal void ConfigureForTest(List<ColorParameter> colorParams, List<ScaleParameter> scaleParams)
        {
            colors = colorParams ?? new List<ColorParameter>();
            scales = scaleParams ?? new List<ScaleParameter>();
            initialized = false;
            originalScales.Clear();
            colorValues.Clear();
            scaleValues.Clear();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            var seen = new HashSet<string>();
            foreach (var p in colors)
                if (p != null && !string.IsNullOrEmpty(p.Id) && !seen.Add(p.Id))
                    Debug.LogWarning($"[AvatarAppearance] 파라미터 Id '{p.Id}' 가 중복됩니다.", this);
            foreach (var p in scales)
                if (p != null && !string.IsNullOrEmpty(p.Id) && !seen.Add(p.Id))
                    Debug.LogWarning($"[AvatarAppearance] 파라미터 Id '{p.Id}' 가 중복됩니다.", this);
        }
#endif
    }
}
