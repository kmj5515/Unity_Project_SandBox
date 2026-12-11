using System;
using Audio;
using AvatarDress;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Demo.Net
{
    /// <summary>
    /// 같이 하는 동안 이 PC에 열린 게임 씬(내 씬 플레이어가 있는 씬)을 기억한다. 혼자 할 때는 아무것도 하지 않는다.
    /// 게임 씬이 열리면(sceneLoaded: 씬 오브젝트의 Awake 뒤, Start 전) 다음을 준비한다.
    ///   내 씬 플레이어(<see cref="Mover"/>)·옷(<see cref="Outfit"/>)·발소리(<see cref="Footsteps"/>) 참조
    ///   다른 사람 아바타의 본(<see cref="AvatarTemplate"/>): 아직 옷을 입기 전(PlayerOutfit.Start 전)의 모델을 꺼 둔 채 복제하고 게임 컴포넌트를 뗀다
    ///   씬 서비스: 소리 연결(<see cref="CoopAudioRelay"/>), 이름표 화면(<see cref="NameTagOverlay"/>). 씬과 함께 사라진다.
    /// 씬이 닫히면 모두 비우고 <see cref="Changed"/>로 알린다.
    /// </summary>
    public static class CoopScene
    {
        private static Scene scene;
        private static GameObject services;

        /// <summary>내 씬 플레이어. 게임 씬이 아니면 null.</summary>
        public static PlayerMover Mover { get; private set; }

        /// <summary>내 씬 플레이어의 옷(없을 수 있다). 다른 사람 아바타도 같은 설정(카탈로그·슬롯 규칙)으로 입힌다.</summary>
        public static PlayerOutfit Outfit { get; private set; }

        /// <summary>내 씬 플레이어의 발소리(없을 수 있다). 다른 사람 아바타의 발소리 설정을 여기서 베낀다.</summary>
        public static FootstepAudio Footsteps { get; private set; }

        /// <summary>다른 사람 아바타로 복제할 맨몸 모델(꺼져 있다). 입힐 아바타가 없으면 null(캡슐로 대신한다).</summary>
        public static GameObject AvatarTemplate { get; private set; }

        /// <summary>이 PC가 지금 게임 씬에 있는지.</summary>
        public static bool IsActive => Mover != null;

        /// <summary>게임 씬에 들어오거나 나갈 때.</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Reset();
            Changed = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private static void OnSceneLoaded(Scene loaded, LoadSceneMode mode)
        {
            if (!NetSession.IsMultiplayer) return;
            var mover = Object.FindAnyObjectByType<PlayerMover>();
            if (mover == null || mover.gameObject.scene != loaded) return;
            Enter(loaded, mover);
        }

        private static void OnSceneUnloaded(Scene unloaded)
        {
            if (unloaded != scene) return;
            Reset();
            Changed?.Invoke();
        }

        private static void Enter(Scene loaded, PlayerMover mover)
        {
            Reset();
            scene = loaded;
            Mover = mover;
            Outfit = mover.GetComponentInChildren<PlayerOutfit>(true);
            Footsteps = mover.GetComponentInChildren<FootstepAudio>(true);

            services = new GameObject("CoopServices");
            SceneManager.MoveGameObjectToScene(services, loaded);
            services.AddComponent<CoopAudioRelay>(); // 부트스트랩이 Start에서 소리 서비스를 넘겨준다
            NameTagOverlay.Create(services.transform);

            var holder = new GameObject("RemoteAvatarTemplate");
            holder.SetActive(false); // 복제본의 Awake가 돌지 않게 꺼 둔 부모 아래에 둔다
            holder.transform.SetParent(services.transform, false);
            AvatarTemplate = CaptureTemplate(mover, holder.transform);

            Changed?.Invoke();
        }

        private static void Reset()
        {
            scene = default;
            Mover = null;
            Outfit = null;
            Footsteps = null;
            AvatarTemplate = null;
            if (services != null) Object.Destroy(services);
            services = null;
        }

        /// <summary>
        /// 씬 플레이어에서 아바타 모델(DressController가 있는 플레이어 바로 아래 자식)을 복제한다.
        /// 이미 옷을 입기 시작했으면(DressController 초기화됨) 옷 조각이 섞이므로 포기한다.
        /// </summary>
        private static GameObject CaptureTemplate(PlayerMover mover, Transform holder)
        {
            var dress = mover.GetComponentInChildren<DressController>(true);
            if (dress == null || dress.IsInitialized) return null;

            var visual = dress.transform;
            while (visual.parent != null && visual.parent != mover.transform) visual = visual.parent;
            if (visual == mover.transform || visual.parent != mover.transform) return null; // 루트에 붙은 모델은 게임 컴포넌트와 섞여 있다

            var clone = Object.Instantiate(visual.gameObject, holder, false);
            clone.name = visual.name;
            StripGameplay(clone);
            return clone;
        }

        /// <summary>
        /// 다른 사람 아바타에 있으면 안 되는 것(이동·입력·충돌·카메라·소리 클라이언트·저장)을 뗀다.
        /// 의존(RequireComponent) 순서대로: 문 → 이동 → 충돌.
        /// </summary>
        public static void StripGameplay(GameObject root)
        {
            DestroyAll<DoorInteractor>(root);
            DestroyAll<ShelterAudio>(root);
            DestroyAll<PlayerOutfit>(root);
            DestroyAll<PlayerMover>(root);
            DestroyAll<GameSaveController>(root);
            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour is IAudioClient) Object.DestroyImmediate(behaviour); // 발소리 등은 아바타가 따로 붙인다
            DestroyAll<Rigidbody>(root);
            DestroyAll<Collider>(root);
            DestroyAll<AudioListener>(root);
            DestroyAll<Camera>(root);
        }

        private static void DestroyAll<T>(GameObject root) where T : Component
        {
            foreach (var c in root.GetComponentsInChildren<T>(true))
                if (c != null) Object.DestroyImmediate(c);
        }
    }
}
