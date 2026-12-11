using System;
using UnityEngine;

namespace AvatarDress.UI
{
    /// <summary>커스터마이징 화면의 미리보기 카메라 설정.</summary>
    [Serializable]
    public sealed class DressPreviewSettings
    {
        [Tooltip("드래그 1픽셀당 회전 각도")]
        public float RotateSpeed = 0.4f;

        [Tooltip("아바타가 화면 가로 어디에 서는지(0=왼쪽, 1=오른쪽). 왼쪽 패널을 피해 오른쪽에 둔다")]
        [Range(0.5f, 0.9f)] public float AvatarViewportX = 0.72f;

        [Tooltip("카메라가 내려다보는 각도")]
        [Range(-10f, 30f)] public float Pitch = 6f;

        [Tooltip("최대 확대(1 = 전신, 작을수록 가까이)")]
        [Range(0.2f, 1f)] public float MinZoom = 0.4f;

        [Tooltip("확대할수록 시점을 얼굴 쪽으로 올리는 정도(키 대비)")]
        [Range(0f, 0.5f)] public float FocusLift = 0.25f;

        [Tooltip("카메라가 목표 위치로 따라가는 빠르기")]
        public float Smoothing = 12f;

        [Tooltip("열 때 카메라 자리가 벽 등에 막혔는지 볼 레이어. 막혔으면 트인 쪽으로 아바타를 돌려 세운다. Nothing = 검사 안 함")]
        public LayerMask ObstacleLayers = Physics.DefaultRaycastLayers;

        [Tooltip("카메라 자리 검사에 쓰는 구의 반지름 (m)")]
        [Min(0f)] public float ObstacleRadius = 0.3f;
    }

    /// <summary>
    /// 씬 카메라를 잠시 빌려 아바타를 비춘다. Begin 때 카메라 위치와 아바타 회전을 저장하고 End 때 되돌린다.
    /// 드래그 = 아바타 Y축 회전, 줌 = 카메라 거리. 아바타는 화면 오른쪽(AvatarViewportX)에 오도록 카메라를 옆으로 민다.
    /// 아바타 정면 쪽 카메라 자리가 벽에 막혔으면 트인 쪽으로 아바타를 돌려 세우고 그쪽에서 비춘다.
    /// </summary>
    internal sealed class DressPreviewRig
    {
        private readonly DressPreviewSettings settings;
        private Camera camera;
        private Transform avatar;

        private Vector3 savedCamPos;
        private Quaternion savedCamRot;
        private Quaternion savedAvatarRot;
        private Quaternion baseAvatarRot; // 드래그 회전의 기준. 막힌 쪽을 피해 돌려 세웠으면 saved 와 다르다

        private Vector3 forward; // 카메라 → 아바타 방향(수평)
        private float height;
        private float yaw;
        private float zoom = 1f;
        private bool active;

        public DressPreviewRig(DressPreviewSettings settings) => this.settings = settings ?? new DressPreviewSettings();

        public bool IsActive => active;

        public void Begin(Camera cam, Transform target)
        {
            if (active) End();
            if (cam == null || target == null) return;
            camera = cam;
            avatar = target;
            savedCamPos = cam.transform.position;
            savedCamRot = cam.transform.rotation;
            savedAvatarRot = target.rotation;

            // 아바타 정면을 바라보도록: 카메라는 아바타 앞쪽에 서서 -forward 를 본다.
            var f = -target.forward;
            f.y = 0f;
            forward = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.back;
            height = MeasureHeight(target);
            yaw = 0f;
            zoom = 1f;
            baseAvatarRot = savedAvatarRot;
            FaceOpenSide();
            active = true;
            Apply(snap: true);
        }

        // 정면부터 좌우로 번갈아 넓혀 가며 본다. 정면이 트였으면 그대로 둔다.
        private static readonly float[] CandidateAngles = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };

        /// <summary>
        /// 카메라가 설 자리가 벽·건물에 막혔으면 트인 방향을 골라 그쪽에서 비추고, 아바타도 그쪽을 보게 돌린다.
        /// 모두 막혔으면 가장 덜 막힌 쪽. 아바타가 서 있는 콜라이더(캐릭터 컨트롤러 등)는 시작점이 안에 있어 걸리지 않는다.
        /// </summary>
        private void FaceOpenSide()
        {
            if (settings.ObstacleLayers.value == 0) return;
            var front = forward;
            float bestFree = -1f, bestAngle = 0f;
            foreach (float angle in CandidateAngles)
            {
                var dir = Quaternion.AngleAxis(angle, Vector3.up) * front;
                Pose(dir, 1f, out var pivot, out var camPos, out _);
                var toCam = camPos - pivot;
                float need = toCam.magnitude;
                if (need < 1e-3f) return;
                float free = Physics.SphereCast(pivot, settings.ObstacleRadius, toCam / need, out var hit, need,
                    settings.ObstacleLayers, QueryTriggerInteraction.Ignore) ? hit.distance : need;
                if (free >= need)
                {
                    bestAngle = angle;
                    break;
                }
                if (free > bestFree)
                {
                    bestFree = free;
                    bestAngle = angle;
                }
            }
            var turn = Quaternion.AngleAxis(bestAngle, Vector3.up);
            forward = turn * front;
            baseAvatarRot = turn * savedAvatarRot;
        }

        public void End()
        {
            if (!active) return;
            active = false;
            if (camera != null) camera.transform.SetPositionAndRotation(savedCamPos, savedCamRot);
            if (avatar != null) avatar.rotation = savedAvatarRot;
            camera = null;
            avatar = null;
        }

        /// <summary>입은 옷이 바뀌면 키(모자 포함)를 다시 재서 구도를 맞춘다. 카메라는 Smoothing 대로 옮겨 간다.</summary>
        public void Refit()
        {
            if (!active || avatar == null) return;
            height = MeasureHeight(avatar);
        }

        public void Rotate(float deltaPixels)
        {
            if (!active) return;
            yaw -= deltaPixels * settings.RotateSpeed;
        }

        /// <summary>amount > 0 이면 확대(가까이).</summary>
        public void Zoom(float amount)
        {
            if (!active) return;
            zoom = Mathf.Clamp(zoom * (1f - amount), settings.MinZoom, 1f);
        }

        public void Tick(float deltaTime)
        {
            if (!active) return;
            if (camera == null || avatar == null)
            {
                active = false;
                return;
            }
            Apply(snap: false, deltaTime);
        }

        private void Apply(bool snap, float deltaTime = 0f)
        {
            avatar.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * baseAvatarRot;
            Pose(forward, zoom, out _, out var targetPos, out var rot);

            if (snap)
            {
                camera.transform.SetPositionAndRotation(targetPos, rot);
                return;
            }
            float t = 1f - Mathf.Exp(-settings.Smoothing * deltaTime);
            camera.transform.SetPositionAndRotation(
                Vector3.Lerp(camera.transform.position, targetPos, t),
                Quaternion.Slerp(camera.transform.rotation, rot, t));
        }

        /// <summary>dir(카메라 → 아바타, 수평) 쪽에서 비출 때의 시점 중심·카메라 위치·회전.</summary>
        private void Pose(Vector3 dir, float zoomValue, out Vector3 pivot, out Vector3 position, out Quaternion rotation)
        {
            float tanHalf = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float fullDist = height * 0.6f / Mathf.Max(0.01f, tanHalf);
            float dist = fullDist * zoomValue;

            pivot = avatar.position + Vector3.up * (height * 0.5f + settings.FocusLift * (1f - zoomValue) * height);
            rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(settings.Pitch, 0f, 0f);
            var right = rotation * Vector3.right;
            var look = rotation * Vector3.forward;

            // 아바타를 화면 가로 vx 위치에 두려면 카메라를 오른쪽 반대로(-right) 민다.
            float lateral = (settings.AvatarViewportX - 0.5f) * 2f * dist * tanHalf * camera.aspect;
            position = pivot - look * dist - right * lateral;
        }

        private static float MeasureHeight(Transform target)
        {
            float top = float.NegativeInfinity;
            foreach (var r in target.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                top = Mathf.Max(top, r.bounds.max.y);
            }
            float h = float.IsInfinity(top) ? 1f : top - target.position.y;
            return Mathf.Max(0.3f, h);
        }
    }
}
