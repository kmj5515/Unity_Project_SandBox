using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AvatarDress.Editor
{
    /// <summary>
    /// 아이템 프리팹 하나를 투명 배경 정사각 썸네일로 찍는다.
    /// 전용 미리보기 씬(카메라·조명 포함)에서 렌더하므로 열린 씬의 조명·오브젝트와 무관하게 늘 같은 결과가 나온다.
    /// </summary>
    public static class DressThumbnailRenderer
    {
        /// <summary>좌우 회전(도). 정면보다 살짝 돌려 신발·모자가 납작해 보이지 않게 한다.</summary>
        public const float Yaw = 20f;
        /// <summary>위에서 내려다보는 각도(도).</summary>
        public const float Pitch = 10f;
        /// <summary>가장자리 여백 비율(한쪽).</summary>
        public const float Padding = 0.1f;

        /// <summary>
        /// 렌더 결과(RGBA32)를 돌려준다. 그릴 메시가 없으면 null. 호출자가 텍스처를 파괴한다.
        /// avatar 를 주면 아이템을 그 아바타에 입힌 뒤 showBaseParts 에 든 기본 파트만 함께 찍는다(얼굴 파트 → 맨 머리 위).
        /// </summary>
        public static Texture2D Render(GameObject prefab, int size, AvatarRig avatar = null, IReadOnlyCollection<SlotDefinition> showBaseParts = null)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            var previousActive = RenderTexture.active;
            // 비동기 셰이더 컴파일이 켜져 있으면 처음 쓰는 셰이더가 준비 전이라 빈 이미지가 나온다.
            bool previousAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                // 프리팹 연결을 끊은 복제본: 부착 메시를 아바타 본으로 옮길 수 있어야 한다.
                var instance = Spawn(prefab, scene);
                // 부착 메시는 입히면서 아바타 쪽으로 옮겨지므로 그 전에 모아 둔다.
                var itemRenderers = instance.GetComponentsInChildren<Renderer>();
                var contextRenderers = new List<Renderer>();
                var roots = new List<GameObject> { instance };
                if (avatar != null)
                {
                    var stage = Spawn(avatar.gameObject, scene);
                    if (!TryDressOn(stage.GetComponent<AvatarRig>(), instance, showBaseParts, prefab)) return null;
                    roots.Add(stage);
                    foreach (var r in stage.GetComponentsInChildren<Renderer>())
                    {
                        if (System.Array.IndexOf(itemRenderers, r) < 0) contextRenderers.Add(r);
                    }
                }

                // 아바타 정면은 +Z. 카메라는 +Z 쪽에서 -Z 방향으로 보고, 거기서 Yaw/Pitch 만큼 돌린다.
                var rotation = Quaternion.Euler(Pitch, 180f + Yaw, 0f);
                if (!TryGetViewBounds(roots, rotation, out var min, out var max))
                {
                    Debug.LogWarning($"[Thumbnail] '{prefab.name}' 에 그릴 메시가 없습니다.", prefab);
                    return null;
                }

                var camera = CreateCamera(scene, rotation, min, max);
                CreateLight(scene, "Key", Quaternion.Euler(35f, 180f + Yaw - 40f, 0f), 1.1f, Color.white);
                CreateLight(scene, "Fill", Quaternion.Euler(10f, 180f + Yaw + 60f, 0f), 0.6f, new Color(0.9f, 0.93f, 1f));
                CreateLight(scene, "Rim", Quaternion.Euler(20f, Yaw, 0f), 0.5f, Color.white);

                camera.targetTexture = rt;

                // 받침대(맨 머리 등)는 따로 찍어 흐리게 깐다. 원본 머리 텍스처에 얼굴이 그려져 있어도 아이템이 묻히지 않게.
                Color32[] context = null;
                if (contextRenderers.Count > 0)
                {
                    SetEnabled(itemRenderers, false);
                    context = Capture(camera, rt, size);
                    SetEnabled(itemRenderers, true);
                    SetEnabled(contextRenderers, false);
                }

                var item = Capture(camera, rt, size);
                // 방금 만든 머티리얼(Dress Lit 등)은 동기 컴파일이어도 첫 렌더에서 빠지는 일이 있어 한 번 더 찍어 본다.
                if (!HasVisiblePixel(item)) item = Capture(camera, rt, size);
                if (!HasVisiblePixel(item))
                {
                    // 빈 결과로 기존 아이콘을 덮어쓰지 않는다.
                    Debug.LogWarning($"[Thumbnail] '{prefab.name}' 렌더 결과가 비어 있습니다. 머티리얼·셰이더를 확인하세요.", prefab);
                    return null;
                }
                if (context != null) CompositeOverFaded(item, context);

                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                texture.SetPixels32(item);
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

        private static GameObject Spawn(GameObject prefab, Scene scene)
        {
            var go = Object.Instantiate(prefab);
            go.name = prefab.name;
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            return go;
        }

        /// <summary>
        /// DressController 와 같은 방식으로 입힌다: 스킨드 메시는 본 재매핑, 부착 메시는 본 아래로 이동.
        /// 기본 파트는 showBaseParts 에 든 것만 남긴다.
        /// </summary>
        private static bool TryDressOn(AvatarRig rig, GameObject item, IReadOnlyCollection<SlotDefinition> showBaseParts, GameObject prefab)
        {
            if (rig == null || rig.SkeletonRoot == null)
            {
                Debug.LogWarning($"[Thumbnail] 받침대 아바타에 AvatarRig(스켈레톤)가 없어 '{prefab.name}' 을 찍지 못했습니다.", prefab);
                return false;
            }
            if (!item.TryGetComponent<DressPiece>(out var piece))
            {
                Debug.LogWarning($"[Thumbnail] '{prefab.name}' 에 DressPiece 가 없어 아바타에 입힐 수 없습니다.", prefab);
                return false;
            }

            var hidden = new List<SlotDefinition>();
            foreach (var part in rig.BaseParts)
            {
                bool show = showBaseParts != null && part.Slot != null && Contains(showBaseParts, part.Slot);
                if (!show) hidden.Add(part.Slot);
            }
            rig.ApplyBaseVisibility(hidden);

            var binder = new SkeletonBinder(rig.SkeletonRoot);
            foreach (var r in piece.Renderers)
            {
                if (r != null) binder.Bind(r);
            }
            foreach (var attachment in piece.Attachments)
            {
                if (attachment == null) continue;
                var bone = string.IsNullOrEmpty(attachment.BoneName) ? null : binder.FindBone(attachment.BoneName);
                if (bone == null)
                {
                    Debug.LogWarning($"[Thumbnail] '{prefab.name}' 의 '{attachment.name}' 을 붙일 본 '{attachment.BoneName}' 이 아바타에 없습니다.", prefab);
                    return false;
                }
                attachment.transform.SetParent(bone, false);
            }
            return true;
        }

        private static bool Contains(IReadOnlyCollection<SlotDefinition> set, SlotDefinition slot)
        {
            foreach (var s in set) if (s == slot) return true;
            return false;
        }

        /// <summary>
        /// 카메라 방향 기준 실제 정점 범위. 에디터의 스킨드 메시 바운드는 부정확해서 BakeMesh 결과로 잰다.
        /// </summary>
        internal static bool TryGetViewBounds(IEnumerable<GameObject> roots, Quaternion rotation, out Vector3 min, out Vector3 max)
        {
            min = Vector3.positiveInfinity;
            max = Vector3.negativeInfinity;
            var toView = Quaternion.Inverse(rotation);
            var vertices = new List<Vector3>();
            bool any = false;

            foreach (var root in roots)
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                Matrix4x4 toWorld = renderer.transform.localToWorldMatrix;
                Mesh baked = null;
                if (renderer is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null) continue;
                    baked = new Mesh();
                    smr.BakeMesh(baked, true);
                    baked.GetVertices(vertices);
                    Object.DestroyImmediate(baked);
                }
                else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    filter.sharedMesh.GetVertices(vertices);
                }
                else continue;

                foreach (var v in vertices)
                {
                    var p = toView * toWorld.MultiplyPoint3x4(v);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                    any = true;
                }
            }
            return any;
        }

        private static Camera CreateCamera(Scene scene, Quaternion rotation, Vector3 min, Vector3 max)
        {
            var go = new GameObject("ThumbnailCamera");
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
            // 정사각 화면에서 긴 변이 (1 - 2*Padding) 를 채우게 한다.
            camera.orthographicSize = Mathf.Max(extent.x, extent.y, 0.01f) * 0.5f / (1f - 2f * Padding);

            const float margin = 1f;
            go.transform.SetPositionAndRotation(rotation * new Vector3(center.x, center.y, min.z - margin), rotation);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = extent.z + margin * 2f;
            return camera;
        }

        internal static void CreateLight(Scene scene, string name, Quaternion rotation, float intensity, Color color)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.rotation = rotation;
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.color = color;
            light.shadows = LightShadows.None;
        }

        private static void SetEnabled(IEnumerable<Renderer> renderers, bool enabled)
        {
            foreach (var r in renderers) r.enabled = enabled;
        }

        /// <summary>한 번 렌더해서 직선 알파(un-premultiplied) 픽셀로 돌려준다.</summary>
        private static Color32[] Capture(Camera camera, RenderTexture rt, int size)
        {
            camera.Render();
            RenderTexture.active = rt;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try
            {
                texture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                var pixels = texture.GetPixels32();
                Unpremultiply(pixels);
                return pixels;
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        /// <summary>투명 배경에 안티에일리어싱하면 가장자리가 검게 섞인다. 알파로 나눠 되돌린다.</summary>
        internal static void Unpremultiply(Color32[] pixels)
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

        internal static bool HasVisiblePixel(Color32[] pixels)
        {
            foreach (var p in pixels) if (p.a > 0) return true;
            return false;
        }

        /// <summary>받침대를 옅은 회색 쪽으로 바랜 뒤 그 위에 아이템을 덮는다(직선 알파 over 연산). 결과는 item 에 쓴다.</summary>
        private static void CompositeOverFaded(Color32[] item, Color32[] context)
        {
            const float fade = 0.65f;
            var paper = new Color(0.88f, 0.88f, 0.9f);
            for (int i = 0; i < item.Length; i++)
            {
                Color top = item[i];
                Color under = context[i];
                under = new Color(
                    Mathf.Lerp(under.r, paper.r, fade), Mathf.Lerp(under.g, paper.g, fade), Mathf.Lerp(under.b, paper.b, fade), under.a);

                float a = top.a + under.a * (1f - top.a);
                if (a <= 0f)
                {
                    item[i] = new Color32(0, 0, 0, 0);
                    continue;
                }
                var rgb = ((Vector4)top * top.a + (Vector4)under * (under.a * (1f - top.a))) / a;
                item[i] = new Color(rgb.x, rgb.y, rgb.z, a);
            }
        }
    }
}
