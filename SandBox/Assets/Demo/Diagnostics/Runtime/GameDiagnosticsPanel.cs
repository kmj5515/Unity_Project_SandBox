using System.Collections.Generic;
using System.Runtime.CompilerServices;
using AssetLoader;
using Audio;
using PerfHud;
using UIStack;
using UnityEngine;
using UnityEngine.UIElements;

namespace Demo.Diagnostics
{
    /// <summary>
    /// 에셋 로더·오디오·UI 스택의 내부 상태를 실시간으로 보여 주는 성능 HUD(F9)의 "게임" 탭.
    /// 예전 F3 오버레이를 HUD 패널로 옮긴 것이다. 화면 위치·켜고 끄기·갱신 주기는 HUD가 정한다.
    ///
    /// 설계상 정한 것:
    ///  - UI 스택 바깥에 둔다(HUD가 별도 UIDocument로 가장 위에 그린다). 관찰 도구가 관찰 대상의 규칙
    ///    (위 레이어가 아래를 가림, 입력 포커스)을 따르면 정작 메뉴가 열린 순간의 스택을 볼 수 없다.
    ///  - 시스템에 이벤트를 새로 뚫지 않는다. 각 시스템의 읽기 전용 스냅샷(GetEntries·카운터)을 HUD 갱신마다 읽고,
    ///    바뀐 점은 <see cref="DiagnosticsTracker"/>가 직전 스냅샷과 비교해 찾는다. 의존은 패널 → 시스템 한 방향뿐이다.
    ///  - 탭이 안 보여도 관찰은 계속한다. 탭을 열었을 때 타임라인에 그동안의 일이 남아 있게.
    ///  - 개발 빌드·에디터에서만 동작한다. 릴리스 빌드에서는 시작하자마자 스스로 없어진다.
    /// </summary>
    public sealed class GameDiagnosticsPanel : MonoBehaviour, IAudioClient, IPerfHudPanel
    {
        private const int LogCapacity = 12;

        private readonly DiagnosticsTracker tracker = new(new DiagnosticsLog(LogCapacity));
        private readonly List<AssetEntryInfo> assetEntries = new();
        private readonly List<BankEntryInfo> bankEntries = new();
        private readonly List<UIViewSnapshot> viewEntries = new();

        private DiagnosticsPanelView view;

        // 찾아 둔 관찰 대상. 씬에서 사라지면 Unity null이 되어 다시 찾는다.
        private SoundBankManager banks;
        private PlayerOutfit outfit;
        private AudioZoneListener zoneListener;
        private UIRouter router;
        private PauseMenu pauseMenu;

        public DiagnosticsTracker Tracker => tracker;

        public string Title => "게임";

        /// <summary>부트스트랩이 Start에서 씬의 IAudioClient에게 넘겨준다. Audio.Wwise를 참조하지 않으려고 이 경로로 받는다.</summary>
        public void Initialize(IAudioService audioService, SoundBankManager bankManager) => banks = bankManager;

        private void Awake()
        {
            if (!Debug.isDebugBuild) Destroy(this);
        }

        private void OnEnable() => PerfHudPanels.Register(this);

        private void OnDisable()
        {
            PerfHudPanels.Unregister(this);
            view = null;
        }

        /// <summary>HUD가 탭을 처음 열 때(HUD가 다시 만들어지면 다시) 부른다.</summary>
        public void Build(VisualElement root) => view = new DiagnosticsPanelView(root, LogCapacity);

        /// <summary>HUD 갱신마다 부른다. 관찰은 늘 하고, 그리기는 탭이 보일 때만.</summary>
        public void Refresh(float now, bool visible)
        {
            var provider = ObserveAssets(now);
            ObserveAudio(now, out var zones);
            ObserveUI(now);

            if (view == null || !visible) return;
            ShowAssets(provider);
            ShowAudio(zones);
            ShowUI();
            view.ShowLog(tracker.Log, now);
        }

        // ───────────── 관찰 ─────────────

        private AddressablesAssetProvider ObserveAssets(float now)
        {
            if (!outfit) outfit = FindAnyObjectByType<PlayerOutfit>();
            var provider = outfit ? outfit.Provider as AddressablesAssetProvider : null;
            if (provider == null) return null;

            provider.GetEntries(assetEntries);
            tracker.ObserveAssets(assetEntries, provider.ReleaseDelaySeconds, now);
            return provider;
        }

        private void ObserveAudio(float now, out ZoneTracker zones)
        {
            if (banks != null)
            {
                banks.GetEntries(bankEntries);
                tracker.ObserveBanks(bankEntries, banks.UnloadDelaySeconds, now);
            }

            if (!zoneListener) zoneListener = FindAnyObjectByType<AudioZoneListener>();
            zones = zoneListener ? zoneListener.Tracker : null; // 리스너가 꺼질 때마다 새로 만들어지므로 매번 읽는다
            if (zones != null)
                tracker.ObserveZones(NameOf(zones.ActiveAmbienceZone), NameOf(zones.ActiveReverbZone), now);
        }

        private void ObserveUI(float now)
        {
            if (!router) router = FindAnyObjectByType<UIRouter>();
            if (!router) return;

            viewEntries.Clear();
            var layout = router.Layout;
            var focused = layout.Focused;
            foreach (var layer in layout.Layers)
                foreach (var v in layer.Views)
                    viewEntries.Add(new UIViewSnapshot(IdOf(v), layer.Name, NameOf(v), ReferenceEquals(v, focused)));

            tracker.ObserveUI(viewEntries, router.InputConfig.ToString(), GamePause.IsPaused, now);
        }

        // ───────────── 표시 ─────────────

        private void ShowAssets(AddressablesAssetProvider provider)
        {
            var column = view.Assets;
            column.BeginRows();
            if (provider == null)
            {
                column.SetSummary("로더 없음 (PlayerOutfit이 아직 시작하지 않음)");
                column.EndRows();
                return;
            }

            column.SetSummary(
                $"항목 {provider.LoadedEntryCount} · 대기 {provider.QueuedCount} · 로드 중 {provider.ActiveLoadCount}\n" +
                $"실제 로드 {provider.TotalLoadCount} · 실제 해제 {provider.TotalReleaseCount} · 해제 유예 {provider.ReleaseDelaySeconds:0}초");

            foreach (var e in assetEntries)
            {
                string info = e.State switch
                {
                    AssetEntryState.Queued => "대기",
                    AssetEntryState.Loading => "로드 중",
                    _ when e.RefCount > 0 => $"사용 {e.RefCount}",
                    _ => $"해제까지 {e.ReleaseIn:0}초",
                };
                var color = e.State == AssetEntryState.Loaded && e.RefCount == 0 ? DiagnosticsPanelView.UIColor : DiagnosticsPanelView.AssetColor;
                float bar = e.ReleaseIn >= 0f && provider.ReleaseDelaySeconds > 0f ? e.ReleaseIn / provider.ReleaseDelaySeconds : -1f;
                column.AddRow(DiagnosticsTracker.KeyOf(e), info, color, bar);
            }
            column.EndRows();
        }

        private void ShowAudio(ZoneTracker zones)
        {
            var column = view.Audio;
            if (!pauseMenu) pauseMenu = FindAnyObjectByType<PauseMenu>();

            var text = new System.Text.StringBuilder();
            if (banks != null)
                text.Append($"뱅크 {banks.LoadedCount} · 실제 로드 {banks.TotalLoadCount} · 실제 언로드 {banks.TotalUnloadCount} · 언로드 유예 {banks.UnloadDelaySeconds:0}초\n");
            else
                text.Append("뱅크 관리자 없음 (부트스트랩 연결 전)\n");

            if (zones != null)
            {
                text.Append($"앰비언스 존 {NameOf(zones.ActiveAmbienceZone) ?? "없음"}{(zones.IsAmbiencePending ? " (뱅크 대기)" : "")}");
                text.Append($" · 리버브 존 {NameOf(zones.ActiveReverbZone) ?? "없음"}\n");
            }

            if (pauseMenu)
            {
                var volume = pauseMenu.Volume;
                text.Append("볼륨");
                foreach (var channel in VolumeSettings.Channels) text.Append($" {channel} {volume.Get(channel)}");
                text.Append('\n');
            }
            text.Append(GamePause.IsPaused ? "게임 소리 일시정지 중" : "게임 소리 재생 중");
            column.SetSummary(text.ToString());

            column.BeginRows();
            foreach (var e in bankEntries)
            {
                string info = !e.IsReady ? "올라오는 중" : e.RefCount > 0 ? $"사용 {e.RefCount}" : $"언로드까지 {e.UnloadIn:0}초";
                var color = e.RefCount == 0 ? DiagnosticsPanelView.UIColor : DiagnosticsPanelView.AudioColor;
                float bar = e.UnloadIn >= 0f && banks.UnloadDelaySeconds > 0f ? e.UnloadIn / banks.UnloadDelaySeconds : -1f;
                column.AddRow(e.BankName, info, color, bar);
            }
            column.EndRows();
        }

        private void ShowUI()
        {
            var column = view.UI;
            column.BeginRows();
            if (!router)
            {
                column.SetSummary("UI 라우터 없음");
                column.EndRows();
                return;
            }

            var layout = router.Layout;
            column.SetSummary(
                $"입력 {router.InputConfig} · 게임 입력 {(router.GameplayInputAllowed ? "허용" : "막힘")} · 일시정지 {(router.PausesGame ? "요청됨" : "없음")}\n" +
                $"생성 {router.TotalInstantiateCount} · 풀 재사용 {router.TotalPoolReuseCount} · 풀 대기 {router.PooledCount} · 처리 안 된 뒤로가기 {router.UnhandledBackCount}");

            // 위 레이어부터 그린다. 화면에 겹쳐 보이는 순서와 같게.
            var focused = layout.Focused;
            for (int i = layout.Layers.Count - 1; i >= 0; i--)
            {
                var layer = layout.Layers[i];
                column.AddRow($"[{layer.Name}]", layer.Count == 0 ? "비어 있음" : $"{layer.Count}개", DimText);
                for (int j = layer.Views.Count - 1; j >= 0; j--)
                {
                    var v = layer.Views[j];
                    bool isFocused = ReferenceEquals(v, focused);
                    bool shown = v is not ActivatableViewBase b || b.IsVisible;
                    string info = isFocused ? "포커스" : shown ? "보임" : "가려짐";
                    var color = isFocused ? DiagnosticsPanelView.UIColor : shown ? Color.white : DimText;
                    column.AddRow($"{(isFocused ? "▶ " : "   ")}{NameOf(v)}", info, color);
                }
            }
            column.EndRows();
        }

        private static readonly Color DimText = new(0.55f, 0.58f, 0.63f);

        private static string NameOf(IAudioZone zone) => zone switch
        {
            null => null,
            Component c when c => c.gameObject.name,
            _ => zone.Profile ? zone.Profile.name : "(이름 없음)",
        };

        private static string NameOf(IActivatableView v) => v is Component c && c ? c.gameObject.name : v.GetType().Name;

        private static int IdOf(IActivatableView v) => v is Object o && o ? o.GetInstanceID() : RuntimeHelpers.GetHashCode(v);
    }
}
