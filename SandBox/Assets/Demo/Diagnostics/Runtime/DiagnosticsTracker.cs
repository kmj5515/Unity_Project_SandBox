using System.Collections.Generic;
using AssetLoader;
using Audio;

namespace Demo.Diagnostics
{
    /// <summary>UI 스택에 열린 화면 하나의 스냅샷. Id는 같은 화면을 프레임 사이에 알아보는 데 쓴다.</summary>
    public readonly struct UIViewSnapshot
    {
        public UIViewSnapshot(int id, string layer, string name, bool focused)
        {
            Id = id;
            Layer = layer;
            Name = name;
            Focused = focused;
        }

        public int Id { get; }
        public string Layer { get; }
        public string Name { get; }
        public bool Focused { get; }
    }

    /// <summary>
    /// 시스템 스냅샷을 직전 것과 비교해 무엇이 바뀌었는지 로그로 남긴다.
    /// 시스템들은 이벤트를 따로 내지 않는다. 디버그 도구 때문에 시스템 코드에 알림을 뚫지 않으려고
    /// 이미 있는 스냅샷 API(GetEntries 등)만 읽고, 바뀐 점은 여기서 찾는다.
    /// 소스마다 첫 관찰은 기준선으로만 삼고 로그를 남기지 않는다(켜자마자 로그가 넘치지 않게).
    /// Unity 객체를 쓰지 않으므로 EditMode 테스트로 규칙을 검증한다.
    /// </summary>
    public sealed class DiagnosticsTracker
    {
        private readonly Dictionary<string, AssetEntryInfo> assets = new();
        private readonly Dictionary<string, AssetEntryInfo> assetsNext = new();
        private readonly Dictionary<string, BankEntryInfo> banks = new();
        private readonly Dictionary<string, BankEntryInfo> banksNext = new();
        private readonly Dictionary<int, UIViewSnapshot> views = new();
        private readonly Dictionary<int, UIViewSnapshot> viewsNext = new();
        private bool assetsSeen, banksSeen, zonesSeen, uiSeen;
        private string ambienceZone, reverbZone;
        private int focusedViewId;
        private string inputMode;
        private bool paused;

        public DiagnosticsTracker(DiagnosticsLog log = null)
        {
            Log = log ?? new DiagnosticsLog();
        }

        public DiagnosticsLog Log { get; }

        // ───────────── 에셋 ─────────────

        public static string KeyOf(in AssetEntryInfo e) => $"{e.Key} ({e.Type?.Name})";

        public void ObserveAssets(List<AssetEntryInfo> current, float releaseDelay, float now)
        {
            assetsNext.Clear();
            foreach (var e in current) assetsNext[KeyOf(e)] = e;

            if (assetsSeen)
            {
                foreach (var pair in assetsNext)
                {
                    var cur = pair.Value;
                    if (!assets.TryGetValue(pair.Key, out var prev))
                    {
                        Add(now, DiagnosticsSource.Asset, cur.State switch
                        {
                            AssetEntryState.Queued => $"대기열에 들어감: {pair.Key}",
                            AssetEntryState.Loading => $"로드 시작: {pair.Key}",
                            _ => $"로드 완료: {pair.Key}",
                        });
                        continue;
                    }

                    if (prev.State != AssetEntryState.Loaded && cur.State == AssetEntryState.Loaded)
                        Add(now, DiagnosticsSource.Asset, $"로드 완료: {pair.Key}");
                    else if (prev.State == AssetEntryState.Queued && cur.State == AssetEntryState.Loading)
                        Add(now, DiagnosticsSource.Asset, $"로드 시작: {pair.Key}");

                    if (prev.RefCount > 0 && cur.RefCount == 0 && cur.State == AssetEntryState.Loaded)
                        Add(now, DiagnosticsSource.Asset, $"참조 0, {releaseDelay:0}초 뒤 해제 예정: {pair.Key}");
                    else if (prev.ReleaseIn >= 0f && cur.RefCount > 0)
                        Add(now, DiagnosticsSource.Asset, $"해제 대기 중 다시 쓰임, 다시 로드하지 않음: {pair.Key}");
                }

                foreach (var pair in assets)
                {
                    if (assetsNext.ContainsKey(pair.Key)) continue;
                    Add(now, DiagnosticsSource.Asset, pair.Value.RefCount == 0 && pair.Value.State == AssetEntryState.Loaded
                        ? $"유예가 끝나 해제: {pair.Key}"
                        : $"해제(취소 또는 실패): {pair.Key}");
                }
            }

            Swap(assets, assetsNext);
            assetsSeen = true;
        }

        // ───────────── 사운드뱅크 ─────────────

        public void ObserveBanks(List<BankEntryInfo> current, float unloadDelay, float now)
        {
            banksNext.Clear();
            foreach (var e in current) banksNext[e.BankName] = e;

            if (banksSeen)
            {
                foreach (var pair in banksNext)
                {
                    var cur = pair.Value;
                    if (!banks.TryGetValue(pair.Key, out var prev))
                    {
                        Add(now, DiagnosticsSource.Audio, cur.IsReady ? $"뱅크 올라옴: {pair.Key}" : $"뱅크 로드 요청: {pair.Key}");
                        continue;
                    }

                    if (!prev.IsReady && cur.IsReady)
                        Add(now, DiagnosticsSource.Audio, $"뱅크 올라옴: {pair.Key}");

                    if (prev.RefCount > 0 && cur.RefCount == 0)
                        Add(now, DiagnosticsSource.Audio, $"뱅크 참조 0, {unloadDelay:0}초 뒤 언로드 예정: {pair.Key}");
                    else if (prev.UnloadIn >= 0f && cur.RefCount > 0)
                        Add(now, DiagnosticsSource.Audio, $"언로드 대기 중 다시 쓰임, 다시 올리지 않음: {pair.Key}");
                }

                foreach (var pair in banks)
                {
                    if (banksNext.ContainsKey(pair.Key)) continue;
                    Add(now, DiagnosticsSource.Audio, pair.Value.RefCount == 0
                        ? $"뱅크 언로드: {pair.Key}"
                        : $"뱅크 로드 실패로 빠짐: {pair.Key}");
                }
            }

            Swap(banks, banksNext);
            banksSeen = true;
        }

        // ───────────── 오디오 존 ─────────────

        /// <param name="ambience">앰비언스를 적용 중인 존 이름. 없으면 null.</param>
        /// <param name="reverb">리버브를 적용 중인 존 이름. 없으면 null.</param>
        public void ObserveZones(string ambience, string reverb, float now)
        {
            if (zonesSeen)
            {
                if (ambience != ambienceZone)
                    Add(now, DiagnosticsSource.Audio, $"앰비언스 존: {ambienceZone ?? "없음"} → {ambience ?? "없음"}");
                if (reverb != reverbZone)
                    Add(now, DiagnosticsSource.Audio, $"리버브 존: {reverbZone ?? "없음"} → {reverb ?? "없음"}");
            }

            ambienceZone = ambience;
            reverbZone = reverb;
            zonesSeen = true;
        }

        // ───────────── UI 스택 ─────────────

        public void ObserveUI(List<UIViewSnapshot> openViews, string currentInputMode, bool currentPaused, float now)
        {
            viewsNext.Clear();
            int focused = 0;
            foreach (var v in openViews)
            {
                viewsNext[v.Id] = v;
                if (v.Focused) focused = v.Id;
            }

            if (uiSeen)
            {
                foreach (var pair in viewsNext)
                    if (!views.ContainsKey(pair.Key))
                        Add(now, DiagnosticsSource.UI, $"열림: {pair.Value.Layer}/{pair.Value.Name}");

                foreach (var pair in views)
                    if (!viewsNext.ContainsKey(pair.Key))
                        Add(now, DiagnosticsSource.UI, $"닫힘: {pair.Value.Layer}/{pair.Value.Name}");

                if (focused != focusedViewId)
                    Add(now, DiagnosticsSource.UI, focused != 0 ? $"입력 포커스 → {viewsNext[focused].Name}" : "입력 포커스 → 게임");
                if (currentInputMode != inputMode)
                    Add(now, DiagnosticsSource.UI, $"입력 모드: {inputMode} → {currentInputMode}");
                if (currentPaused != paused)
                    Add(now, DiagnosticsSource.UI, currentPaused ? "게임 일시정지" : "게임 재개");
            }

            Swap(views, viewsNext);
            focusedViewId = focused;
            inputMode = currentInputMode;
            paused = currentPaused;
            uiSeen = true;
        }

        private void Add(float now, DiagnosticsSource source, string message) => Log.Add(now, source, message);

        private static void Swap<TKey, TValue>(Dictionary<TKey, TValue> target, Dictionary<TKey, TValue> source)
        {
            target.Clear();
            foreach (var pair in source) target.Add(pair.Key, pair.Value);
        }
    }
}
