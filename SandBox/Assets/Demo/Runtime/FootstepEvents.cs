using System;
using Audio;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 걷기·달리기 클립에 박힌 애니메이션 이벤트(OnFootstep, OnLand)를 받는다.
    /// 받는 쪽이 없으면 Unity 가 매 걸음 오류를 찍으므로 Animator 와 같은 오브젝트에 둔다.
    /// 블렌드 중 비중이 낮은 클립의 이벤트는 걸러 한 걸음에 한 번만 알린다.
    /// <see cref="sound"/> 가 있으면 발소리를 재생한다(보통 플레이어 루트의 FootstepAudio). 다른 반응은 <see cref="Footstep"/> 에 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FootstepEvents : MonoBehaviour
    {
        /// <summary>발이 땅에 닿을 때. 인자는 발 위치.</summary>
        public event Action<Vector3> Footstep;
        /// <summary>착지할 때.</summary>
        public event Action<Vector3> Landed;

        [SerializeField] private FootstepAudio sound;

        public FootstepAudio Sound
        {
            get => sound;
            set => sound = value;
        }

        private void OnFootstep(AnimationEvent e)
        {
            if (e.animatorClipInfo.weight <= 0.5f) return;
            if (sound != null) sound.Play(transform.position);
            Footstep?.Invoke(transform.position);
        }

        private void OnLand(AnimationEvent e)
        {
            if (e.animatorClipInfo.weight <= 0.5f) return;
            if (sound != null) sound.Play(transform.position);
            Landed?.Invoke(transform.position);
        }
    }
}
