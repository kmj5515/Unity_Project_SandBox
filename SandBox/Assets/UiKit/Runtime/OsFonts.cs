using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace UiKit
{
    /// <summary>
    /// 런타임 UI Toolkit 화면의 한글 글꼴. 지정한 폰트 에셋이 없으면 OS 글꼴로 만든 것을 모든 화면이 함께 쓴다.
    ///
    /// OS 글꼴은 FontAsset.CreateFontAsset으로 실행 중에 만든다. 이때 지켜야 할 것:
    /// - 글꼴만이 아니라 재질·글자 이미지(아틀라스)까지 DontSave여야 한다. 글자가 늘면 아틀라스가 새로 생기는데,
    ///   표시가 없으면 Play를 끌 때(또는 씬을 내릴 때) 지워지고, 그 글꼴을 쓰던 화면이 그릴 때
    ///   MeshGenerator.DrawText에서 NullReferenceException이 난다.
    /// - Play를 켤 때마다(도메인 리로드) 새로 만들지 않는다. 메모리에 남은 성한 글꼴을 찾아 다시 쓴다.
    /// - 깨진 글꼴(재질·아틀라스가 없어진 것)은 쓰지 않고 새로 만든다.
    /// </summary>
    public static class OsFonts
    {
        public static readonly string[] DefaultFamilies = { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" };

        // 우리가 만든 글꼴 표시. Unity가 따로 만드는 OS 대체 글꼴과 섞이지 않게 이름으로 구분한다.
        private const string NamePrefix = "[UiKit OS] ";

        private static FontAsset cached;
        private static bool warned;
        private static bool hooked;

        /// <summary>root에 글꼴을 입힌다. font가 있으면 그것을, 없으면 OS 글꼴을 쓴다.</summary>
        public static void Apply(VisualElement root, FontAsset font, string[] families = null)
        {
            if (root == null) return;
            var fa = font != null ? font : Get(families);
            if (fa != null) root.style.unityFontDefinition = FontDefinition.FromSDFFont(fa);
        }

        /// <summary>OS 한글 글꼴(families 중 처음 찾은 것). 없으면 null.</summary>
        public static FontAsset Get(string[] families = null)
        {
            Hook();
            if (IsUsable(cached))
            {
                Protect(cached);
                return cached;
            }
            cached = null;
            families ??= DefaultFamilies;

            foreach (var family in families)
            {
                if (string.IsNullOrEmpty(family)) continue;
                var existing = FindExisting(family);
                if (existing != null)
                {
                    Protect(existing);
                    return cached = existing;
                }
            }
            foreach (var family in families)
            {
                if (string.IsNullOrEmpty(family)) continue;
                var fa = FontAsset.CreateFontAsset(family, "Regular");
                if (fa == null) continue;
                fa.name = NamePrefix + family;
                Protect(fa);
                return cached = fa;
            }
            if (!warned)
            {
                warned = true;
                Debug.LogWarning("[UI] 한글 글꼴을 찾지 못했습니다. 화면 컴포넌트의 Font 칸에 한글 폰트 에셋을 넣어 주세요.");
            }
            return null;
        }

        /// <summary>재질과 글자 이미지가 모두 살아 있는 글꼴인가.</summary>
        public static bool IsUsable(FontAsset fa)
        {
            if (fa == null || fa.material == null) return false;
            // 배열은 미리 늘려 두므로 뒤쪽 빈 칸은 정상이다. 실제로 쓰는 개수만 본다.
            var atlases = fa.atlasTextures;
            int count = fa.atlasTextureCount;
            if (atlases == null || count <= 0 || atlases.Length < count) return false;
            for (int i = 0; i < count; i++)
                if (atlases[i] == null) return false;
            return true;
        }

        /// <summary>글꼴과 재질·글자 이미지에 DontSave를 붙인다(Play 종료·씬 전환 때 지워지지 않게).</summary>
        public static void Protect(FontAsset fa)
        {
            if (fa == null) return;
            fa.hideFlags |= HideFlags.DontSave;
            if (fa.material != null) fa.material.hideFlags |= HideFlags.DontSave;
            var atlases = fa.atlasTextures;
            if (atlases == null) return;
            foreach (var t in atlases)
                if (t != null) t.hideFlags |= HideFlags.DontSave;
        }

        /// <summary>이전 Play(도메인 리로드 전)에 만들어 메모리에 남은 성한 OS 글꼴.</summary>
        private static FontAsset FindExisting(string family)
        {
            foreach (var fa in Resources.FindObjectsOfTypeAll<FontAsset>())
            {
                if (fa.name != NamePrefix + family) continue;
                if (IsUsable(fa)) return fa;
            }
            return null;
        }

        // 글자가 늘어 새로 생긴 아틀라스도 지워지기 전에 표시를 붙인다.
        private static void Hook()
        {
            if (hooked) return;
            hooked = true;
            SceneManager.sceneUnloaded += _ => Protect(cached);
#if UNITY_EDITOR
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) Protect(cached);
            };
#endif
        }
    }
}
