using System;
using System.Collections.Generic;
using Audio;
using Audio.Validation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Demo
{
    public enum UiSound
    {
        Move,
        Confirm,
        Back,
    }

    /// <summary>
    /// 메뉴 효과음(이동·확인·돌아가기). Wwise UI 뱅크를 잡고 있다가 이벤트를 보낸다.
    /// UI 버스는 일시정지 덕킹(SFX·환경음)과 따로라 멈춘 메뉴에서도 들리고, 전체 볼륨만 따른다.
    /// 메뉴(PauseMenu·TitleMenu)가 없으면 스스로 붙이고 Attach로 화면 트리에 연결한다. 오디오 서비스가 없으면 조용히 아무것도 하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiSounds : MonoBehaviour, IAudioClient
    {
        public const string DefaultBank = "UI";

        [SerializeField] private string bank = DefaultBank;
        [SerializeField] private string moveEvent = "Play_UI_Move";
        [SerializeField] private string confirmEvent = "Play_UI_Confirm";
        [SerializeField] private string backEvent = "Play_UI_Back";

        private IAudioService audioService;
        private ISoundBankHandle handle;

        public void Initialize(IAudioService audioService, SoundBankManager bankManager)
        {
            this.audioService = audioService;
            handle?.Dispose();
            handle = null;
            if (bankManager == null || string.IsNullOrEmpty(bank)) return;
            try
            {
                handle = bankManager.Acquire(bank);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[UiSounds] '{bank}' 뱅크를 올리지 못했습니다: {e.Message}", this);
            }
        }

        public void Play(UiSound sound)
        {
            if (audioService == null || (handle != null && !handle.IsReady)) return;
            string name = sound switch
            {
                UiSound.Move => moveEvent,
                UiSound.Confirm => confirmEvent,
                _ => backEvent,
            };
            // 메뉴 소리는 게임 일시정지(SetPaused)와 무관하게 나야 한다. 일시정지 메뉴에서 쓰는 소리다.
            if (!string.IsNullOrEmpty(name)) audioService.PostEventIgnoringPause(name, gameObject);
        }

        /// <summary>화면 트리의 버튼 클릭·결정, 방향 이동, 마우스 올림에 소리를 단다. isActive가 false면(메뉴 닫힘) 울리지 않는다.</summary>
        public void Attach(VisualElement root, Func<bool> isActive = null) => UiSoundHooks.Attach(root, Play, isActive);

        /// <summary>이름 검사용(뱅크, 이벤트).</summary>
        public IEnumerable<AudioNameReference> AudioNames(string source)
        {
            if (!string.IsNullOrEmpty(bank)) yield return new AudioNameReference(AudioNameKind.Bank, bank, source);
            foreach (var e in new[] { moveEvent, confirmEvent, backEvent })
                if (!string.IsNullOrEmpty(e)) yield return new AudioNameReference(AudioNameKind.Event, e, source);
        }

        private void OnDestroy()
        {
            handle?.Dispose();
            handle = null;
        }

        /// <summary>go에 없으면 붙인다. 씬 로드 중(Awake) 붙이면 Wwise 부트스트랩이 Start에서 초기화해 준다.</summary>
        public static UiSounds Ensure(GameObject go) =>
            go.TryGetComponent<UiSounds>(out var sounds) ? sounds : go.AddComponent<UiSounds>();
    }

    /// <summary>
    /// UI Toolkit 트리에 메뉴 효과음을 다는 규칙. 버튼마다 달지 않고 루트에서 한 번에 받는다(나중에 생기는 슬롯 버튼도 포함).
    ///   클릭·결정(Enter, 패드 A): 확인. 단, 클래스 ui-back이 붙은 버튼은 돌아가기
    ///   방향 이동(키보드 화살표, 패드 스틱·십자키)과 버튼에 마우스 올림: 이동
    /// </summary>
    public static class UiSoundHooks
    {
        public const string BackClass = "ui-back";

        public static void Attach(VisualElement root, Action<UiSound> play, Func<bool> isActive = null)
        {
            if (root == null || play == null) return;
            bool Active() => isActive == null || isActive();
            root.RegisterCallback<ClickEvent>(e => { if (Active()) OnPress(e.target, play); });
            root.RegisterCallback<NavigationSubmitEvent>(e => { if (Active()) OnPress(e.target, play); });
            root.RegisterCallback<NavigationMoveEvent>(_ => { if (Active()) play(UiSound.Move); }, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerEnterEvent>(e =>
            {
                if (Active() && e.target is Button button && button.enabledInHierarchy) play(UiSound.Move);
            }, TrickleDown.TrickleDown);
        }

        /// <summary>눌린 대상(또는 그 부모)의 버튼에 맞는 소리. 버튼이 아니면 null.</summary>
        public static UiSound? SoundFor(IEventHandler target)
        {
            for (var element = target as VisualElement; element != null; element = element.parent)
            {
                if (element is not Button button) continue;
                if (!button.enabledInHierarchy) return null;
                return button.ClassListContains(BackClass) ? UiSound.Back : UiSound.Confirm;
            }
            return null;
        }

        private static void OnPress(IEventHandler target, Action<UiSound> play)
        {
            var sound = SoundFor(target);
            if (sound.HasValue) play(sound.Value);
        }
    }
}
