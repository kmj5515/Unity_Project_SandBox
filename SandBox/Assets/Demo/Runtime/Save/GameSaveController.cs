using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weather;

namespace Demo
{
    /// <summary>
    /// 게임 씬의 저장·불러오기 담당.
    ///   시작: GameSession에 불러올 저장이 있으면 플레이어 위치·방향(Awake), 옷차림(PlayerOutfit.Start 전), 날씨(Start)를 되돌린다.
    ///   진행: 플레이 시간을 세고(일시 정지 중 제외), autosaveMinutes마다 자동 저장 칸에 저장한다.
    ///   끝: 게임을 끄거나 타이틀로 나갈 때 자동 저장한다.
    ///   같이 하기: 호스트만 저장한다. 참가자는 저장하지 않는다(<see cref="NetSession.CanSaveWorld"/>).
    /// 씬에 직접 두지 않아도 된다. 플레이어(PlayerMover)가 있는 씬이 열리면 없을 때 자동으로 만든다.
    /// </summary>
    [DefaultExecutionOrder(-900)] // PlayerSpawner(-1000)가 스폰에 세운 뒤, 카메라가 위치를 읽기 전
    [DisallowMultipleComponent]
    public sealed class GameSaveController : MonoBehaviour
    {
        [Tooltip("자동 저장 간격(플레이 시간, 분). 0이면 주기 저장을 하지 않는다(종료·타이틀로 갈 때는 저장).")]
        [SerializeField, Min(0f)] private float autosaveMinutes = 5f;

        private PlayerMover player;
        private QuarterViewCamera followCamera;
        private WeatherDirector weather;
        private PlayerOutfit outfit;
        private SaveData pending;
        private SaveStore store;
        private float sinceAutosave;
        private bool quitting;

        /// <summary>지금 게임 씬의 컨트롤러. 게임 씬이 아니면 null.</summary>
        public static GameSaveController Current { get; private set; }

        /// <summary>저장을 시도했을 때(슬롯, 성공 여부, 자동 저장 여부). 화면 알림용.</summary>
        public event Action<string, bool, bool> Saved;

        public SaveStore Store
        {
            get => store ??= SaveStore.Default;
            set => store = value;
        }

        private void Awake()
        {
            Current = this;
            player = FindAnyObjectByType<PlayerMover>();
            followCamera = FindAnyObjectByType<QuarterViewCamera>();
            weather = FindAnyObjectByType<WeatherDirector>();
            outfit = FindAnyObjectByType<PlayerOutfit>();

            pending = GameSession.TakePending();
            if (pending == null) return;

            if (pending.HasPlayer && player != null)
            {
                Teleport(player.transform, pending.PlayerPosition, Quaternion.Euler(0f, pending.PlayerYaw, 0f));
                // 카메라가 먼저 깨어나 스폰 자리로 맞췄을 수 있으므로 다시 맞춘다.
                if (followCamera != null) followCamera.Snap();
            }
            if (outfit != null && !string.IsNullOrEmpty(pending.OutfitJson)) outfit.StartPresetJson = pending.OutfitJson;
        }

        private void Start()
        {
            // 날씨 상태는 WeatherDirector.Awake에서 생기므로 여기서 되돌린다.
            if (pending != null && pending.HasWeather && weather != null && weather.State != null)
                weather.State.Restore(pending.Weather);
            pending = null;
        }

        private void Update()
        {
            float dt = Time.deltaTime; // 일시 정지(timeScale 0) 중에는 0
            GameSession.PlaySeconds += dt;

            if (autosaveMinutes <= 0f) return;
            sinceAutosave += dt;
            if (sinceAutosave >= autosaveMinutes * 60f) Autosave();
        }

        private void OnApplicationQuit()
        {
            quitting = true;
            Autosave();
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        public bool Autosave()
        {
            sinceAutosave = 0f;
            return Save(SaveStore.AutoSlot, auto: true);
        }

        public bool SaveTo(string slot) => Save(slot, auto: false);

        /// <summary>지금 상태를 저장 데이터로 뜬다.</summary>
        public SaveData Capture()
        {
            var data = new SaveData
            {
                PlaySeconds = GameSession.PlaySeconds,
                Scene = gameObject.scene.name,
            };
            data.StampNow();

            if (player != null)
            {
                data.HasPlayer = true;
                data.PlayerPosition = player.transform.position;
                data.PlayerYaw = player.transform.eulerAngles.y;
            }
            if (weather != null && weather.State != null)
            {
                data.HasWeather = true;
                data.Weather = weather.State.Capture();
            }
            if (outfit != null) data.OutfitJson = outfit.CurrentPresetJson;
            return data;
        }

        private bool Save(string slot, bool auto)
        {
            // 같이 하기의 참가자는 남의 세계를 자기 저장 칸에 덮어쓰지 않는다(자동 저장·종료 저장 포함).
            if (!NetSession.CanSaveWorld) return false;
            bool ok = Store.TrySave(slot, Capture());
            if (ok && auto) Debug.Log($"[Save] 자동 저장 ({SaveFormat.PlayTime(GameSession.PlaySeconds)})");
            if (!quitting) Saved?.Invoke(slot, ok, auto);
            return ok;
        }

        /// <summary>CharacterController·Rigidbody가 있어도 순간이동이 덮어쓰이지 않게 옮긴다.</summary>
        public static void Teleport(Transform target, Vector3 position, Quaternion rotation)
        {
            var controller = target.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false;

            target.SetPositionAndRotation(position, rotation);
            if (target.TryGetComponent<Rigidbody>(out var body))
            {
                body.position = position;
                body.rotation = rotation;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }

            if (wasEnabled) controller.enabled = true;
        }

        // ───── 씬에 없으면 자동으로 둔다 ─────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Current = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // sceneLoaded는 새 씬 오브젝트의 Awake 뒤, Start 전에 온다. 그래서 여기서 만들어도 옷차림·날씨 적용 순서가 맞는다.
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindAnyObjectByType<GameSaveController>() != null) return;
            var mover = FindAnyObjectByType<PlayerMover>();
            if (mover == null || mover.gameObject.scene != scene) return;
            var go = new GameObject("GameSave");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<GameSaveController>();
        }
    }
}
