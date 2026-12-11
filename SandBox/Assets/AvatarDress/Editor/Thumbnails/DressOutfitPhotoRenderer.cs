using System.Collections.Generic;
using System.Threading;
using AssetLoader;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AvatarDress.Editor
{
    /// <summary>
    /// 코디(프리셋)를 입은 아바타 전신을 투명 배경 세로 사진으로 찍는다(추천 코디 카드용).
    /// 실제 <see cref="DressController"/> 로 입히므로 슬롯 규칙(기본 몸 숨기기)·색·무늬가 게임과 똑같이 나온다.
    /// 에셋은 AssetDatabase 로 바로 읽어 입히기가 한 번에 끝난다.
    /// </summary>
    public static class DressOutfitPhotoRenderer
    {
        public const float Yaw = 20f;
        public const float Pitch = 8f;
        public const float Padding = 0.06f;

        /// <summary>렌더 결과(RGBA32). 실패하면 null. 호출자가 텍스처를 파괴한다.</summary>
        /// <param name="pose">서 있는 자세 클립(선택). 있으면 한 프레임 샘플해 T 자세 대신 그 자세로 찍는다(사람형이면 Animator 필요).</param>
        public static Texture2D Render(GameObject avatarPrefab, DressPreset preset, DressCatalog catalog, SlotRuleSet rules,
            int width, int height, AnimationClip pose = null)
        {
            if (avatarPrefab == null || preset == null || catalog == null) return null;
            var scene = EditorSceneManager.NewPreviewScene();
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            var previousActive = RenderTexture.active;
            bool previousAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                var avatar = Object.Instantiate(avatarPrefab);
                avatar.name = avatarPrefab.name;
                SceneManager.MoveGameObjectToScene(avatar, scene);
                avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                if (!avatar.TryGetComponent<DressController>(out var dress))
                {
                    Debug.LogWarning($"[OutfitPhoto] '{avatarPrefab.name}' 에 DressController 가 없습니다.", avatarPrefab);
                    return null;
                }
                dress.Initialize(new ImmediateProvider(), rules);
                var task = DressPresets.ApplyAsync(preset, catalog, dress);
                if (task.Status != UniTaskStatus.Succeeded)
                {
                    Debug.LogWarning("[OutfitPhoto] 입히기가 한 번에 끝나지 않았습니다(비동기 로드가 섞임). 사진을 건너뜁니다.");
                    return null;
                }
                var result = task.GetAwaiter().GetResult();
                if (result.Failed > 0 || result.MissingItemIds.Count > 0)
                    Debug.LogWarning($"[OutfitPhoto] 일부 아이템을 입히지 못했습니다(실패 {result.Failed}, 없음 {string.Join(", ", result.MissingItemIds)}).");

                if (pose != null)
                {
                    var animator = avatar.GetComponentInChildren<Animator>();
                    pose.SampleAnimation(animator != null ? animator.gameObject : avatar, pose.length * 0.5f);
                    // 루트 모션이 섞인 클립이면 자리가 밀릴 수 있어 되돌린다.
                    avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                }

                var rotation = Quaternion.Euler(Pitch, 180f + Yaw, 0f);
                if (!DressThumbnailRenderer.TryGetViewBounds(new[] { avatar }, rotation, out var min, out var max)) return null;

                var camera = CreateCamera(scene, rotation, min, max, (float)width / height);
                DressThumbnailRenderer.CreateLight(scene, "Key", Quaternion.Euler(35f, 180f + Yaw - 40f, 0f), 1.1f, Color.white);
                DressThumbnailRenderer.CreateLight(scene, "Fill", Quaternion.Euler(10f, 180f + Yaw + 60f, 0f), 0.6f, new Color(0.9f, 0.93f, 1f));
                DressThumbnailRenderer.CreateLight(scene, "Rim", Quaternion.Euler(20f, Yaw, 0f), 0.5f, Color.white);
                camera.targetTexture = rt;

                var pixels = Capture(camera, rt, width, height);
                // 방금 만든 머티리얼은 첫 렌더에서 빠지는 일이 있어 한 번 더 찍는다.
                pixels = Capture(camera, rt, width, height);
                if (!DressThumbnailRenderer.HasVisiblePixel(pixels)) return null;

                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.SetPixels32(pixels);
                texture.Apply();
                return texture;
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = previousAsync;
                RenderTexture.active = previousActive;
                rt.Release();
                Object.DestroyImmediate(rt);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static Camera CreateCamera(Scene scene, Quaternion rotation, Vector3 min, Vector3 max, float aspect)
        {
            var go = new GameObject("OutfitPhotoCamera");
            SceneManager.MoveGameObjectToScene(go, scene);
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.scene = scene;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.allowHDR = false;
            camera.allowMSAA = true;

            var extent = max - min;
            var center = (min + max) * 0.5f;
            // 세로 사진: 높이와 (가로/화면비) 중 큰 쪽이 여백을 뺀 화면을 채운다.
            camera.orthographicSize = Mathf.Max(extent.y, extent.x / aspect, 0.01f) * 0.5f / (1f - 2f * Padding);

            const float margin = 1f;
            go.transform.SetPositionAndRotation(rotation * new Vector3(center.x, center.y, min.z - margin), rotation);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = extent.z + margin * 2f;
            return camera;
        }

        private static Color32[] Capture(Camera camera, RenderTexture rt, int width, int height)
        {
            camera.Render();
            RenderTexture.active = rt;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                var pixels = texture.GetPixels32();
                DressThumbnailRenderer.Unpremultiply(pixels);
                return pixels;
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        /// <summary>Addressables 키(GUID)를 AssetDatabase 로 바로 읽는 에디터 전용 공급자. 로드가 즉시 끝난다.</summary>
        private sealed class ImmediateProvider : IAssetProvider
        {
            public UniTask<IAssetHandle<T>> LoadAsync<T>(object key, int priority = 0, CancellationToken ct = default) where T : Object
            {
                var path = AssetDatabase.GUIDToAssetPath(key?.ToString() ?? "");
                var asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset == null) return UniTask.FromException<IAssetHandle<T>>(new KeyNotFoundException($"에셋을 찾지 못했습니다: {key}"));
                return UniTask.FromResult<IAssetHandle<T>>(new Handle<T>(asset));
            }

            private sealed class Handle<T> : IAssetHandle<T> where T : Object
            {
                public Handle(T asset) => Asset = asset;
                public T Asset { get; }
                public bool IsDisposed { get; private set; }
                public void Dispose() => IsDisposed = true;
            }
        }
    }
}
