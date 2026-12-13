using Cysharp.Threading.Tasks;
using Demo.Pasture;
using UIStack;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Demo
{
    /// <summary>
    /// 플레이어가 문을 드나든다. 가까운 <see cref="DoorPortal"/> 앞에서 안내를 띄우고, E(패드 X)를 누르면
    /// 카메라가 문 쪽으로 다가가며 화면이 검게 덮이고 → 반대편 문 앞으로 옮긴 뒤 → 화면을 걷는다.
    /// UI가 게임플레이 입력을 막거나 다른 전환 중이면 아무것도 하지 않는다.
    /// 실내(<see cref="InteriorRoom"/>) 안에 있으면 비·눈을 끈다 — 저장을 불러와 실내에서 시작해도 맞는다.
    /// 소리 쪽(바깥 소리 먹먹하게)은 <see cref="ShelterAudio"/>가 같은 판단으로 한다. 문 여닫는 소리는 <see cref="DoorSounds"/>.
    /// </summary>
    [RequireComponent(typeof(PlayerMover))]
    [DisallowMultipleComponent]
    public sealed class DoorInteractor : MonoBehaviour
    {
        [Header("연출")]
        [Tooltip("검게 덮이는 시간(초). 카메라 줌인도 이 시간 동안 한다")]
        [SerializeField, Min(0.05f)] private float fadeSeconds = 0.45f;
        [Tooltip("검은 화면을 유지하는 시간(초)")]
        [SerializeField, Min(0f)] private float holdSeconds = 0.15f;
        [Tooltip("줌인이 끝났을 때 카메라와 문 사이 거리(m)")]
        [SerializeField, Min(0.5f)] private float zoomEndDistance = 4f;

        [Header("참조 (비우면 자동)")]
        [SerializeField] private UIRouter uiRouter;
        [SerializeField] private DoorPrompt prompt;
        [SerializeField] private Weather.WeatherVisuals weather;

        // 씬에 저장된 InputAction 은 바인딩 문제가 생기기 쉬워 코드에서 만든다.
        private InputAction interact;
        private DoorPortal target;
        private NpcTalker talker;
        private bool traveling;
        private DoorLantern litLantern;
        private DoorSounds sounds;

        /// <summary>안내(문 또는 NPC)가 떠 있는 동안 true. 같은 E를 쓰는 카메라 회전이 이때 쉰다.</summary>
        public static bool ClaimsInteractKey { get; private set; }

        private bool Blocked => traveling || GameplayInput.IsBlocked(uiRouter);

        /// <summary>지금 E로 드나들 수 있는 문. 없거나 막혀 있으면 null.</summary>
        public DoorPortal Target => target;

        /// <summary>지금 E로 말을 걸 수 있는 NPC(가까운 문이 없을 때만). 없으면 null.</summary>
        public NpcTalker Talker => talker;

        private void Awake()
        {
            interact = new InputAction("Interact", InputActionType.Button);
            interact.AddBinding("<Keyboard>/e");
            interact.AddBinding("<Gamepad>/buttonWest");
            if (uiRouter == null) uiRouter = FindAnyObjectByType<UIRouter>();
            if (prompt == null) prompt = FindAnyObjectByType<DoorPrompt>();
            if (weather == null) weather = FindAnyObjectByType<Weather.WeatherVisuals>();
            // 실내 소리(바깥 소리 먹먹하게). 씬 로드 중(Awake)에 붙이면 Wwise 부트스트랩이 Start에서 초기화한다.
            if (!TryGetComponent<ShelterAudio>(out _)) gameObject.AddComponent<ShelterAudio>();
            if (!TryGetComponent(out sounds)) sounds = gameObject.AddComponent<DoorSounds>();
        }

        private void OnEnable() => interact.Enable();

        private void OnDisable()
        {
            interact.Disable();
            SetTarget(null);
        }

        private void OnDestroy() => interact.Dispose();

        private void Update()
        {
            UpdateRoom();

            // 문이 먼저다. 문 앞이 아닐 때만 NPC에게 말을 건다.
            var door = Blocked ? null : DoorPortal.FindNearest(transform.position);
            var npc = Blocked || door != null ? null : NpcTalker.FindNearest(transform.position);
            SetTarget(door, npc);
            if (interact.WasPressedThisFrame() && !TryUseDoor()) TryTalk();
        }

        /// <summary>안내가 떠 있는 NPC에게 말을 건다. 없거나 막혀 있으면 false.</summary>
        public bool TryTalk()
        {
            if (talker == null || Blocked) return false;
            var npc = talker;
            SetTarget(null);
            return npc.Talk(transform);
        }

        /// <summary>안내가 떠 있는 문으로 드나든다. 문이 없거나 막혀 있으면 false.</summary>
        public bool TryUseDoor()
        {
            if (target == null || Blocked) return false;
            TravelAsync(target).Forget();
            return true;
        }

        private void SetTarget(DoorPortal door, NpcTalker npc = null)
        {
            target = door;
            talker = door != null ? null : npc;
            ClaimsInteractKey = door != null || talker != null;
            SetLantern(door != null ? door.Lantern : null);
            if (prompt == null) return;
            if (door != null) prompt.Show(door.Prompt);
            else if (talker != null) prompt.Show(talker.Prompt);
            else prompt.Hide();
        }

        /// <summary>있는 방만 보이게 하고, 실내면 비·눈을 끈다.</summary>
        private void UpdateRoom()
        {
            var room = InteriorRoom.Find(transform.position);
            InteriorRoom.ShowOnly(room);
            if (weather != null) weather.Sheltered = room != null;
        }

        /// <summary>불을 켤 문 랜턴을 바꾼다. 이전 랜턴은 끈다.</summary>
        private void SetLantern(DoorLantern lantern)
        {
            if (litLantern == lantern) return;
            if (litLantern != null) litLantern.Lit = false;
            litLantern = lantern;
            if (litLantern != null) litLantern.Lit = true;
        }

        private async UniTaskVoid TravelAsync(DoorPortal door)
        {
            traveling = true;
            SetTarget(null);
            if (sounds != null) sounds.PlayOpen();

            var cam = Camera.main;
            var follow = cam != null ? cam.GetComponent<QuarterViewCamera>() : null;
            Vector3 startPos = default, endPos = default;
            Quaternion startRot = default, endRot = default;
            if (cam != null)
            {
                var t = cam.transform;
                startPos = t.position;
                startRot = t.rotation;
                var focus = door.FocusPoint;
                endPos = focus + (startPos - focus).normalized * zoomEndDistance;
                endRot = Quaternion.LookRotation(focus - endPos, Vector3.up);
                if (follow != null) follow.enabled = false; // 줌인하는 동안 따라가기를 멈춘다
            }

            var destination = door.Destination;
            try
            {
                await SceneTransition.CoverAsync(
                    whileCovered: () => Arrive(destination, follow),
                    fadingOut: k =>
                    {
                        if (cam == null) return;
                        cam.transform.SetPositionAndRotation(Vector3.Lerp(startPos, endPos, k), Quaternion.Slerp(startRot, endRot, k));
                    },
                    fadeSeconds: fadeSeconds,
                    holdSeconds: holdSeconds);
            }
            finally
            {
                // 이미 전환 중이라 덮이지 않았거나 중간에 끊겨도 카메라는 돌려놓는다.
                if (follow != null && !follow.enabled)
                {
                    follow.enabled = true;
                    follow.Snap();
                }
                if (this != null) traveling = false;
            }
        }

        private void Arrive(DoorPortal destination, QuarterViewCamera follow)
        {
            if (destination == null) return;
            GameSaveController.Teleport(transform, destination.ArrivalPosition, destination.ArrivalRotation);
            Physics.SyncTransforms();
            UpdateRoom();
            // 검은 화면 동안, 반대편 문 앞에 선 뒤 닫는다.
            if (sounds != null) sounds.PlayClose();

            if (follow != null)
            {
                follow.enabled = true;
                follow.Snap();
            }
            // 카메라가 새 자리로 옮긴 뒤 컷어웨이 벽을 바로 맞춰, 화면이 걷힐 때 벽이 내려가는 모습이 보이지 않게 한다.
            InteriorWall.SnapAll();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ClaimsInteractKey = false;
    }
}
