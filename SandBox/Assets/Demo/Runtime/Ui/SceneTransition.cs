using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Demo
{
    /// <summary>
    /// 씬 전환 페이드. 검게 덮고(아래쪽에 얇은 진행 바) → 씬을 불러오고 → 한 프레임 뒤 걷어 낸다.
    /// 시간은 실제 시간(unscaled)이라 일시정지 중에도 돈다. 오버레이는 씬을 넘어 살아 있는 Canvas 하나다.
    /// 전환 중에는 IsBusy가 true이고 다른 전환 요청은 무시한다.
    /// </summary>
    public sealed class SceneTransition : MonoBehaviour
    {
        public const float DefaultFadeSeconds = 0.3f;

        private static SceneTransition instance;

        private CanvasGroup group;
        private RectTransform bar;
        private bool busy;

        public static bool IsBusy => instance != null && instance.busy;

        /// <summary>
        /// 화면을 덮은 뒤 sceneName을 연다. beforeLoad는 화면이 완전히 덮인 다음 씬을 불러오기 직전에 부른다(소리 끄기 등).
        /// 이미 전환 중이면 false.
        /// </summary>
        public static bool Load(string sceneName, Action beforeLoad = null, float fadeSeconds = DefaultFadeSeconds)
        {
            if (string.IsNullOrEmpty(sceneName) || IsBusy) return false;
            var runner = Instance;
            runner.busy = true;
            runner.StartCoroutine(runner.Run(sceneName, beforeLoad, Mathf.Max(0f, fadeSeconds)));
            return true;
        }

        private static SceneTransition Instance
        {
            get
            {
                if (instance != null) return instance;
                var go = new GameObject("SceneTransition");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<SceneTransition>();
                instance.Build();
                return instance;
            }
        }

        private IEnumerator Run(string sceneName, Action beforeLoad, float fade)
        {
            group.blocksRaycasts = true;
            SetProgress(0f);
            yield return Fade(0f, 1f, fade);

            try
            {
                beforeLoad?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            var op = SceneManager.LoadSceneAsync(sceneName);
            if (op == null)
            {
                Debug.LogWarning($"[SceneTransition] 씬 '{sceneName}'을(를) 열 수 없습니다.");
            }
            else
            {
                while (!op.isDone)
                {
                    SetProgress(op.progress / 0.9f);
                    yield return null;
                }
            }
            SetProgress(1f);
            yield return null; // 새 씬의 첫 프레임(Start)이 지난 뒤 걷어 낸다

            yield return Fade(1f, 0f, fade);
            group.blocksRaycasts = false;
            busy = false;
        }

        private IEnumerator Fade(float from, float to, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            group.alpha = to;
        }

        private void SetProgress(float value)
        {
            if (bar != null) bar.anchorMax = new Vector2(Mathf.Clamp01(value), bar.anchorMax.y);
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue; // UI Toolkit 메뉴(정렬 1000)보다 위
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var cover = Child("Cover", Vector2.zero, Vector2.one);
            cover.gameObject.AddComponent<Image>().color = new Color32(8, 9, 13, 255);

            bar = Child("Progress", new Vector2(0f, 0f), new Vector2(0f, 0f));
            bar.offsetMax = new Vector2(0f, 4f); // 높이 4px
            bar.gameObject.AddComponent<Image>().color = new Color32(110, 190, 255, 200);
        }

        private RectTransform Child(string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;
    }
}
