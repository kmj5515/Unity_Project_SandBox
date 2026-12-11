using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>무늬 모양. 값은 셰이더(_DressPattern.x)와 맞춘다.</summary>
    public enum DressPatternShape
    {
        None = 0,
        Stripe = 1,
        DiagonalStripe = 2,
        Gingham = 3,
        Grid = 4,
        Dot = 5,
        Heart = 6,
        Flower = 7,
    }

    /// <summary>
    /// 무늬 한 가지. 옷의 메인 색 영역에 무늬 색으로 그려진다.
    /// 좌표는 아바타 기본 자세 기준 미터 단위라서 같은 무늬는 어느 옷에서나 같은 크기로 보인다.
    /// </summary>
    public sealed class DressPattern
    {
        public DressPattern(string id, string displayName, DressPatternShape shape, float density, float size)
        {
            Id = id;
            DisplayName = displayName;
            Shape = shape;
            Density = density;
            Size = size;
        }

        /// <summary>프리셋에 저장되는 이름.</summary>
        public string Id { get; }
        public string DisplayName { get; }
        public DressPatternShape Shape { get; }
        /// <summary>1m 당 반복 수.</summary>
        public float Density { get; }
        /// <summary>한 칸 안에서 무늬가 차지하는 크기(0~1, 모양마다 뜻이 조금 다르다).</summary>
        public float Size { get; }

        /// <summary>셰이더 _DressPattern 값.</summary>
        public Vector4 ShaderValue => new((float)Shape, Density, Size, 0f);
    }

    /// <summary>
    /// 무늬 목록과 셰이더와의 약속.
    /// 셰이더(DressLitInput.hlsl 의 DressPatternCoverage)와 <see cref="Coverage"/> 는 같은 계산을 한다 — 한쪽을 바꾸면 다른 쪽도 바꾼다.
    /// </summary>
    public static class DressPatterns
    {
        public static readonly int PatternId = Shader.PropertyToID("_DressPattern");
        public static readonly int ColorId = Shader.PropertyToID("_DressPatternColor");
        public const string PositionMapName = "_DressPatternPos";
        public const string NormalMapName = "_DressPatternNormal";

        /// <summary>무늬를 처음 고를 때의 무늬 색.</summary>
        public static readonly Color DefaultColor = Color.white;

        private static readonly DressPattern[] all =
        {
            new("stripe_thin", "가는 줄무늬", DressPatternShape.Stripe, 14f, 0.35f),
            new("stripe_wide", "굵은 줄무늬", DressPatternShape.Stripe, 6f, 0.5f),
            new("stripe_diagonal", "사선 줄무늬", DressPatternShape.DiagonalStripe, 9f, 0.45f),
            new("gingham", "깅엄 체크", DressPatternShape.Gingham, 9f, 0.5f),
            new("gingham_big", "큰 체크", DressPatternShape.Gingham, 4.5f, 0.5f),
            new("grid", "격자", DressPatternShape.Grid, 8f, 0.12f),
            new("dot_small", "작은 물방울", DressPatternShape.Dot, 14f, 0.22f),
            new("dot_big", "큰 물방울", DressPatternShape.Dot, 6f, 0.3f),
            new("heart", "하트", DressPatternShape.Heart, 7f, 0.36f),
            new("flower_small", "작은 꽃", DressPatternShape.Flower, 9f, 0.4f),
            new("flower_big", "큰 꽃", DressPatternShape.Flower, 4.5f, 0.42f),
        };

        public static IReadOnlyList<DressPattern> All => all;

        /// <summary>없으면 null.</summary>
        public static DressPattern Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var p in all)
            {
                if (p.Id == id) return p;
            }
            return null;
        }

        /// <summary>
        /// 평면 좌표 q(미터, x = 가로, y = 높이)에서 무늬가 덮는 정도(0 또는 1, 체크의 겹치지 않은 띠는 0.5).
        /// 셰이더는 같은 식에 경계 부드럽게 하기만 더한다. UI 미리보기·테스트용.
        /// </summary>
        public static float Coverage(DressPattern pattern, Vector2 q)
        {
            if (pattern == null) return 0f;
            var p = q * pattern.Density;
            float s = pattern.Size;
            switch (pattern.Shape)
            {
                case DressPatternShape.Stripe:
                    return Inside(StripeDistance(p.y, s));
                case DressPatternShape.DiagonalStripe:
                    return Inside(StripeDistance((p.x + p.y) * 0.70710678f, s));
                case DressPatternShape.Gingham:
                    return 0.5f * (Inside(StripeDistance(p.x, s)) + Inside(StripeDistance(p.y, s)));
                case DressPatternShape.Grid:
                    return Mathf.Max(Inside(StripeDistance(p.x, s)), Inside(StripeDistance(p.y, s)));
                case DressPatternShape.Dot:
                    return Inside(DotDistance(Staggered(p), s));
                case DressPatternShape.Heart:
                    return Inside(HeartDistance(Staggered(p), s));
                case DressPatternShape.Flower:
                    var c = Staggered(p);
                    return Inside(FlowerDistance(c, s)) * (1f - Inside(DotDistance(c, s * 0.22f)));
                default:
                    return 0f;
            }
        }

        private static float Inside(float d) => d <= 0f ? 1f : 0f;

        private static float Frac(float x) => x - Mathf.Floor(x);

        /// <summary>줄 하나의 거리(칸 단위, 음수 = 안). 칸의 size 만큼이 줄.</summary>
        private static float StripeDistance(float x, float size) => Mathf.Abs(Frac(x) - 0.5f) - size * 0.5f;

        /// <summary>한 줄 걸러 반 칸 민 격자의 칸 안 좌표(-0.5~0.5).</summary>
        private static Vector2 Staggered(Vector2 p)
        {
            float row = Mathf.Floor(p.y);
            float shift = Frac(row * 0.5f) * 1f; // 홀수 줄 = 0.5
            return new Vector2(Frac(p.x + shift) - 0.5f, Frac(p.y) - 0.5f);
        }

        private static float DotDistance(Vector2 c, float radius) => c.magnitude - radius;

        /// <summary>꽃잎 5장. cos(5θ) 를 각도 없이 계산해 셰이더에서 이음매가 생기지 않게 한다.</summary>
        private static float FlowerDistance(Vector2 c, float size)
        {
            float r = c.magnitude;
            float cos = r > 1e-5f ? c.y / r : 0f;
            float cos5 = ((16f * cos * cos - 20f) * cos * cos + 5f) * cos;
            return r - size * (0.62f + 0.38f * cos5);
        }

        /// <summary>하트(뾰족한 쪽이 아래). size = 칸 대비 높이 비율.</summary>
        private static float HeartDistance(Vector2 c, float size)
        {
            // 원 두 개 + 원에 접하며 아래로 모이는 V. 높이 약 1.04 를 칸 가운데에 둔다. 셰이더와 같은 식.
            var p = c / size;
            p.x = Mathf.Abs(p.x);
            p.y -= 0.07f;
            float circle = (p - new Vector2(0.24f, 0.18f)).magnitude - 0.27f;
            float v = Mathf.Max(p.x * 0.8f - p.y * 0.6f - 0.354f, p.y - 0.06f);
            return Mathf.Min(circle, v) * size;
        }
    }
}
