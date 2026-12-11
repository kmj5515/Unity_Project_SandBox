using System.Collections.Generic;
using Audio;
using UnityEngine;

namespace Demo.Net
{
    /// <summary>
    /// 게임 씬의 소리 서비스를 늦게 생긴 오브젝트(다른 사람의 아바타 발소리)에 이어 준다.
    /// 소리 서비스는 씬의 WwiseAudioBootstrap이 Start에서 씬의 IAudioClient에게만 넘겨준다. 다른 사람의 아바타는 그 뒤에 생기고,
    /// Demo.Net은 Wwise 어셈블리(KMJ_WWISE일 때만 있다)를 참조하지 않는다. 그래서 이 컴포넌트를 씬이 열릴 때(Start 전) 씬에 두어
    /// 부트스트랩에게서 서비스를 받아 두고, 나중에 <see cref="Connect"/>로 들어온 클라이언트에게 넘긴다.
    /// 부트스트랩이 없는 씬에서는 서비스가 오지 않아 연결을 미뤄 둔 채 끝난다(소리 없이 동작).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopAudioRelay : MonoBehaviour, IAudioClient
    {
        private static CoopAudioRelay current;

        private readonly List<IAudioClient> waiting = new();
        private IAudioService service;
        private SoundBankManager banks;

        /// <summary>서비스를 받았는지(테스트·진단용).</summary>
        public static bool HasService => current != null && current.service != null;

        public void Initialize(IAudioService audioService, SoundBankManager bankManager)
        {
            service = audioService;
            banks = bankManager;
            if (service == null) return;
            foreach (var client in waiting)
            {
                if (client is Object o && o == null) continue; // 기다리는 동안 지워졌다
                client.Initialize(service, banks);
            }
            waiting.Clear();
        }

        /// <summary>서비스가 있으면 바로, 아직이면 받는 대로 client를 초기화한다. 게임 씬이 아니면 아무것도 하지 않는다.</summary>
        public static void Connect(IAudioClient client)
        {
            if (client == null || current == null) return;
            if (current.service != null) client.Initialize(current.service, current.banks);
            else if (!current.waiting.Contains(client)) current.waiting.Add(client);
        }

        private void Awake() => current = this;

        private void OnDestroy()
        {
            if (current == this) current = null;
            waiting.Clear();
            service = null;
            banks = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => current = null;
    }
}
