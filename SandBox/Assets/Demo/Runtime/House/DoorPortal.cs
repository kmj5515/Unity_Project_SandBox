using System.Collections.Generic;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 드나들 수 있는 문 한 짝. 반경 안에 서서 E를 누르면 <see cref="Destination"/> 문의 도착 지점으로 옮겨진다.
    /// 집 바깥 문과 실내 문이 서로를 가리키는 한 쌍으로 쓴다. 판정은 <see cref="DoorInteractor"/>가 한다.
    /// 이 오브젝트의 위치는 문 바로 앞(바닥), 앞쪽(forward)은 문에서 바깥으로 나오는 방향이다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DoorPortal : MonoBehaviour
    {
        private static readonly List<DoorPortal> active = new();

        [Tooltip("E를 누르면 옮겨 갈 반대편 문")]
        [SerializeField] private DoorPortal destination;
        [Tooltip("다른 문에서 이 문으로 올 때 설 자리. 앞쪽이 바라볼 방향. 비우면 문 앞 1.5m")]
        [SerializeField] private Transform arrival;
        [Tooltip("안내 문구 (예: 들어가기, 나가기)")]
        [SerializeField] private string prompt = "들어가기";
        [Tooltip("이 거리(수평, m) 안에 서면 안내가 뜬다")]
        [SerializeField, Min(0.3f)] private float radius = 1.8f;
        [Tooltip("카메라가 줌인할 때 바라볼 높이")]
        [SerializeField, Min(0f)] private float focusHeight = 1.2f;
        [Tooltip("가까이 서면 불이 켜지는 문 옆 랜턴. 비워도 된다")]
        [SerializeField] private DoorLantern lantern;

        public DoorPortal Destination => destination;
        public DoorLantern Lantern => lantern;
        /// <summary>같은 층(높이 차 2.5m 이내)인지. 실내는 같은 x·z 아래층에 있다.</summary>
        public bool SameFloor(Vector3 position) => Mathf.Abs(transform.position.y - position.y) <= 2.5f;
        public string Prompt => prompt;
        public float Radius => radius;
        public Vector3 FocusPoint => transform.position + Vector3.up * focusHeight;

        public Vector3 ArrivalPosition => arrival != null ? arrival.position : transform.position + transform.forward * 1.5f;
        public Quaternion ArrivalRotation => Quaternion.LookRotation(
            Vector3.ProjectOnPlane(arrival != null ? arrival.forward : transform.forward, Vector3.up).normalized, Vector3.up);

        /// <summary>에디터 배치 도구용.</summary>
        public void Configure(DoorPortal destinationDoor, Transform arrivalPoint, string promptText, float range)
        {
            destination = destinationDoor;
            arrival = arrivalPoint;
            prompt = promptText;
            radius = range;
        }

        /// <summary>에디터 배치 도구용.</summary>
        public void SetLantern(DoorLantern doorLantern) => lantern = doorLantern;

        /// <summary>position에서 수평 거리로 반경 안에 있는 가장 가까운 문. 갈 곳이 없는 문은 뺀다. 없으면 null.</summary>
        public static DoorPortal FindNearest(Vector3 position)
        {
            DoorPortal best = null;
            float bestSqr = float.MaxValue;
            foreach (var door in active)
            {
                if (door.destination == null || !door.SameFloor(position)) continue;
                var offset = door.transform.position - position;
                offset.y = 0f;
                float sqr = offset.sqrMagnitude;
                if (sqr > door.radius * door.radius || sqr >= bestSqr) continue;
                best = door;
                bestSqr = sqr;
            }
            return best;
        }

        private void OnEnable() => active.Add(this);
        private void OnDisable() => active.Remove(this);

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, radius);
            Gizmos.DrawLine(FocusPoint, FocusPoint + transform.forward);
            if (destination != null)
            {
                Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.6f);
                Gizmos.DrawLine(transform.position, destination.transform.position);
            }
        }
    }
}
