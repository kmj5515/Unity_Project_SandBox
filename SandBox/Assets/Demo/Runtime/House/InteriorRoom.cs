using System.Collections.Generic;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 실내 공간 하나. 박스(이 오브젝트 기준 로컬) 안이면 지붕 아래로 본다 — 비·눈을 끄는 데 쓴다.
    /// 방들은 모두 마을 아래 같은 높이에 있어 한 방에서 다른 방이 보이므로, <see cref="ShowOnly"/>로 플레이어가 있는 방만 그린다.
    /// 문으로 들어왔든 저장을 불러왔든 위치만으로 판단하므로 상태가 어긋나지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InteriorRoom : MonoBehaviour
    {
        private static readonly List<InteriorRoom> active = new();
        private static InteriorRoom shown;
        private static bool applied;

        [SerializeField] private Bounds bounds = new(new Vector3(0f, 1.5f, 0f), new Vector3(10f, 4f, 8f));

        private Renderer[] renderers;
        private Light[] lights;

        public Bounds LocalBounds
        {
            get => bounds;
            set => bounds = value;
        }

        /// <summary>worldPosition 을 품은 방. 없으면 null.</summary>
        public static InteriorRoom Find(Vector3 worldPosition)
        {
            foreach (var room in active)
                if (room.bounds.Contains(room.transform.InverseTransformPoint(worldPosition))) return room;
            return null;
        }

        public static bool Contains(Vector3 worldPosition) => Find(worldPosition) != null;

        /// <summary>room 만 그리고 나머지 방은 렌더러·조명을 끈다. null 이면 모두 끈다(마을에 있을 때). 바뀔 때만 손댄다.</summary>
        public static void ShowOnly(InteriorRoom room)
        {
            if (applied && shown == room) return;
            shown = room;
            applied = true;
            foreach (var r in active) r.SetVisible(r == room);
        }

        private void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            lights = GetComponentsInChildren<Light>(true);
        }

        private void OnEnable()
        {
            active.Add(this);
            if (applied) SetVisible(this == shown);
        }

        private void OnDisable()
        {
            active.Remove(this);
            if (shown == this) shown = null;
        }

        private void SetVisible(bool visible)
        {
            foreach (var r in renderers) if (r != null) r.enabled = visible;
            foreach (var l in lights) if (l != null) l.enabled = visible;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            shown = null;
            applied = false;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 1f, 0.6f, 0.5f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
