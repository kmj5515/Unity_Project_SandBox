using System.Collections.Generic;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 실내 공간 하나. 박스(이 오브젝트 기준 로컬) 안이면 지붕 아래로 본다 — 비·눈을 끄는 데 쓴다.
    /// 문으로 들어왔든 저장을 불러왔든 위치만으로 판단하므로 상태가 어긋나지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InteriorRoom : MonoBehaviour
    {
        private static readonly List<InteriorRoom> active = new();

        [SerializeField] private Bounds bounds = new(new Vector3(0f, 1.5f, 0f), new Vector3(10f, 4f, 8f));

        public Bounds LocalBounds
        {
            get => bounds;
            set => bounds = value;
        }

        public static bool Contains(Vector3 worldPosition)
        {
            foreach (var room in active)
                if (room.bounds.Contains(room.transform.InverseTransformPoint(worldPosition))) return true;
            return false;
        }

        private void OnEnable() => active.Add(this);
        private void OnDisable() => active.Remove(this);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 1f, 0.6f, 0.5f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
