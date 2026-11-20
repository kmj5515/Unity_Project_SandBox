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
    }

    /// <summary>
    /// 씬 카메라를 잠시 빌려 아바타를 비춘다. Begin 때 카메라 위치와 아바타 회전을 저장하고 End 때 되돌린다.
    /// 드래그 = 아바타 Y축 회전, 줌 = 카메라 거리. 아바타는 화면 오른쪽(AvatarViewportX)에 오도록 카메라를 옆으로 민다.
    /// </summary>
    internal sealed class DressPreviewRig
    {
        private readonly DressPreviewSettings settings;
        private Camera camera;
        private Transform avatar;

        private Vector3 savedCamPos;
        private Quaternion savedCamRot;
        private Quaternion savedAvatarRot;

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
            active = true;
            Apply(snap: true);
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
            avatar.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * savedAvatarRot;

            float tanHalf = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float fullDist = height * 0.6f / Mathf.Max(0.01f, tanHalf);
            float dist = fullDist * zoom;

            var pivot = avatar.position + Vector3.up * (height * 0.5f + settings.FocusLift * (1f - zoom) * height);
            var rot = Quaternion.LookRotation(forward) * Quaternion.Euler(settings.Pitch, 0f, 0f);
            var right = rot * Vector3.right;
            var look = rot * Vector3.forward;

            // 아바타를 화면 가로 vx 위치에 두려면 카메라를 오른쪽 반대로(-right) 민다.
            float lateral = (settings.AvatarViewportX - 0.5f) * 2f * dist * tanHalf * camera.aspect;
            var targetPos = pivot - look * dist - right * lateral;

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
