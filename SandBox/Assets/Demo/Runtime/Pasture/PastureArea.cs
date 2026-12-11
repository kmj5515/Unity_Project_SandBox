using System.Collections.Generic;
using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>
    /// 울타리 안 직사각형. 동물(PastureAnimal)은 이 안에서만 돌아다닌다.
    /// 크기는 transform 기준 로컬 XZ(회전은 Y축만 쓴다).
    /// </summary>
    public sealed class PastureArea : MonoBehaviour
    {
        [Tooltip("울타리 안쪽 크기(가로 X, 세로 Z, 미터).")]
        [SerializeField] private Vector2 size = new(14f, 10f);
        [Tooltip("울타리에서 이만큼 떨어져서 다닌다(동물 몸 길이의 절반 정도).")]
        [SerializeField] private float margin = 1.2f;

        private readonly List<PastureAnimal> animals = new();

        public Vector2 Half => size * 0.5f;
        public float Margin => margin;
        public IReadOnlyList<PastureAnimal> Animals => animals;

        public void Configure(Vector2 newSize, float newMargin)
        {
            size = newSize;
            margin = newMargin;
        }

        // 목장 소리(양 울음). 씬을 다시 만들지 않아도 붙는다. Wwise 부트스트랩이 Start에서 초기화한다.
        private void Awake() => PastureSounds.Ensure(gameObject);

        internal void Register(PastureAnimal a) { if (!animals.Contains(a)) animals.Add(a); }
        internal void Unregister(PastureAnimal a) => animals.Remove(a);

        public Vector2 ToLocal(Vector3 world)
        {
            var l = Quaternion.Inverse(Quaternion.Euler(0f, transform.eulerAngles.y, 0f)) * (world - transform.position);
            return new Vector2(l.x, l.z);
        }

        public Vector3 ToWorld(Vector2 local) =>
            transform.position + Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * new Vector3(local.x, 0f, local.y);

        /// <summary>로컬 yaw(도) → 월드 yaw.</summary>
        public float ToWorldYaw(float localYaw) => localYaw + transform.eulerAngles.y;
        public float ToLocalYaw(float worldYaw) => worldYaw - transform.eulerAngles.y;

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 0.9f, 0.4f, 0.8f);
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);
            Gizmos.DrawWireCube(new Vector3(0f, 0.05f, 0f), new Vector3(size.x, 0.1f, size.y));
            Gizmos.color = new Color(0.4f, 0.9f, 0.4f, 0.3f);
            Gizmos.DrawWireCube(new Vector3(0f, 0.05f, 0f), new Vector3(size.x - margin * 2f, 0.1f, size.y - margin * 2f));
        }
    }
}
