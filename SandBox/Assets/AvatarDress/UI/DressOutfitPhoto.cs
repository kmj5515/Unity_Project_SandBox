using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress.UI
{
    /// <summary>
    /// "내 코디" 카드에 넣을 입은 모습 사진을 실행 중에 찍는다. 추천 코디 사진(에디터에서 찍음)과 같은 각도·투명 배경.
    /// 아바타만 잠시 빈 레이어로 옮겨 임시 카메라로 한 번 그리므로 배경·UI 는 찍히지 않는다. 씬 조명은 그대로 받는다.
    /// </summary>
    internal static class DressOutfitPhoto
    {
        public const int Width = 192;
        public const int Height = 256;
        private const float Yaw = 20f;
        private const float Pitch = 8f;
        private const float Padding = 0.06f;

        /// <summary>PNG 바이트. 그릴 것이 없으면 null.</summary>
        public static byte[] Capture(Transform avatar, int layer)
        {
            if (avatar == null) return null;

            var renderers = avatar.GetComponentsInChildren<Renderer>();
            var bounds = new Bounds();
            bool any = false;
            foreach (var r in renderers)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (any) bounds.Encapsulate(r.bounds);
                else bounds = r.bounds;
                any = true;
            }
            if (!any) return null;

            // 아바타 정면에서 Yaw 만큼 돌려 살짝 내려다본다(아바타가 +Z 를 볼 때 Euler(Pitch, 180 + Yaw, 0)).
            var facing = avatar.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < 1e-4f) facing = Vector3.forward;
            var rotation = Quaternion.AngleAxis(Yaw, Vector3.up) * Quaternion.LookRotation(-facing.normalized) * Quaternion.Euler(Pitch, 0f, 0f);

            // 바운드 모서리를 카메라 축으로 옮겨 화면에 들어갈 크기를 잰다.
            var toView = Quaternion.Inverse(rotation);
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = toView * corner;
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            var extent = max - min;
            var center = rotation * ((min + max) * 0.5f);

            var layers = new List<(GameObject go, int layer)>();
            foreach (var t in avatar.GetComponentsInChildren<Transform>(true))
            {
                layers.Add((t.gameObject, t.gameObject.layer));
                t.gameObject.layer = layer;
            }

            var cameraGo = new GameObject("OutfitPhotoCamera");
            var lightGo = new GameObject("OutfitPhotoLight");
            var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
            var previousActive = RenderTexture.active;
            Texture2D texture = null;
            try
            {
                var camera = cameraGo.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << layer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.allowHDR = false;
                camera.allowMSAA = true;
                camera.orthographic = true;
                float aspect = (float)Width / Height;
                camera.orthographicSize = Mathf.Max(extent.y, extent.x / aspect, 0.01f) * 0.5f / (1f - 2f * Padding);
                const float margin = 1f;
                float back = extent.z * 0.5f + margin;
                cameraGo.transform.SetPositionAndRotation(center - rotation * Vector3.forward * back, rotation);
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = extent.z + margin * 2f;
                camera.targetTexture = rt;

                // 밤이나 실내에서도 옷이 보이게 사진에만 닿는 보조광.
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 0.6f;
                light.cullingMask = 1 << layer;
                light.shadows = LightShadows.None;
                lightGo.transform.rotation = rotation * Quaternion.Euler(25f, -30f, 0f);

                camera.Render();
                RenderTexture.active = rt;
                texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                var pixels = texture.GetPixels32();
                Unpremultiply(pixels);
                texture.SetPixels32(pixels);
                texture.Apply();
                return texture.EncodeToPNG();
            }
            finally
            {
                foreach (var (go, l) in layers)
                {
                    if (go != null) go.layer = l;
                }
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(cameraGo);
                Object.Destroy(lightGo);
                if (texture != null) Object.Destroy(texture);
            }
        }

        /// <summary>투명 배경에 안티에일리어싱하면 가장자리가 검게 섞인다. 알파로 나눠 되돌린다.</summary>
        private static void Unpremultiply(Color32[] pixels)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                if (p.a == 0 || p.a == 255) continue;
                float k = 255f / p.a;
                pixels[i] = new Color32(
                    (byte)Mathf.Min(255, p.r * k), (byte)Mathf.Min(255, p.g * k), (byte)Mathf.Min(255, p.b * k), p.a);
            }
        }
    }
}
