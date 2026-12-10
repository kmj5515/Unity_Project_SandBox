using System.Collections.Generic;
using System.Text;
using AssetLoader;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AvatarDress.Demo
{
    /// <summary>
    /// 에셋 로더 상태 오버레이(F1). 아이템을 바꿀 때 이전 아이템이 참조 0 → 유예 카운트다운 → 해제되는지,
    /// 유예 중에 다시 입으면 새 로드 없이 되살아나는지 눈으로 확인하는 용도. 데모 전용 IMGUI.
    /// 개발용 도구라서 에디터와 Development Build에서만 동작한다. 시연용 정식 빌드에서 쓰려면 Allow In Release Build를 켠다.
    /// </summary>
    public sealed class LoaderStatsOverlay : MonoBehaviour
    {
        [Tooltip("정식(비 Development) 빌드에서도 F1 오버레이를 쓸지")]
        [SerializeField] private bool allowInReleaseBuild;
        [Tooltip("시작할 때 켜 둘지")]
        [SerializeField] private bool visible;

        private AddressablesAssetProvider provider;
        private readonly List<AssetEntryInfo> entries = new();
        private readonly StringBuilder text = new();
        private GUIStyle style;
        private float nextRefresh;

        public void Bind(AddressablesAssetProvider target) => provider = target;

        private void Awake()
        {
            if (!allowInReleaseBuild && !Debug.isDebugBuild) enabled = false;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame) visible = !visible;
        }

        private void OnGUI()
        {
            if (!visible || provider == null) return;

            // 매 프레임 문자열을 만들지 않도록 0.2초마다 갱신.
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.2f;
                Rebuild();
            }

            style ??= new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 15,
                richText = true,
                wordWrap = false,
                padding = new RectOffset(10, 10, 8, 8),
            };
            style.normal.textColor = Color.white;

            float scale = Screen.height / 1080f;
            var size = style.CalcSize(new GUIContent(text.ToString()));
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Mathf.Max(420f, size.x);
            GUI.Box(new Rect(Screen.width / scale - w - 24f, 110f, w, size.y), text.ToString(), style);
            GUI.matrix = matrix;
        }

        private void Rebuild()
        {
            provider.GetEntries(entries);
            entries.Sort((a, b) => string.CompareOrdinal(a.Key?.ToString(), b.Key?.ToString()));

            text.Clear();
            text.Append("<b>에셋 로더</b>  (F1 닫기)\n");
            text.Append($"항목 {entries.Count} · 대기 {provider.QueuedCount} · 로드 중 {provider.ActiveLoadCount}\n");
            text.Append($"누적 로드 {provider.TotalLoadCount} · 누적 해제 {provider.TotalReleaseCount} · 유예 {provider.ReleaseDelaySeconds:0}초\n");

            foreach (var e in entries)
            {
                text.Append('\n');
                text.Append(e.Key).Append(" <color=#8890a8>").Append(e.Type?.Name).Append("</color>  ");
                switch (e.State)
                {
                    case AssetEntryState.Queued: text.Append("<color=#a0a4b4>대기</color>"); break;
                    case AssetEntryState.Loading: text.Append("<color=#ffc448>로드 중</color>"); break;
                    default:
                        if (e.RefCount > 0) text.Append("<color=#7ee08a>사용 ").Append(e.RefCount).Append("</color>");
                        else text.Append($"<color=#ff8a6a>해제까지 {e.ReleaseIn:0}초</color>");
                        break;
                }
            }
        }
    }
}
