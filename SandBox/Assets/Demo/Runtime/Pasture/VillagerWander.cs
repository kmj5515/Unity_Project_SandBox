using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>
    /// 돌아다니는 마을 사람 움직임 계산(씬 없이 테스트할 수 있는 부분). 구역은 중심 기준 ±half 직사각형(XZ).
    /// 걸어갈 곳·방향은 목장 동물과 같은 <see cref="PastureWander"/> 계산을 쓴다.
    /// </summary>
    public static class VillagerWalk
    {
        /// <summary>PlayerLocomotion 컨트롤러에서 걷기 클립이 놓인 Speed 값.</summary>
        public const float WalkBlend = 0.44f;
        /// <summary>걷기 클립이 크기 1일 때 실제로 나아가는 빠르기(m/s, Starter Assets 기준).</summary>
        public const float ClipWalkSpeed = 2f;
        public const float YieldRadius = 1.4f;

        /// <summary>모델 크기가 scale일 때 발이 미끄러지지 않는 걷기 빠르기.</summary>
        public static float NaturalWalkSpeed(float scale) => ClipWalkSpeed * Mathf.Max(0.1f, scale);

        /// <summary>실제 빠르기(m/s)를 Animator Speed 값(0~1)으로. 크기에 맞춰 걷기 클립이 제 빠르기로 돈다.</summary>
        public static float AnimatorSpeed(float metersPerSecond, float scale) =>
            Mathf.Clamp01(WalkBlend * metersPerSecond / NaturalWalkSpeed(scale));

        /// <summary>쉬는 시간(초). 2~5초.</summary>
        public static float RestDuration(System.Random rng) => 2f + 3f * (float)rng.NextDouble();

        /// <summary>플레이어가 바로 앞(가까이)에 있으면 비켜 서서 기다린다.</summary>
        public static bool ShouldYield(Vector2 self, Vector2 player, float radius = YieldRadius) =>
            (self - player).sqrMagnitude < radius * radius;
    }

    /// <summary>
    /// 정해진 구역(길 위) 안을 걷기 ↔ 쉬기로 돌아다니는 마을 사람. 플레이어 걷기 컨트롤러의 Speed 값을 넣어 걷는 동작을 낸다.
    /// 누가 말을 걸면(<see cref="NpcTalker.IsTalking"/>) 그 자리에 서고(돌아보는 건 NpcTalker가 한다), 대화가 끝나면 다시 걷는다.
    /// 플레이어(같이 하기면 누구든)가 아주 가까우면 잠깐 멈춰 기다린다.
    /// 같이 하기: 호스트가 움직이고 참가자는 받은 상태를 따라간다(<see cref="AmbientSync"/>). 다른 사람과 이야기 중이어도 선다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VillagerWander : MonoBehaviour, IAmbientActor
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");

        [SerializeField] private Vector3 areaCenter;
        [SerializeField] private Vector2 areaHalf = new(4f, 1.5f);
        [SerializeField, Min(0.1f)] private float walkSpeed = 1.5f;
        [Tooltip("모델 크기(걷기 동작 빠르기를 맞출 때 쓴다)")]
        [SerializeField, Min(0.1f)] private float modelScale = 1f;
        [SerializeField] private Animator animator;
        [Tooltip("0이면 실행할 때마다 다르게 움직인다.")]
        [SerializeField] private int seed;

        private NpcTalker talker;
        private System.Random rng;
        private bool walking;
        private float restLeft;
        private Vector2 target;
        private float shownSpeed;
        private AmbientState remote;
        private bool hasRemote;

        public bool IsWalking => walking;
        public Vector2 Target => target;
        public Vector3 AreaCenter => areaCenter;
        public Vector2 AreaHalf => areaHalf;

        public void Configure(Vector3 center, Vector2 half, float speed, float scale, Animator newAnimator, int newSeed = 0)
        {
            areaCenter = center;
            areaHalf = half;
            walkSpeed = speed;
            modelScale = scale;
            animator = newAnimator;
            seed = newSeed;
        }

        private void OnEnable()
        {
            talker = GetComponent<NpcTalker>();
            if (talker != null) talker.ReturnToHomeYaw = false;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            rng = new System.Random(seed != 0 ? seed : System.Environment.TickCount ^ GetInstanceID());
            StartRest();
            restLeft *= (float)rng.NextDouble();
            hasRemote = false;
            AmbientSync.Register(this);
        }

        private void OnDisable() => AmbientSync.Unregister(this);

        public AmbientState Capture() => new()
        {
            Position = transform.position,
            Yaw = transform.eulerAngles.y,
            Anim = (byte)Mathf.RoundToInt(Mathf.Clamp01(shownSpeed) * 255f),
        };

        public void Follow(in AmbientState state)
        {
            if (!hasRemote || (state.Position - transform.position).sqrMagnitude > AmbientSync.SnapDistance * AmbientSync.SnapDistance)
            {
                transform.SetPositionAndRotation(state.Position, Quaternion.Euler(0f, state.Yaw, 0f));
            }
            remote = state;
            hasRemote = true;
        }

        // 참가자: 받은 자리·방향·걷기 정도로 부드럽게 다가간다. 내가 말 거는 중이면 방향은 NpcTalker(나를 돌아보기)에 맡긴다.
        private void FollowRemote(float dt)
        {
            if (!hasRemote) return;
            float k = AmbientSync.FollowFactor(dt);
            transform.position = Vector3.Lerp(transform.position, remote.Position, k);
            if (talker == null || !talker.IsTalking)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, remote.Yaw, 0f), k);
            shownSpeed = Mathf.MoveTowards(shownSpeed, remote.Anim / 255f, 2.5f * dt);
            if (animator != null && animator.runtimeAnimatorController != null) animator.SetFloat(SpeedHash, shownSpeed);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (AmbientSync.IsFollower)
            {
                FollowRemote(dt);
                return;
            }

            float speed = 0f;
            var here = ToLocal(transform.position);

            bool talking = talker != null && talker.IsBusy;
            bool yielding = !talking && walking && PlayerPresence.TryNearest(transform.position, out var p) && VillagerWalk.ShouldYield(here, ToLocal(p));

            if (talking || yielding)
            {
                // 그 자리에 선다. 걷던 길은 기억했다가 이어 간다.
            }
            else if (walking)
            {
                var to = target - here;
                float dist = to.magnitude;
                if (dist <= PastureWander.ArriveDistance)
                {
                    StartRest();
                }
                else
                {
                    float yaw = PastureWander.StepYaw(transform.eulerAngles.y, PastureWander.YawTo(here, target), PastureWander.TurnSpeed * 2f * dt);
                    transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    // 방향이 많이 틀어져 있으면 먼저 돌고 걷는다.
                    float facing = Mathf.Abs(Mathf.DeltaAngle(yaw, PastureWander.YawTo(here, target)));
                    speed = facing < 60f ? walkSpeed : 0f;
                    float step = Mathf.Min(dist, speed * dt);
                    var next = PastureWander.Clamp(here + to / dist * step, areaHalf, 0f);
                    transform.position = ToWorld(next, transform.position.y);
                }
            }
            else
            {
                restLeft -= dt;
                if (restLeft <= 0f)
                {
                    walking = true;
                    target = PastureWander.PickTarget(here, areaHalf, 0.3f, null, rng);
                }
            }

            shownSpeed = Mathf.MoveTowards(shownSpeed, VillagerWalk.AnimatorSpeed(speed, modelScale), 2.5f * dt);
            if (animator != null && animator.runtimeAnimatorController != null) animator.SetFloat(SpeedHash, shownSpeed);
        }

        private void StartRest()
        {
            walking = false;
            restLeft = VillagerWalk.RestDuration(rng);
        }

        private Vector2 ToLocal(Vector3 world) => new(world.x - areaCenter.x, world.z - areaCenter.z);
        private Vector3 ToWorld(Vector2 local, float y) => new(areaCenter.x + local.x, y, areaCenter.z + local.y);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
            Gizmos.DrawWireCube(areaCenter, new Vector3(areaHalf.x * 2f, 0.05f, areaHalf.y * 2f));
        }
    }
}
