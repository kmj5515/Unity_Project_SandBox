using UIStack;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Demo
{
    /// <summary>
    /// 쿼터뷰 추적 카메라. 고정 각도로 대상을 부드럽게 따라가고, 휠로 줌, Q/E 로 45°씩 돈다.
    /// UI가 게임플레이 입력을 막는 동안(<see cref="UIRouter.GameplayInputAllowed"/>가 false)은 카메라를 건드리지 않는다.
    /// 꾸미기 화면은 카메라를 잠시 빌렸다가 닫히며 원래 자세를 되돌려 주므로 이어서 따라간다.
    /// 에디터에서 값을 바꾸면 바로 그 구도로 옮겨 보여 준다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QuarterViewCamera : MonoBehaviour
    {
        [Header("대상")]
        [Tooltip("따라갈 대상. 비우면 씬의 PlayerMover")]
        [SerializeField] private Transform target;
        [Tooltip("대상 발밑에서 바라볼 지점까지의 높이")]
        [SerializeField] private Vector3 targetOffset = new(0f, 1f, 0f);

        [Header("구도")]
        [Tooltip("내려다보는 각도")]
        [SerializeField, Range(10f, 89f)] private float pitch = 42f;
        [Tooltip("수평 방향. 0 = 북쪽(+Z)을 바라봄")]
        [SerializeField] private float yaw = 0f;
        [SerializeField, Min(1f)] private float distance = 16f;
        [SerializeField] private Vector2 distanceRange = new(7f, 32f);

        [Header("움직임")]
        [Tooltip("따라가는 지연(초). 0 이면 딱 붙는다")]
        [SerializeField, Min(0f)] private float followSmoothTime = 0.18f;
        [SerializeField, Min(0f)] private float rotateSmoothTime = 0.2f;
        [SerializeField, Min(0f)] private float zoomSmoothTime = 0.12f;
        [Tooltip("휠 한 칸에 바뀌는 거리")]
        [SerializeField, Min(0.1f)] private float zoomStep = 2.5f;
        [Tooltip("Q/E 한 번에 도는 각도")]
        [SerializeField, Range(15f, 180f)] private float rotateStep = 45f;

        [Tooltip("패드 오른쪽 스틱을 끝까지 밀었을 때 1초에 바뀌는 거리")]
        [SerializeField, Min(0.1f)] private float padZoomSpeed = 14f;

        [Header("입력")]
        // 바인딩은 필드 초기화에서 붙이지 않는다(씬을 읽을 때도 초기화가 돌아 저장된 바인딩과 어긋난다). Reset·Awake 에서 붙인다.
        [SerializeField] private InputAction zoom = new("Zoom", InputActionType.Value, expectedControlType: "Axis");
        // 스틱은 휠과 달리 계속 값이 들어오므로 칸 단위가 아니라 속도로 줌한다. 데드존은 Input System 기본값.
        // 직렬화하지 않는 액션이라 여기서 바인딩을 붙여도 된다.
        private readonly InputAction padZoom = new("PadZoom", InputActionType.Value, "<Gamepad>/rightStick/y", expectedControlType: "Axis");
        [SerializeField] private InputAction rotateLeft = new("RotateLeft", InputActionType.Button);
        [SerializeField] private InputAction rotateRight = new("RotateRight", InputActionType.Button);

        [Header("참조 (비우면 자동)")]
        [Tooltip("게임플레이 입력을 막을지 물어볼 UI 라우터. 비우면 씬에서 찾는다")]
        [SerializeField] private UIRouter uiRouter;

        private Vector3 focus;
        private Vector3 focusVelocity;
        private float currentYaw;
        private float yawVelocity;
        private float currentDistance;
        private float distanceVelocity;

        public Transform Target
        {
            get => target;
            set { target = value; Snap(); }
        }

        // 일시 정지 중에는 timeScale 0이라 움직이지 않지만 휠·Q/E 목표값이 쌓이지 않게 입력도 막는다.
        private bool Blocked => GameplayInput.IsBlocked(uiRouter);

        private void Reset() => AddDefaultBindings(onlyEmpty: false);

        private void Awake()
        {
            AddDefaultBindings(onlyEmpty: true);
            if (target == null)
            {
                var mover = FindAnyObjectByType<PlayerMover>();
                if (mover != null) target = mover.transform;
            }
            if (uiRouter == null) uiRouter = FindAnyObjectByType<UIRouter>();
            Snap();
        }

        private void OnEnable()
        {
            zoom.Enable();
            padZoom.Enable();
            rotateLeft.Enable();
            rotateRight.Enable();
        }

        private void OnDisable()
        {
            zoom.Disable();
            padZoom.Disable();
            rotateLeft.Disable();
            rotateRight.Disable();
        }

        private void OnDestroy() => padZoom.Dispose();

        private void Update()
        {
            if (Blocked) return;

            // 휠 값의 크기는 플랫폼마다 달라 방향만 쓴다. 한 프레임에 한 칸.
            float scroll = zoom.ReadValue<float>();
            if (Mathf.Abs(scroll) > 0.01f)
                distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomStep, distanceRange.x, distanceRange.y);

            // 스틱 위 = 가까이.
            float stick = padZoom.ReadValue<float>();
            if (Mathf.Abs(stick) > 0.2f)
                distance = Mathf.Clamp(distance - stick * padZoomSpeed * Time.deltaTime, distanceRange.x, distanceRange.y);

            if (rotateLeft.WasPressedThisFrame()) yaw += rotateStep;
            // 문 앞에서는 E가 "들어가기"라 회전하지 않는다(패드 RB 도 같은 액션이라 함께 쉰다).
            if (rotateRight.WasPressedThisFrame() && !DoorInteractor.ClaimsInteractKey) yaw -= rotateStep;
        }

        private void LateUpdate()
        {
            if (Blocked || target == null) return;

            focus = Vector3.SmoothDamp(focus, target.position + targetOffset, ref focusVelocity, followSmoothTime);
            currentYaw = Mathf.SmoothDampAngle(currentYaw, yaw, ref yawVelocity, rotateSmoothTime);
            currentDistance = Mathf.SmoothDamp(currentDistance, distance, ref distanceVelocity, zoomSmoothTime);
            Apply();
        }

        /// <summary>지연 없이 지금 구도로 바로 옮긴다.</summary>
        [ContextMenu("지금 구도로 맞추기")]
        public void Snap()
        {
            if (target == null) return;
            focus = target.position + targetOffset;
            currentYaw = yaw;
            currentDistance = distance;
            focusVelocity = Vector3.zero;
            yawVelocity = distanceVelocity = 0f;
            Apply();
        }

        private void Apply()
        {
            var rotation = Quaternion.Euler(pitch, currentYaw, 0f);
            transform.SetPositionAndRotation(focus - rotation * Vector3.forward * currentDistance, rotation);
        }

        private void OnValidate()
        {
            if (distanceRange.y < distanceRange.x) distanceRange.y = distanceRange.x;
            distanceRange.x = Mathf.Max(1f, distanceRange.x);
            distance = Mathf.Clamp(distance, distanceRange.x, distanceRange.y);
#if UNITY_EDITOR
            // 편집 중에는 값을 바꾸는 즉시 구도를 보여 준다. OnValidate 안에서 트랜스폼을 바꾸면 경고가 나므로 한 박자 미룬다.
            if (!Application.isPlaying)
                UnityEditor.EditorApplication.delayCall += () => { if (this != null) Snap(); };
#endif
        }

        /// <summary>휠, Q/E, 패드 LB/RB. onlyEmpty 면 바인딩이 하나도 없는 액션에만 붙인다(씬에서 고친 값은 둔다).</summary>
        private void AddDefaultBindings(bool onlyEmpty)
        {
            AddIfEmpty(zoom, onlyEmpty, "<Mouse>/scroll/y");
            AddIfEmpty(rotateLeft, onlyEmpty, "<Keyboard>/q", "<Gamepad>/leftShoulder");
            AddIfEmpty(rotateRight, onlyEmpty, "<Keyboard>/e", "<Gamepad>/rightShoulder");
        }

        private static void AddIfEmpty(InputAction action, bool onlyEmpty, params string[] paths)
        {
            if (onlyEmpty && action.bindings.Count > 0) return;
            foreach (var path in paths) action.AddBinding(path);
        }
    }
}
