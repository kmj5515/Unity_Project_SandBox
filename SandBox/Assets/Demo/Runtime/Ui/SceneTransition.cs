using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UiKit;

namespace Demo
{
    /// <summary>
    /// 씬 전환 페이드. 검게 덮고(아래쪽에 얇은 진행 바) → 씬을 불러오고 → 새 씬의 준비(<see cref="LoadingGate"/>)가 끝나면 걷어 낸다.
    /// 씬을 바꿀 때는 마을 그림 한 장(<see cref="LoadingArt"/>)을 깔고 아래쪽을 어둡게 덮는다. 짧은 CoverAsync는 검은 화면만.
    /// 그림이 있을 때는 진행 바 위 왼쪽에 팁 한 줄(<see cref="LoadingTips"/>)을 띄운다. 크기는 1920x1080 기준으로 맞춘다.
    /// 씬을 바꾸지 않고 덮었다 걷기만 하는 <see cref="CoverAsync"/>(집 문 드나들기 등)도 같은 오버레이를 쓴다.
    /// 시간은 실제 시간(unscaled)이라 일시정지 중에도 돈다. 오버레이는 씬을 넘어 살아 있는 Canvas 하나다.
    /// 전환 중에는 IsBusy가 true이고 다른 전환 요청은 무시한다.
    /// </summary>
    public sealed class SceneTransition : MonoBehaviour
    {
        public const float DefaultFadeSeconds = 0.3f;

        /// <summary>새 씬의 <see cref="LoadingGate"/>를 기다리는 최대 시간(초).</summary>
        public const float MaxReadyWaitSeconds = 8f;

        private static SceneTransition instance;

        private CanvasGroup group;
        private RectTransform bar;
        private RawImage art;
        private AspectRatioFitter artFit;
        private GameObject artShade;
        private GameObject tipRoot;
        private Text tipText;

        // uGUI Text용 OS 한글 글꼴. Play를 끌 때 지워지지 않게 DontSave로 만들어 다시 쓴다.
        private const string TipFontName = "[Demo OS] LoadingTip";
        private static Font tipFont;
        private static Sprite pillSprite;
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
            runner.RunLoadAsync(sceneName, beforeLoad, Mathf.Max(0f, fadeSeconds)).Forget();
            return true;
        }

        /// <summary>
        /// 씬을 바꾸지 않고 화면만 덮었다 걷는다. 진행 바는 감춘다.
        /// fadingOut은 덮는 동안 매 프레임 진행도(0→1)로 부른다 — 카메라 줌인처럼 페이드에 맞춰 움직일 것을 여기서 한다.
        /// whileCovered는 완전히 덮인 뒤 한 번 부른다. 다 걷힌 뒤 true로 끝난다. 이미 전환 중이면 바로 false.
        /// </summary>
        public static UniTask<bool> CoverAsync(Action whileCovered, Action<float> fadingOut = null,
            float fadeSeconds = DefaultFadeSeconds, float holdSeconds = 0.1f)
        {
            if (IsBusy) return UniTask.FromResult(false);
            var runner = Instance;
            runner.busy = true;
            return runner.RunCoverAsync(whileCovered, fadingOut, Mathf.Max(0f, fadeSeconds), Mathf.Max(0f, holdSeconds));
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

        private async UniTaskVoid RunLoadAsync(string sceneName, Action beforeLoad, float fade)
        {
            var token = destroyCancellationToken;
            try
            {
                group.blocksRaycasts = true;
                SetProgress(0f);
                ShowArt(LoadingArt.Next(), LoadingTips.Next());
                await FadeAsync(0f, 1f, fade, null, token);

                Invoke(beforeLoad);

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
                        await UniTask.Yield(PlayerLoopTiming.Update, token);
                    }
                }
                SetProgress(1f);
                await UniTask.NextFrame(token); // 새 씬의 첫 프레임(Start)이 지난 뒤 걷어 낸다

                // 옷 입히기 등 새 씬이 붙잡은 준비가 끝날 때까지 덮어 둔다. 너무 오래 걸리면 포기하고 걷는다.
                float waited = 0f;
                while (LoadingGate.IsHeld && waited < MaxReadyWaitSeconds)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, token);
                    waited += Time.unscaledDeltaTime;
                }
                if (LoadingGate.IsHeld)
                {
                    Debug.LogWarning($"[SceneTransition] 새 씬 준비가 {MaxReadyWaitSeconds}초 안에 끝나지 않아 화면을 걷습니다(남은 {LoadingGate.Count}개).");
                    LoadingGate.Clear();
                }

                await FadeAsync(1f, 0f, fade, null, token);
            }
            catch (OperationCanceledException)
            {
                // 앱 종료로 오버레이가 사라졌다.
            }
            finally
            {
                Finish();
            }
        }

        private async UniTask<bool> RunCoverAsync(Action whileCovered, Action<float> fadingOut, float fade, float hold)
        {
            var token = destroyCancellationToken;
            try
            {
                group.blocksRaycasts = true;
                bar.gameObject.SetActive(false);
                ShowArt(null);
                await FadeAsync(0f, 1f, fade, fadingOut, token);

                Invoke(whileCovered);

                await UniTask.NextFrame(token); // 옮긴 자리에서 카메라·조명이 한 프레임 자리 잡은 뒤 걷어 낸다
                if (hold > 0f) await UniTask.Delay(TimeSpan.FromSeconds(hold), DelayType.Realtime, cancellationToken: token);

                await FadeAsync(1f, 0f, fade, null, token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            finally
            {
                if (bar != null) bar.gameObject.SetActive(true);
                Finish();
            }
        }

        private void Finish()
        {
            if (group != null)
            {
                group.alpha = 0f;
                group.blocksRaycasts = false;
            }
            busy = false;
        }

        private static void Invoke(Action action)
        {
            try
            {
                action?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private async UniTask FadeAsync(float from, float to, float seconds, Action<float> progress, CancellationToken token)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                group.alpha = Mathf.Lerp(from, to, k);
                progress?.Invoke(k);
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }
            group.alpha = to;
            progress?.Invoke(1f);
        }

        private void ShowArt(Texture2D texture, string tip = null)
        {
            if (art == null) return;
            bool on = texture != null;
            art.texture = texture;
            art.gameObject.SetActive(on);
            artShade.SetActive(on);
            if (on) artFit.aspectRatio = (float)texture.width / Mathf.Max(1, texture.height);

            bool showTip = on && !string.IsNullOrEmpty(tip) && tipText != null;
            if (tipRoot != null) tipRoot.SetActive(showTip);
            if (showTip) tipText.text = tip;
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
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var cover = Child("Cover", Vector2.zero, Vector2.one);
            cover.gameObject.AddComponent<Image>().color = new Color32(8, 9, 13, 255);

            // 화면을 꽉 채우는 그림(비율 유지, 넘치는 쪽은 잘린다)
            var artRect = Child("Art", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            art = artRect.gameObject.AddComponent<RawImage>();
            art.raycastTarget = false;
            artFit = artRect.gameObject.AddComponent<AspectRatioFitter>();
            artFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            artFit.aspectRatio = 16f / 9f;

            // 아래쪽 40%를 어둡게(진행 바가 잘 보이게)
            var shade = Child("Shade", Vector2.zero, new Vector2(1f, 0.4f));
            var shadeImage = shade.gameObject.AddComponent<RawImage>();
            shadeImage.texture = BottomShade();
            shadeImage.raycastTarget = false;
            artShade = shade.gameObject;
            BuildTip();
            ShowArt(null);

            bar = Child("Progress", new Vector2(0f, 0f), new Vector2(0f, 0f));
            bar.offsetMax = new Vector2(0f, 4f); // 높이 4px
            bar.gameObject.AddComponent<Image>().color = new Color32(110, 190, 255, 200);
        }

        // 진행 바 바로 위 왼쪽: [TIP] 노란 알약 + 팁 문장 한 줄
        private void BuildTip()
        {
            var font = TipFont();
            if (font == null) return; // 한글 글꼴이 없으면 팁을 띄우지 않는다(네모 글자 방지)

            var root = Child("Tip", Vector2.zero, Vector2.zero);
            root.pivot = Vector2.zero;
            root.anchoredPosition = new Vector2(56f, 30f);
            var row = root.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 16f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var fit = root.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var pill = new GameObject("Pill", typeof(RectTransform));
            pill.transform.SetParent(root, false);
            var pillImage = pill.AddComponent<Image>();
            pillImage.sprite = PillSprite();
            pillImage.type = Image.Type.Sliced;
            pillImage.color = UiColors.Warm;
            pillImage.raycastTarget = false;
            var pillRow = pill.AddComponent<HorizontalLayoutGroup>();
            pillRow.padding = new RectOffset(16, 16, 4, 4);
            pillRow.childControlWidth = pillRow.childControlHeight = true;
            pillRow.childForceExpandWidth = pillRow.childForceExpandHeight = false;
            var pillLabel = Label(pill.transform, "TIP", font, 22, UiColors.OnAccent);
            pillLabel.fontStyle = FontStyle.Bold;

            tipText = Label(root, "", font, 27, UiColors.Text);
            var shadow = tipText.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);

            tipRoot = root.gameObject;
            tipRoot.SetActive(false);
        }

        private static Text Label(Transform parent, string text, Font font, int size, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var label = go.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.text = text;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        private static Font TipFont()
        {
            if (tipFont != null) return tipFont;
            foreach (var f in Resources.FindObjectsOfTypeAll<Font>())
                if (f != null && f.name == TipFontName) return tipFont = f;
            tipFont = Font.CreateDynamicFontFromOSFont(OsFonts.DefaultFamilies, 28);
            if (tipFont == null) return null;
            tipFont.name = TipFontName;
            tipFont.hideFlags = HideFlags.DontSave;
            return tipFont;
        }

        // 양 끝이 둥근 알약(9-슬라이스). 반지름 16px 원을 가운데 1px 늘여 쓴다.
        private static Sprite PillSprite()
        {
            if (pillSprite != null) return pillSprite;
            const int size = 33;
            const float r = 16f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(r - d + 0.5f)));
            }
            tex.Apply(false, true);
            pillSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            pillSprite.hideFlags = HideFlags.DontSave;
            return pillSprite;
        }

        // 아래(불투명 0.75)에서 위(투명)로 옅어지는 세로 그라데이션
        private static Texture2D BottomShade()
        {
            const int h = 64;
            var tex = new Texture2D(1, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            for (int y = 0; y < h; y++)
            {
                float t = 1f - y / (h - 1f);
                tex.SetPixel(0, y, new Color(0.03f, 0.035f, 0.05f, 0.75f * t * t));
            }
            tex.Apply(false, true);
            return tex;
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
