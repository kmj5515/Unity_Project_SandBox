using System;
using System.Collections.Generic;
using Audio;
using Audio.Validation;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 문 여닫는 소리. <see cref="DoorInteractor"/>가 출발할 때 <see cref="PlayOpen"/>, 반대편 문 앞에 옮긴 뒤 <see cref="PlayClose"/>를 부른다.
    /// 소리는 플레이어 위치에서 낸다. 발소리처럼 2D이고, 같은 오브젝트의 존 리버브(Aux Send)를 받는다.
    /// 뱅크는 발소리와 같은 Player다. 뱅크가 로딩 중이면 그 소리는 건너뛰고, 없으면 로그 한 줄 뒤 조용히 꺼진다.
    /// <see cref="DoorInteractor"/>가 없으면 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DoorSounds : MonoBehaviour, IAudioClient
    {
        public const string DefaultBank = "Player";
        public const string DefaultOpenEvent = "Play_Door_Open";
        public const string DefaultCloseEvent = "Play_Door_Close";

        [SerializeField] private string bank = DefaultBank;
        [SerializeField] private string openEvent = DefaultOpenEvent;
        [SerializeField] private string closeEvent = DefaultCloseEvent;

        private IAudioService audioService;
        private ISoundBankHandle handle;
        private bool silenced;

        /// <summary>뱅크를 못 올려 소리를 끈 상태.</summary>
        public bool IsSilenced => silenced;

        public void Initialize(IAudioService service, SoundBankManager bankManager)
        {
            audioService = service;
            silenced = false;
            handle?.Dispose();
            handle = null;
            if (service == null || bankManager == null || string.IsNullOrEmpty(bank)) return;
            try
            {
                handle = bankManager.Acquire(bank);
            }
            catch (Exception e)
            {
                silenced = true;
                Debug.Log($"[DoorSounds] '{bank}' 뱅크가 없어 문 소리를 끕니다. {e.Message}", this);
            }
        }

        /// <summary>문 여는 소리. 냈으면 true.</summary>
        public bool PlayOpen() => Post(openEvent);

        /// <summary>문 닫는 소리. 냈으면 true.</summary>
        public bool PlayClose() => Post(closeEvent);

        private bool Post(string eventName)
        {
            if (audioService == null || silenced || string.IsNullOrEmpty(eventName)) return false;
            if (handle != null && !handle.IsReady) return false; // 뱅크 로딩 중
            audioService.PostEvent(eventName, gameObject);
            return true;
        }

        /// <summary>이름 검사용(뱅크, 이벤트 2).</summary>
        public IEnumerable<AudioNameReference> AudioNames(string source)
        {
            if (!string.IsNullOrEmpty(bank)) yield return new AudioNameReference(AudioNameKind.Bank, bank, source);
            if (!string.IsNullOrEmpty(openEvent)) yield return new AudioNameReference(AudioNameKind.Event, openEvent, source);
            if (!string.IsNullOrEmpty(closeEvent)) yield return new AudioNameReference(AudioNameKind.Event, closeEvent, source);
        }

        private void OnDestroy()
        {
            handle?.Dispose();
            handle = null;
        }
    }
}
