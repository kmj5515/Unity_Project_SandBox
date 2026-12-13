using System;
using System.Collections.Generic;
using Audio;
using Audio.Validation;
using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>
    /// 대사가 한 글자씩 나올 때 언제 소리를 낼지 정한다. 사운드 엔진을 모르는 순수 로직이라 테스트로 확인한다.
    ///   새로 나온 글자 중에 소리 낼 글자(글자·숫자)가 있어야 한다. 공백·문장부호만 나왔으면 조용하다.
    ///   마지막 소리 뒤 minInterval초가 지나야 다시 낸다(글자가 빨리 나와도 다다닥 겹치지 않게).
    /// </summary>
    public sealed class VoiceBlipPacer
    {
        private float lastBlip = float.NegativeInfinity;

        public VoiceBlipPacer(float minInterval) => MinInterval = Mathf.Max(0f, minInterval);

        public float MinInterval { get; }

        /// <summary>text의 [from, to) 글자가 now(초)에 새로 나왔다. 소리를 낼 차례면 true.</summary>
        public bool OnReveal(string text, int from, int to, float now)
        {
            if (string.IsNullOrEmpty(text) || to <= from) return false;
            if (now - lastBlip < MinInterval) return false;
            from = Mathf.Max(0, from);
            to = Mathf.Min(text.Length, to);
            for (int i = from; i < to; i++)
            {
                if (!IsVoiced(text[i])) continue;
                lastBlip = now;
                return true;
            }
            return false;
        }

        /// <summary>새 줄이 시작될 때. 바로 첫 글자에서 소리가 나게 한다.</summary>
        public void Reset() => lastBlip = float.NegativeInfinity;

        public static bool IsVoiced(char c) => char.IsLetterOrDigit(c);
    }

    /// <summary>
    /// NPC 대사 소리. <see cref="NpcDialogueView"/>가 글자가 새로 나올 때마다 <see cref="OnReveal"/>를 부른다.
    /// 말하는 사람의 목소리 높이(<see cref="NpcTalker.VoiceSemitones"/>)를 RTPC로 보낸 뒤 짧은 소리를 낸다.
    /// 게임이 멈춰 있으면(일시정지 메뉴) 내지 않는다. 뱅크는 메뉴 소리와 같은 UI다.
    /// 뱅크가 로딩 중이면 건너뛰고, 없으면 로그 한 줄 뒤 조용히 꺼진다. <see cref="NpcDialogueView"/>가 없으면 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcVoice : MonoBehaviour, IAudioClient
    {
        public const string DefaultBank = "UI";
        public const string DefaultEvent = "Play_Npc_Voice";
        public const string DefaultPitchRtpc = "Voice_Pitch";

        [SerializeField] private string bank = DefaultBank;
        [SerializeField] private string voiceEvent = DefaultEvent;
        [Tooltip("목소리 높이 RTPC(반음, -12~12). 비우면 보내지 않는다.")]
        [SerializeField] private string pitchRtpc = DefaultPitchRtpc;
        [Tooltip("소리 사이 최소 간격(초). 글자가 이보다 빨리 나와도 이 간격으로만 낸다.")]
        [SerializeField, Min(0f)] private float minInterval = 0.075f;

        private IAudioService audioService;
        private ISoundBankHandle handle;
        private bool silenced;
        private VoiceBlipPacer pacer;

        /// <summary>뱅크를 못 올려 소리를 끈 상태.</summary>
        public bool IsSilenced => silenced;
        public VoiceBlipPacer Pacer => pacer ??= new VoiceBlipPacer(minInterval);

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
                Debug.Log($"[NpcVoice] '{bank}' 뱅크가 없어 대사 소리를 끕니다. {e.Message}", this);
            }
        }

        /// <summary>새 줄을 시작한다.</summary>
        public void BeginLine() => Pacer.Reset();

        /// <summary>text의 [from, to) 글자가 새로 나왔다. 소리를 냈으면 true.</summary>
        public bool OnReveal(float semitones, string text, int from, int to, float now)
        {
            if (audioService == null || silenced || string.IsNullOrEmpty(voiceEvent)) return false;
            if (GamePause.IsPaused) return false;
            if (handle != null && !handle.IsReady) return false; // 뱅크 로딩 중
            if (!Pacer.OnReveal(text, from, to, now)) return false;
            if (!string.IsNullOrEmpty(pitchRtpc)) audioService.SetRtpc(pitchRtpc, Mathf.Clamp(semitones, -12f, 12f), gameObject);
            audioService.PostEvent(voiceEvent, gameObject);
            return true;
        }

        /// <summary>이름 검사용(뱅크, 이벤트, RTPC).</summary>
        public IEnumerable<AudioNameReference> AudioNames(string source)
        {
            if (!string.IsNullOrEmpty(bank)) yield return new AudioNameReference(AudioNameKind.Bank, bank, source);
            if (!string.IsNullOrEmpty(voiceEvent)) yield return new AudioNameReference(AudioNameKind.Event, voiceEvent, source);
            if (!string.IsNullOrEmpty(pitchRtpc)) yield return new AudioNameReference(AudioNameKind.Rtpc, pitchRtpc, source);
        }

        private void OnDestroy()
        {
            handle?.Dispose();
            handle = null;
        }
    }
}
