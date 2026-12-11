using Audio;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 플레이어가 실내(<see cref="InteriorRoom"/>)에 있으면 Wwise RTPC(기본 Player_Indoor)를 1, 바깥이면 0으로 보낸다.
    /// Wwise가 이 값으로 바깥 소리(앰비언스·비·바람·천둥)를 벽 너머처럼 작고 먹먹하게 하고, 발소리 날씨 층(눈·질척임)을 끈다.
    /// 값이 바뀔 때만 보낸다. 전환의 부드러움은 Wwise RTPC Slew(약 0.3초)가 맡는다.
    /// 위치만으로 판단하므로 문으로 들어왔든 저장을 불러와 실내에서 시작했든 같다. <see cref="DoorInteractor"/>가 없으면 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShelterAudio : MonoBehaviour, IAudioClient
    {
        public const string DefaultRtpc = "Player_Indoor";

        [SerializeField] private string indoorRtpc = DefaultRtpc;

        private IAudioService audioService;
        private int sent = -1; // -1: 아직 안 보냄

        public string IndoorRtpc => indoorRtpc;

        /// <summary>마지막으로 보낸 값이 실내였는지.</summary>
        public bool IsIndoor => sent == 1;

        public void Initialize(IAudioService audioService, SoundBankManager bankManager)
        {
            this.audioService = audioService;
            sent = -1;
            Refresh();
        }

        private void LateUpdate() => Refresh(); // 문 이동(순간이동)이 Update에서 끝난 뒤 본다

        private void OnDisable()
        {
            // 플레이어가 사라지면 바깥으로 되돌린다(다음 씬·타이틀에 실내 값이 남지 않게).
            if (audioService != null && sent == 1 && !string.IsNullOrEmpty(indoorRtpc)) audioService.SetRtpc(indoorRtpc, 0f);
            sent = -1;
        }

        private void Refresh()
        {
            if (audioService == null || string.IsNullOrEmpty(indoorRtpc)) return;
            int indoor = InteriorRoom.Contains(transform.position) ? 1 : 0;
            if (indoor == sent) return;
            sent = indoor;
            audioService.SetRtpc(indoorRtpc, indoor);
        }
    }
}
