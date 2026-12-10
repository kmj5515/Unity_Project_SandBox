using UIStack;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Demo
{
    /// <summary>
    /// 데모 캐릭터 이동. 카메라 기준 WASD·방향키·왼스틱, CharacterController 충돌, 중력.
    /// 걷기 클립이 없을 때는 <see cref="visual"/>을 위아래로 흔들고 진행 방향으로 기울여 걷는 느낌을 낸다.
    /// Animator 에 컨트롤러와 <see cref="animatorSpeedParameter"/> 파라미터가 있으면 속도(0~1)를 넘기고 절차적 연출은 끈다.
    /// UI가 게임플레이 입력을 막는 동안(UI 스택의 입력 모드가 Menu: 일시정지 메뉴, 꾸미기 화면)은 멈춰 서서 대기 자세로 있는다.
    /// 어떤 화면이 열렸는지는 모르고 <see cref="UIRouter.GameplayInputAllowed"/> 하나만 본다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed class PlayerMover : MonoBehaviour
    {
        [Header("입력")]
        // 바인딩은 여기서 붙이지 않는다. 필드 초기화는 직렬화 중(도메인 리로드 등)에도 돌고,
        // 그때는 Input System이 준비되지 않아 조합 바인딩(.With)이 NullReferenceException을 낸다.
        // 기본 바인딩은 Reset(에디터에서 추가할 때)과 Awake(비어 있을 때만)에서 붙인다.
        [SerializeField] private InputAction move = new("Move", InputActionType.Value, expectedControlType: "Vector2");

        [Header("이동")]
        [Tooltip("최고 속도 (m/s)")]
        [SerializeField, Min(0f)] private float moveSpeed = 4.5f;
        [Tooltip("속도가 붙고 줄어드는 빠르기. 클수록 즉각 반응")]
        [SerializeField, Min(0.1f)] private float acceleration = 18f;
        [Tooltip("진행 방향으로 몸을 돌리는 속도 (도/초)")]
        [SerializeField, Min(0f)] private float turnSpeed = 720f;
        [SerializeField] private float gravity = -25f;

        [Header("참조 (비우면 자동)")]
        [Tooltip("이동 방향 기준 카메라. 비우면 Main Camera")]
        [SerializeField] private Transform cameraTransform;
        [Tooltip("게임플레이 입력을 막을지 물어볼 UI 라우터. 비우면 씬에서 찾는다")]
        [SerializeField] private UIRouter uiRouter;

        [Header("걷기 연출 (클립이 없을 때)")]
        [Tooltip("흔들고 기울일 자식(아바타 모델). 비우면 연출 없음")]
        [SerializeField] private Transform visual;
        [SerializeField, Min(0f)] private float bobHeight = 0.07f;
        [Tooltip("초당 걸음 수")]
        [SerializeField, Min(0f)] private float stepsPerSecond = 3.2f;
        [SerializeField, Range(0f, 20f)] private float leanAngle = 7f;

        [Header("애니메이터 (선택)")]
        [Tooltip("이 이름의 float 파라미터가 있으면 0~1 속도를 넘긴다")]
        [SerializeField] private string animatorSpeedParameter = "Speed";

        private CharacterController body;
        private Animator animator;
        private int speedHash;
        private bool useAnimator;

        private Vector3 velocity;      // 수평 속도
        private float verticalSpeed;
        private float stepPhase;
        private Vector3 visualRestPosition;
        private Quaternion visualRestRotation;

        /// <summary>0(정지) ~ 1(최고 속도).</summary>
        public float NormalizedSpeed => moveSpeed > 0f ? Mathf.Clamp01(velocity.magnitude / moveSpeed) : 0f;

        private bool Blocked => uiRouter != null && !uiRouter.GameplayInputAllowed;

        private void Reset() => AddDefaultMoveBindings(move);

        private void Awake()
        {
            if (move.bindings.Count == 0) AddDefaultMoveBindings(move);
            body = GetComponent<CharacterController>();
            if (uiRouter == null) uiRouter = FindAnyObjectByType<UIRouter>();
            if (visual != null)
            {
                visualRestPosition = visual.localPosition;
                visualRestRotation = visual.localRotation;
            }
            ResolveAnimator();
        }

        private void OnEnable() => move.Enable();
        private void OnDisable() => move.Disable();

        private void Update()
        {
            if (Blocked)
            {
                StopInPlace();
                return;
            }

            Vector3 desired = DesiredDirection(move.ReadValue<Vector2>()) * moveSpeed;
            velocity = Vector3.MoveTowards(velocity, desired, acceleration * moveSpeed * Time.deltaTime);

            if (body.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f; // 경사·계단에서 바닥에 붙여 둔다
            verticalSpeed += gravity * Time.deltaTime;

            body.Move((velocity + Vector3.up * verticalSpeed) * Time.deltaTime);

            if (desired.sqrMagnitude > 0.0001f)
            {
                var look = Quaternion.LookRotation(desired, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
            }

            if (useAnimator) animator.SetFloat(speedHash, NormalizedSpeed);
            else AnimateVisual();
        }

        private Vector3 DesiredDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.0001f) return Vector3.zero;
            input = Vector2.ClampMagnitude(input, 1f);

            var cam = cameraTransform != null ? cameraTransform : Camera.main != null ? Camera.main.transform : null;
            Vector3 forward = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up) : Vector3.forward;
            if (forward.sqrMagnitude < 0.0001f) forward = cam.up; // 카메라가 수직으로 내려다볼 때
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return forward * input.y + right * input.x;
        }

        // 꾸미기 화면이 열린 동안: 걷던 자세로 굳지 않게 속도를 0으로 돌려 대기 자세로 둔다.
        private void StopInPlace()
        {
            if (velocity == Vector3.zero) return;
            velocity = Vector3.zero;
            if (useAnimator) animator.SetFloat(speedHash, 0f);
            else if (visual != null)
            {
                visual.localPosition = visualRestPosition;
                visual.localRotation = visualRestRotation;
            }
        }

        private void AnimateVisual()
        {
            if (visual == null) return;
            float speed01 = NormalizedSpeed;
            stepPhase += stepsPerSecond * Mathf.PI * Time.deltaTime * Mathf.Max(speed01, 0.25f);
            if (stepPhase > Mathf.PI * 2f) stepPhase -= Mathf.PI * 2f;

            // 한 걸음마다 한 번 튀어 오른다: |sin| 은 주기 π 이므로 2π 동안 두 걸음.
            float bob = Mathf.Abs(Mathf.Sin(stepPhase)) * bobHeight * speed01;
            visual.localPosition = visualRestPosition + Vector3.up * bob;
            visual.localRotation = visualRestRotation * Quaternion.Euler(leanAngle * speed01, 0f, 0f);
        }

        private void ResolveAnimator()
        {
            useAnimator = false;
            animator = GetComponentInChildren<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null || string.IsNullOrEmpty(animatorSpeedParameter))
                return;
            speedHash = Animator.StringToHash(animatorSpeedParameter);
            foreach (var p in animator.parameters)
            {
                if (p.nameHash == speedHash && p.type == AnimatorControllerParameterType.Float)
                {
                    useAnimator = true;
                    return;
                }
            }
        }

        /// <summary>WASD·방향키·왼스틱. 바인딩이 빈 액션에 부른다(Reset은 필드를 초기값으로 되돌린 뒤 불린다).</summary>
        private static void AddDefaultMoveBindings(InputAction action)
        {
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            action.AddBinding("<Gamepad>/leftStick");
        }
    }
}
