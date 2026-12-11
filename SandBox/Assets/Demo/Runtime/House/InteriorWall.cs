using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 천장 없는 실내를 위에서 내려다볼 때 쓰는 컷어웨이 벽. 카메라가 벽 바깥쪽에 있으면 걸레받이 높이로 낮춰
    /// 방 안이 가려지지 않게 한다. 바깥쪽은 부모(벽 오브젝트)의 forward 방향이다.
    /// 이 컴포넌트는 보이는 메시(자식)에 붙인다. 충돌은 부모의 콜라이더가 그대로 맡는다.
    /// 메시는 기본 큐브(중심 피벗)라고 보고, 바닥 높이를 유지한 채 세로 배율만 바꾼다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InteriorWall : MonoBehaviour
    {
        [Tooltip("낮췄을 때 높이 (m)")]
        [SerializeField, Min(0.02f)] private float lowHeight = 0.25f;
        [Tooltip("높이가 바뀌는 빠르기 (m/s)")]
        [SerializeField, Min(0.1f)] private float speed = 12f;

        private static readonly System.Collections.Generic.List<InteriorWall> active = new();

        private float fullHeight;
        private float bottom;
        private float height;

        /// <summary>켜져 있는 벽을 모두 바로 맞춘다. 씬을 뒤지지 않고 등록된 목록만 돈다.</summary>
        public static void SnapAll()
        {
            foreach (var wall in active) wall.SnapNow();
        }

        private void OnEnable() => active.Add(this);
        private void OnDisable() => active.Remove(this);

        private void Awake()
        {
            var s = transform.localScale;
            fullHeight = s.y;
            bottom = transform.localPosition.y - s.y * 0.5f;
            height = fullHeight;
        }

        private void LateUpdate()
        {
            if (!TryGoal(out float goal) || Mathf.Approximately(height, goal)) return;
            Apply(Mathf.MoveTowards(height, goal, speed * Time.unscaledDeltaTime));
        }

        /// <summary>문을 지나 막 들어왔을 때 서서히 내려가는 모습이 보이지 않게 바로 맞춘다.</summary>
        public void SnapNow()
        {
            if (TryGoal(out float goal)) Apply(goal);
        }

        private bool TryGoal(out float goal)
        {
            goal = fullHeight;
            var cam = Camera.main;
            var wall = transform.parent;
            if (cam == null || wall == null) return false;
            bool cameraOutside = Vector3.Dot(cam.transform.position - wall.position, wall.forward) > 0f;
            goal = cameraOutside ? lowHeight : fullHeight;
            return true;
        }

        private void Apply(float h)
        {
            height = h;
            var s = transform.localScale;
            transform.localScale = new Vector3(s.x, h, s.z);
            var p = transform.localPosition;
            transform.localPosition = new Vector3(p.x, bottom + h * 0.5f, p.z);
        }
    }
}
