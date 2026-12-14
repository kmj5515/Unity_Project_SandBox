using System;
using System.Collections.Generic;
using Audio;
using Audio.Validation;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 씬의 배경음악 한 곡. 뱅크(Music)가 올라오면 반복곡 이벤트를 한 번 틀고, 씬을 떠날 때 <see cref="FadeOut"/>으로 줄인다.
    /// 타이틀은 <see cref="TitleMenu"/>가, 게임 씬(마을·CoopTest)은 <see cref="PauseMenu"/>가 Awake에서 <see cref="Ensure"/>로 붙인다.
    /// Wwise 부트스트랩이 Start에서 Initialize한다.
    ///
    /// 일시정지를 따르지 않게(PostEventIgnoringPause) 낸다. 멈춘 동안에도 곡은 이어지고, Wwise에서 Game_Paused가 Music 버스를 -8 dB 낮춘다.
    /// 그래서 일시정지 메뉴에서 음악 볼륨을 바꾸면 바로 들린다. 크기는 설정의 음악 볼륨(RTPC Volume_Music)을 따른다.
    /// 뱅크가 없으면(Wwise에서 생성 전) 로그 한 줄 뒤 조용히 아무것도 하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BackgroundMusic : MonoBehaviour, IAudioClient
    {
        public const string DefaultBank = "Music";
        public const string TitleEvent = "Play_Music_Title";
        public const string VillageEvent = "Play_Music_Village";
        public const int DefaultFadeOutMs = 600;

        [SerializeField] private string bank = DefaultBank;
        [Tooltip("반복곡 이벤트. 비우면 음악을 틀지 않는다.")]
        [SerializeField] private string playEvent = VillageEvent;

        private IAudioService audioService;
        private ISoundBankHandle handle;
        private AudioPlayback playback;
        private bool silenced;
        private bool stopped;

        public string Bank => bank;
        public string PlayEvent => playEvent;
        public bool IsPlaying => playback.IsValid;
        /// <summary>뱅크를 못 올렸거나 재생에 실패해 끈 상태.</summary>
        public bool IsSilenced => silenced;

        public void Initialize(IAudioService service, SoundBankManager bankManager)
        {
            audioService = service;
            silenced = false;
            handle?.Dispose();
            handle = null;
            if (service == null || bankManager == null || string.IsNullOrEmpty(bank) || string.IsNullOrEmpty(playEvent)) return;
            try
            {
                handle = bankManager.Acquire(bank);
            }
            catch (Exception e)
            {
                silenced = true;
                Debug.Log($"[BackgroundMusic] '{bank}' 뱅크가 없어 배경음악을 끕니다. {e.Message}", this);
            }
        }

        private void Update() => TryStart();

        /// <summary>아직 안 틀었고 뱅크가 준비됐으면 튼다. 틀었으면 true.</summary>
        public bool TryStart()
        {
            if (stopped || silenced || playback.IsValid || audioService == null || string.IsNullOrEmpty(playEvent)) return false;
            if (handle != null && !handle.IsReady) return false; // 뱅크 로딩 중
            playback = audioService.PostEventIgnoringPause(playEvent, gameObject);
            if (playback.IsValid) return true;
            silenced = true; // 실패하면 매 프레임 다시 시도하지 않는다
            Debug.Log($"[BackgroundMusic] '{playEvent}'를 틀지 못해 배경음악을 끕니다.", this);
            return false;
        }

        /// <summary>씬을 떠날 때 부른다. 줄여서 끄고, 다시 틀지 않는다.</summary>
        public void FadeOut(int fadeOutMs = DefaultFadeOutMs)
        {
            stopped = true;
            if (playback.IsValid) audioService?.Stop(playback, Mathf.Max(0, fadeOutMs));
            playback = default;
        }

        /// <summary>이름 검사용(뱅크, 이벤트).</summary>
        public IEnumerable<AudioNameReference> AudioNames(string source)
        {
            if (string.IsNullOrEmpty(bank) || string.IsNullOrEmpty(playEvent)) yield break;
            yield return new AudioNameReference(AudioNameKind.Bank, bank, source);
            yield return new AudioNameReference(AudioNameKind.Event, playEvent, source);
        }

        private void OnDestroy()
        {
            if (playback.IsValid) audioService?.Stop(playback);
            playback = default;
            handle?.Dispose();
            handle = null;
        }

        /// <summary>
        /// go에 없으면 붙이고 이벤트를 정한다. 이미 있으면(씬에 직접 배치해 이벤트를 고친 경우) 그대로 둔다.
        /// 씬 로드 중(Awake) 붙이면 Wwise 부트스트랩이 Start에서 초기화해 준다.
        /// </summary>
        public static BackgroundMusic Ensure(GameObject go, string eventName)
        {
            if (go.TryGetComponent<BackgroundMusic>(out var music)) return music;
            music = go.AddComponent<BackgroundMusic>();
            music.playEvent = eventName;
            return music;
        }
    }
}
