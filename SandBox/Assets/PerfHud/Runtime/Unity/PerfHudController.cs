using System;
using System.Threading;
using UnityEngine;
using UnityEngine.UIElements;
#if PERFHUD_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PerfHud
{
    public enum PerfHudMode
    {
        Off,
        /// <summary>화면 위에 한 줄 요약.</summary>
        Compact,
        /// <summary>그래프, 세부 수치, 진단, 패널 탭.</summary>
        Full,
    }

    /// <summary>
    /// 성능 HUD. F9를 누를 때마다 꺼짐 → 한 줄 → 전체 순서로 바뀐다. Shift+F9는 탭을 넘긴다.
    ///
    /// 설계상 정한 것:
    ///  - 측정은 꺼져 있어도 매 프레임 한다. 켰을 때 그래프와 진단에 그동안의 기록이 있어야 해서다. 측정은 할당하지 않는다.
    ///  - 글자 갱신과 진단은 refreshInterval(기본 0.25초)마다. 매 프레임 글자를 바꾸면 HUD 자신이 할당·비용의 원인이 된다.
    ///  - UI 스택 같은 게임 UI 규칙 바깥에 둔다. 별도 UIDocument를 가장 위에 그리고, 클릭은 탭과 AI 버튼만 받는다.
    ///    PanelSettings의 sortingOrder를 게임 UI보다 높게 준다.
    ///  - 시간은 unscaled. 게임이 일시정지(timeScale 0)여도 갱신된다.
    ///  - 개발 빌드·에디터에서만 동작한다. 릴리스 빌드에서는 keepInReleaseBuilds를 켜지 않으면 오브젝트째 없어진다.
    ///    (릴리스 빌드에서는 GC 할당·그래픽 메모리 카운터가 나오지 않고, CPU·GPU 시간은 Frame Timing Stats를 켜야 나온다.)
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DisallowMultipleComponent]
    public sealed class PerfHudController : MonoBehaviour
    {
        /// <summary>약 20초 분량(120fps 기준 10초).</summary>
        private const int HistoryCapacity = 1200;
        private const float RecentSeconds = 1f;

        [SerializeField] private KeyCode toggleKey = KeyCode.F9;
        [SerializeField] private PerfHudMode startMode = PerfHudMode.Off;
        [SerializeField, Min(0.05f)] private float refreshInterval = 0.25f;
        [Tooltip("목표 FPS. 0이면 vSyncCount·targetFrameRate에서 구하고, 둘 다 없으면 60.")]
        [SerializeField, Min(0)] private int targetFps;
        [Tooltip("진단이 보는 구간(초).")]
        [SerializeField, Range(3f, 15f)] private float diagnosisWindowSeconds = 10f;
        [SerializeField] private bool keepInReleaseBuilds;

        private readonly SampleHistory history = new(HistoryCapacity);
        private readonly PerfStatsCalculator calculator = new(HistoryCapacity);
        private readonly MemoryTrend memory = new();
        private PerfAdvisor advisor;
        private PerfSampler sampler;
        private PerfHudView view;
        private PerfHudMode mode;
        private float nextRefresh;
        private int skipFrames;

        private CancellationTokenSource askCancel;
        private bool asking;
        private string advice;

#if PERFHUD_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        private Key inputSystemKey = Key.None;
#endif

        /// <summary>
        /// "AI에게 물어보기"의 상대. 비어 있으면 버튼을 숨긴다. 프로젝트가 넣는다(패키지는 특정 AI 서비스를 모른다).
        /// 모든 HUD가 같이 쓴다.
        /// </summary>
        public static IPerfAdvisorClient AdvisorClient { get; set; }

        /// <summary>진단 기준값. 모바일이면 SetPass 등을 낮춘다.</summary>
        public PerfThresholds Thresholds { get; set; } = new();

        public SampleHistory History => history;
        public MemoryTrend Memory => memory;
        public PerfStats Recent { get; private set; }
        public PerfStats Window { get; private set; }
        public float BudgetMs { get; private set; } = 1000f / 60f;
        public PerfAdvisor Advisor => advisor ??= new PerfAdvisor();

        /// <summary>AI 요청이 진행 중이다.</summary>
        public bool IsAsking => asking;

        /// <summary>마지막 AI 답(또는 실패 메시지). 아직 없으면 null.</summary>
        public string LastAdvice => advice;

        public PerfHudMode Mode
        {
            get => mode;
            set
            {
                mode = value;
                view?.SetMode(value);
                if (value != PerfHudMode.Off) Refresh();
            }
        }

        /// <summary>꺼짐 → 한 줄 → 전체 → 꺼짐. 게임이 자기 입력으로 HUD를 켤 때 부른다.</summary>
        public void CycleMode() => Mode = (PerfHudMode)(((int)mode + 1) % 3);

        public void NextTab()
        {
            if (view == null || view.TabCount == 0) return;
            view.SelectTab((view.SelectedTab + 1) % view.TabCount, PerfHudPanels.All);
            Refresh();
        }

        // ───────────── 수명 ─────────────

        private void Awake()
        {
            if (!Debug.isDebugBuild && !keepInReleaseBuilds)
            {
                Destroy(gameObject);
                return;
            }

            mode = startMode;
#if PERFHUD_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            if (!Enum.TryParse(toggleKey.ToString(), out inputSystemKey))
                Debug.LogWarning($"[PerfHud] {toggleKey} 키를 Input System 키로 바꾸지 못했습니다. F1~F12나 문자 키를 쓰세요.", this);
#endif
        }

        private void OnEnable()
        {
            sampler = new PerfSampler();
            skipFrames = 2; // 켜진 직후 프레임은 로딩 시간이 섞여 튄다.
            PerfHudPanels.Changed += OnPanelsChanged;

            // UIDocument는 켜질 때마다 트리를 새로 만든다. 화면도 그때 다시 만든다.
            var document = GetComponent<UIDocument>();
            if (document.panelSettings == null)
                Debug.LogWarning("[PerfHud] UIDocument에 PanelSettings가 없습니다. 게임 UI보다 sortingOrder가 높은 PanelSettings를 넣으세요.", this);
            var root = document.rootVisualElement;
            if (root == null) return;

            root.Clear();
            view = new PerfHudView(root);
            view.AskClicked += Ask;
            view.TabClicked += OnTabClicked;
            view.SetPanels(PerfHudPanels.All);
            view.SetMode(mode);
            Refresh();
        }

        private void OnDisable()
        {
            PerfHudPanels.Changed -= OnPanelsChanged;
            sampler?.Dispose();
            sampler = null;
            view = null;
            askCancel?.Cancel();
            askCancel?.Dispose();
            askCancel = null;
            asking = false;
        }

        private void Update()
        {
            ReadInput();

            float now = Time.unscaledTime;
            if (sampler != null)
            {
                if (skipFrames > 0) skipFrames--;
                else
                {
                    var sample = sampler.Sample(now, Time.unscaledDeltaTime * 1000f);
                    history.Add(sample);
                    memory.Add(now, sample.TotalMemoryBytes);
                }
            }

            if (now >= nextRefresh) Refresh();
        }

        private void ReadInput()
        {
            bool pressed = false, shift = false;
#if PERFHUD_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard != null && inputSystemKey != Key.None)
            {
                pressed = keyboard[inputSystemKey].wasPressedThisFrame;
                shift = keyboard.shiftKey.isPressed;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            pressed = Input.GetKeyDown(toggleKey);
            shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
            if (!pressed) return;
            if (shift && mode == PerfHudMode.Full) NextTab();
            else CycleMode();
        }

        // ───────────── 갱신 ─────────────

        private void Refresh()
        {
            float now = Time.unscaledTime;
            nextRefresh = now + refreshInterval;

            BudgetMs = ComputeBudgetMs();
            Recent = calculator.Compute(history, now - RecentSeconds, BudgetMs);
            Window = calculator.Compute(history, now - diagnosisWindowSeconds, BudgetMs);
            Advisor.Evaluate(new PerfContext(Window, BudgetMs, memory, Thresholds), now);

            var panels = PerfHudPanels.All;
            int selected = view != null && mode == PerfHudMode.Full ? view.SelectedTab : -1;
            for (int i = 0; i < panels.Count; i++)
            {
                try
                {
                    panels[i].Refresh(now, selected == i + 1);
                }
                catch (Exception e)
                {
                    Debug.LogException(e, this); // 패널 하나의 오류가 HUD를 멈추지 않게
                }
            }

            if (view == null || mode == PerfHudMode.Off) return;

            var latest = history.Count > 0 ? history.Latest : PerfSample.FrameOnly(now, 0f);
            if (mode == PerfHudMode.Compact)
            {
                view.ShowCompact(Recent, BudgetMs, Advisor.Findings.Count, latest.TotalMemoryBytes);
                return;
            }

            if (selected != 0) return;
            view.ShowPerf(Recent, Window, BudgetMs, history, latest, Note());
            view.ShowFindings(Advisor.Findings);
            view.ShowAdvice(AdvisorClient != null, asking, advice);
        }

        private string Note()
        {
            if (sampler == null) return null;
            if (!sampler.HasFrameTiming)
                return "CPU·GPU 나눔 시간이 없습니다. 릴리스 빌드라면 Player Settings > Frame Timing Stats를 켜세요.";
            if (!sampler.HasGpuTime)
                return "이 플랫폼·그래픽 API는 GPU 시간을 알려 주지 않습니다. 병목을 GPU와 나누지 못합니다.";
            if (Application.isEditor)
                return "에디터에서 잰 값입니다. 에디터 자체의 비용이 섞여 있으니 결론은 개발 빌드에서 확인하세요.";
            return null;
        }

        private float ComputeBudgetMs()
        {
            if (targetFps > 0) return 1000f / targetFps;
            if (QualitySettings.vSyncCount > 0)
            {
                double hz = Screen.currentResolution.refreshRateRatio.value;
                if (hz > 1.0) return (float)(1000.0 * QualitySettings.vSyncCount / hz);
            }
            if (Application.targetFrameRate > 0) return 1000f / Application.targetFrameRate;
            return 1000f / 60f;
        }

        private void OnPanelsChanged()
        {
            view?.SetPanels(PerfHudPanels.All);
            Refresh();
        }

        private void OnTabClicked(int index)
        {
            view?.SelectTab(index, PerfHudPanels.All);
            Refresh();
        }

        // ───────────── AI에게 물어보기 ─────────────

        /// <summary>지금 수치와 진단으로 AI에게 조언을 묻는다. 결과는 진단 아래에 나온다.</summary>
        public async void Ask()
        {
            var client = AdvisorClient;
            if (client == null || asking) return;

            asking = true;
            advice = null;
            askCancel?.Dispose();
            askCancel = new CancellationTokenSource();
            var token = askCancel.Token;
            Refresh();

            string report = AdvisorReport.Build(Recent, Window, BudgetMs, Advisor.Findings, memory, DescribeEnvironment(), Thresholds);
            try
            {
                string answer = await client.AskAsync(AdvisorReport.Instructions, report, token);
                if (token.IsCancellationRequested) return;
                advice = string.IsNullOrWhiteSpace(answer) ? "(빈 답)" : answer.Trim();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                if (token.IsCancellationRequested) return;
                advice = "AI 요청 실패: " + e.Message;
                Debug.LogException(e, this);
            }
            finally
            {
                if (!token.IsCancellationRequested) asking = false;
            }

            if (this && isActiveAndEnabled) Refresh();
        }

        /// <summary>AI가 판단에 쓸 실행 환경. 하드웨어와 설정만 담는다(프로젝트 내용은 넣지 않는다).</summary>
        public static string DescribeEnvironment()
        {
            string build = Application.isEditor ? "에디터" : Debug.isDebugBuild ? "개발 빌드" : "릴리스 빌드";
            int quality = QualitySettings.GetQualityLevel();
            string qualityName = quality >= 0 && quality < QualitySettings.names.Length ? QualitySettings.names[quality] : quality.ToString();
            return
                $"{Application.platform} · {build} · Unity {Application.unityVersion}\n" +
                $"그래픽 {SystemInfo.graphicsDeviceType} · GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize}MB)\n" +
                $"CPU {SystemInfo.processorType} ({SystemInfo.processorCount}코어) · RAM {SystemInfo.systemMemorySize}MB\n" +
                $"해상도 {Screen.width}x{Screen.height} · 품질 {qualityName} · vSyncCount {QualitySettings.vSyncCount} · targetFrameRate {Application.targetFrameRate}";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => AdvisorClient = null;
    }
}
