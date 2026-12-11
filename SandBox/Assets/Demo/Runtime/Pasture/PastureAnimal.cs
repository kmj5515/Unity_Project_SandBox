using System.Collections.Generic;
using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>
    /// 목장 안 양·염소. 쉬기(서 있기/풀 뜯기) ↔ 걷기를 되풀이하고, 플레이어가 다가오면 반대쪽으로 비켜 간다.
    /// 애니메이터 상태 이름: Idle, Graze, Walk, Trot (에디터 메뉴가 만드는 컨트롤러 기준). 없는 상태는 건너뛴다.
    /// 같이 하기: 호스트가 움직이고(누구든 다가오면 비켜 간다) 참가자는 받은 상태를 따라간다(<see cref="AmbientSync"/>).
    /// </summary>
    public sealed class PastureAnimal : MonoBehaviour, IAmbientActor
    {
        public static readonly int IdleState = Animator.StringToHash("Idle");
        public static readonly int GrazeState = Animator.StringToHash("Graze");
        public static readonly int WalkState = Animator.StringToHash("Walk");
        public static readonly int TrotState = Animator.StringToHash("Trot");

        [SerializeField] private PastureArea area;
        [SerializeField] private Animator animator;
        [Tooltip("0이면 실행할 때마다 다르게 움직인다.")]
        [SerializeField] private int seed;

        private System.Random rng;
        private PastureActivity activity = PastureActivity.Idle;
        private float restLeft;
        private Vector2 target;
        private int playingState;
        private AmbientState remote;
        private bool hasRemote;

        private static readonly List<Vector2> others = new();

        public PastureActivity Activity => activity;
        public Vector2 Target => target;

        public void Configure(PastureArea newArea, Animator newAnimator, int newSeed = 0)
        {
            area = newArea;
            animator = newAnimator;
            seed = newSeed;
        }

        private void OnEnable()
        {
            if (area == null) area = GetComponentInParent<PastureArea>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            rng = new System.Random(seed != 0 ? seed : System.Environment.TickCount ^ GetInstanceID());
            area?.Register(this);
            // 처음엔 모두 다른 동작에서 시작해서 한꺼번에 움직이지 않게 한다.
            StartRest(PastureWander.NextRest(rng));
            restLeft *= (float)rng.NextDouble();
            playingState = 0;
            hasRemote = false;
            AmbientSync.Register(this);
        }

        private void OnDisable()
        {
            area?.Unregister(this);
            AmbientSync.Unregister(this);
        }

        public AmbientState Capture() => new()
        {
            Position = transform.position,
            Yaw = transform.eulerAngles.y,
            Anim = (byte)activity,
        };

        public void Follow(in AmbientState state)
        {
            if (!hasRemote || (state.Position - transform.position).sqrMagnitude > AmbientSync.SnapDistance * AmbientSync.SnapDistance)
                transform.SetPositionAndRotation(state.Position, Quaternion.Euler(0f, state.Yaw, 0f));
            remote = state;
            hasRemote = true;
        }

        // 참가자: 받은 자리·방향으로 다가가고, 받은 활동의 동작을 튼다.
        private void FollowRemote(float dt)
        {
            if (!hasRemote) return;
            float k = AmbientSync.FollowFactor(dt);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, remote.Position, k),
                Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, remote.Yaw, 0f), k));
            var a = remote.Anim <= (byte)PastureActivity.Flee ? (PastureActivity)remote.Anim : PastureActivity.Idle;
            activity = a;
            Play(a switch
            {
                PastureActivity.Graze => GrazeState,
                PastureActivity.Walk => WalkState,
                PastureActivity.Flee => TrotState,
                _ => IdleState,
            });
        }

        private void Update()
        {
            if (area == null) return;
            float dt = Time.deltaTime;
            if (AmbientSync.IsFollower)
            {
                FollowRemote(dt);
                return;
            }
            var here = area.ToLocal(transform.position);

            if (PlayerPresence.TryNearest(transform.position, out var playerWorld))
            {
                var p = area.ToLocal(playerWorld);
                if (PastureWander.ShouldFlee(here, p) && activity != PastureActivity.Flee)
                {
                    activity = PastureActivity.Flee;
                    target = PastureWander.FleeTarget(here, p, area.Half, area.Margin);
                }
            }

            switch (activity)
            {
                case PastureActivity.Idle:
                case PastureActivity.Graze:
                    Play(activity == PastureActivity.Graze ? GrazeState : IdleState);
                    restLeft -= dt;
                    if (restLeft <= 0f)
                    {
                        activity = PastureActivity.Walk;
                        target = PastureWander.PickTarget(here, area.Half, area.Margin, OtherPositions(), rng);
                    }
                    break;

                case PastureActivity.Walk:
                case PastureActivity.Flee:
                    bool flee = activity == PastureActivity.Flee;
                    Play(flee ? TrotState : WalkState);
                    if (MoveTowards(here, target, flee ? PastureWander.FleeSpeed : PastureWander.WalkSpeed, dt))
                        StartRest(PastureWander.NextRest(rng));
                    break;
            }
        }

        private void StartRest(PastureActivity rest)
        {
            activity = rest;
            restLeft = PastureWander.RestDuration(rest, rng);
        }

        /// <returns>도착했으면 true.</returns>
        private bool MoveTowards(Vector2 here, Vector2 to, float speed, float dt)
        {
            var delta = to - here;
            if (delta.magnitude <= PastureWander.ArriveDistance) return true;

            float yaw = area.ToLocalYaw(transform.eulerAngles.y);
            float want = PastureWander.YawTo(here, to);
            yaw = PastureWander.StepYaw(yaw, want, PastureWander.TurnSpeed * dt);
            transform.rotation = Quaternion.Euler(0f, area.ToWorldYaw(yaw), 0f);

            // 많이 돌아야 하면 제자리에서 먼저 돈다(옆걸음 방지).
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, want)) > 60f) return false;
            float step = Mathf.Min(speed * dt, delta.magnitude);
            var next = PastureWander.Clamp(here + delta.normalized * step, area.Half, area.Margin);
            var world = area.ToWorld(next);
            world.y = transform.position.y;
            transform.position = world;
            return (to - next).magnitude <= PastureWander.ArriveDistance;
        }

        private void Play(int state)
        {
            if (animator == null || playingState == state) return;
            playingState = state;
            if (animator.HasState(0, state)) animator.CrossFadeInFixedTime(state, 0.25f);
        }

        private IReadOnlyList<Vector2> OtherPositions()
        {
            others.Clear();
            foreach (var a in area.Animals)
            {
                if (a == null || a == this) continue;
                others.Add(area.ToLocal(a.transform.position));
                if (a.activity is PastureActivity.Walk or PastureActivity.Flee) others.Add(a.target);
            }
            return others;
        }

    }
}
