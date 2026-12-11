using System;
using System.Collections.Generic;
using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>목장 동물이 지금 하는 일.</summary>
    public enum PastureActivity { Idle, Graze, Walk, Flee }

    /// <summary>
    /// 목장 동물 움직임 계산(씬 없이 테스트할 수 있는 부분). 좌표는 목장 중심 기준 XZ 평면이다.
    /// 목장은 중심에서 ±half 크기의 직사각형이고, 울타리에 붙지 않게 margin만큼 안쪽만 쓴다.
    /// </summary>
    public static class PastureWander
    {
        public const float WalkSpeed = 0.9f;
        public const float FleeSpeed = 2.2f;
        public const float TurnSpeed = 180f;  // 도/초
        public const float FleeRadius = 2.6f; // 플레이어가 이만큼 다가오면 비켜 간다
        public const float FleeDistance = 3f;
        public const float ArriveDistance = 0.15f;

        public static Vector2 Clamp(Vector2 p, Vector2 half, float margin)
        {
            var h = Inner(half, margin);
            return new Vector2(Mathf.Clamp(p.x, -h.x, h.x), Mathf.Clamp(p.y, -h.y, h.y));
        }

        public static Vector2 RandomPoint(Vector2 half, float margin, System.Random rng)
        {
            var h = Inner(half, margin);
            return new Vector2(Lerp(-h.x, h.x, rng), Lerp(-h.y, h.y, rng));
        }

        /// <summary>
        /// 다음에 걸어갈 곳. 몇 군데를 뽑아서 다른 동물과 가장 먼 곳을 고르고, 너무 가까운 곳은 피한다.
        /// </summary>
        public static Vector2 PickTarget(Vector2 from, Vector2 half, float margin, IReadOnlyList<Vector2> others, System.Random rng, int samples = 6)
        {
            Vector2 best = RandomPoint(half, margin, rng);
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < samples; i++)
            {
                var p = RandomPoint(half, margin, rng);
                float nearest = float.PositiveInfinity;
                if (others != null)
                    foreach (var o in others) nearest = Mathf.Min(nearest, (o - p).sqrMagnitude);
                // 다른 동물과 멀수록 좋고, 지금 자리에서 너무 가깝거나(제자리걸음) 너무 멀면 덜 좋다.
                float travel = (p - from).magnitude;
                float score = Mathf.Min(nearest, 16f) - Mathf.Abs(travel - 3f) * 0.5f;
                if (score > bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        /// <summary>걷기를 마친 뒤 쉴 동작. 풀 뜯기가 조금 더 잦다.</summary>
        public static PastureActivity NextRest(System.Random rng) =>
            rng.NextDouble() < 0.6 ? PastureActivity.Graze : PastureActivity.Idle;

        public static float RestDuration(PastureActivity activity, System.Random rng) => activity switch
        {
            PastureActivity.Graze => Lerp(4f, 9f, rng),
            PastureActivity.Idle => Lerp(2f, 5f, rng),
            _ => 0f,
        };

        public static bool ShouldFlee(Vector2 animal, Vector2 player, float radius = FleeRadius) =>
            (animal - player).sqrMagnitude < radius * radius;

        /// <summary>플레이어 반대쪽으로 distance만큼. 울타리에 막히면 울타리를 따라 옆으로 비킨다.</summary>
        public static Vector2 FleeTarget(Vector2 animal, Vector2 player, Vector2 half, float margin, float distance = FleeDistance)
        {
            var away = animal - player;
            if (away.sqrMagnitude < 1e-6f) away = Vector2.right;
            var target = Clamp(animal + away.normalized * distance, half, margin);
            if ((target - animal).sqrMagnitude < 0.25f)
            {
                // 구석에 몰렸다: 옆으로.
                var side = new Vector2(-away.y, away.x).normalized;
                var a = Clamp(animal + side * distance, half, margin);
                var b = Clamp(animal - side * distance, half, margin);
                target = (a - player).sqrMagnitude >= (b - player).sqrMagnitude ? a : b;
            }
            return target;
        }

        /// <summary>yaw(도)를 target 쪽으로 최대 maxDelta만큼 돌린다.</summary>
        public static float StepYaw(float current, float target, float maxDelta) =>
            Mathf.MoveTowardsAngle(current, target, maxDelta);

        public static float YawTo(Vector2 from, Vector2 to)
        {
            var d = to - from;
            return Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
        }

        private static Vector2 Inner(Vector2 half, float margin) =>
            new(Mathf.Max(0f, half.x - margin), Mathf.Max(0f, half.y - margin));

        private static float Lerp(float a, float b, System.Random rng) => a + (b - a) * (float)rng.NextDouble();
    }
}
