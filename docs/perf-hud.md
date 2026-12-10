# 성능 HUD (PerfHud)

> 대상 독자: 이 프로젝트에 새로 합류한 유니티 개발자.
> Profiler를 열기 전에 **"지금 느린가, 느리면 어디를 먼저 볼까"**를 게임 화면 위에서 바로 답하는 도구다.

- 위치: `SandBox/Assets/PerfHud/` (어셈블리 `PerfHud.Core`, `PerfHud`)
- 데모 연결: `SandBox/Assets/Demo/Diagnostics/`(게임 탭), `SandBox/Assets/Demo/PerfAdvisor/`(AI 조언, 선택)
- 동작 범위: **에디터와 개발 빌드만.** 릴리스 빌드에서는 스스로 사라진다.

---

## 1. 한눈에 보기

```
F9 ─▶ 꺼짐 ─▶ 한 줄 ─▶ 전체 ─▶ 꺼짐 …        Shift+F9: 전체 화면에서 탭 넘기기

[한 줄]  FPS 61  16.4ms  CPU 9.8  GPU 12.1  GC 0B  메모리 812MB  진단 1

[전체]  화면 전체를 반투명하게 덮는다(게임은 뒤에서 계속 돌고, 입력도 게임으로 간다)
┌ 성능 HUD  [성능] [게임]                              F9 모드 · Shift+F9 탭 ┐
│ FPS 60 (가장 느린 1%: 52)  프레임 16.6ms / 목표 16.7ms │ 진단                 │
│ ▁▂▁▃▁▂▁▁█▁▂▁▁▂▁▃ 프레임 그래프(목표선, 높이 45%)       │ [경고] 매 프레임 할당 │
│ CPU 메인 · 렌더 · GPU · Present 대기 · 병목 판정       │   근거 수치          │
│ 메모리 · GC · 배치 · SetPass · 삼각형                  │   → 다음에 볼 곳     │
│                                                       │ [AI에게 물어보기]    │
└────────────────────────────────────────────────────────────────────────────┘
게임 탭도 같은 크기다: 에셋 로더 · 오디오 · UI 스택 세 열과 타임라인.
```

```
PerfSampler (매 프레임, 할당 0) ─▶ SampleHistory (링 버퍼)
                                      │  0.25초마다
                                      ▼
                         PerfStatsCalculator ─▶ 최근 1초 / 진단 창 10초 통계
                                      │
                                      ▼
                         PerfAdvisor (규칙 6개, 2초 지속해야 표시)
                                      │
                         PerfHudView ◀┘        IPerfAdvisorClient (선택) ─▶ AI 조언
```

## 2. 어셈블리 구조

| 어셈블리 | 엔진 참조 | 내용 |
|---|---|---|
| `PerfHud.Core` | **없음** (`noEngineReferences`) | 샘플 구조체, 링 버퍼, 통계, 병목 판정, 진단 규칙, AI 보고서 |
| `PerfHud` | Unity, Input System(있으면) | 샘플러, 화면(UI Toolkit, 코드로 생성), 컨트롤러, 탭 등록 |
| `Demo.Diagnostics` | 데모 | 게임 탭: 에셋 로더·사운드뱅크·오디오 존·UI 스택 상태와 타임라인 |
| `Demo.PerfAdvisor` | 데모, Claude SDK | AI 조언 구현. **에디터·개발 빌드에서만 컴파일** |

규칙과 통계를 엔진 없는 어셈블리에 둔 이유는 테스트다. 가짜 샘플을 넣고 "이런 프레임이 10초 이어지면 이 진단이 뜬다"를 엔진 없이 확인한다.

## 3. 무엇을 재는가

| 값 | 출처 | 비고 |
|---|---|---|
| 프레임 시간 | `Time.unscaledDeltaTime` | 일시정지(`timeScale = 0`) 중에도 잰다 |
| CPU 메인·렌더 스레드, GPU, Present 대기 | `FrameTimingManager` | 4프레임 늦게 나온다. GPU 시간을 안 주는 플랫폼이면 병목을 나누지 않는다 |
| 전체 사용 메모리, GC 힙 | `ProfilerRecorder` | 릴리스에서도 나온다 |
| 프레임당 GC 할당, GPU 메모리 | `ProfilerRecorder` | **개발 빌드에서만** 나온다 |
| 배치, SetPass, 삼각형 | `ProfilerRecorder` | |
| GC 발생 | `GC.CollectionCount(0)` 변화 | 튄 프레임이 GC와 겹쳤는지 가르는 데 쓴다 |

없는 값은 `-1`로 두고 화면에서는 `-`로 보인다. 샘플러는 매 프레임 불리지만 **할당하지 않는다**(PlayMode 테스트로 고정).

**목표 프레임 시간**은 이 순서로 정한다: 인스펙터 `targetFps` → vSync(주사율 ÷ `vSyncCount`) → `Application.targetFrameRate` → 60fps.

## 4. 진단 규칙

규칙은 최근 10초(`diagnosisWindowSeconds`, 3~15초) 통계를 본다. **2초 이상 이어져야 뜨고, 2초 동안 조건이 사라져야 내려간다.** 한 프레임 튄 걸로 화면이 깜빡이지 않게 하려는 것이다.

| 규칙 | 조건 (기본값) | 심각도 | 다음에 볼 곳 |
|---|---|---|---|
| 병목 | 평균 프레임이 목표의 1.1배 초과. 1.5배 초과면 심각 | 경고/심각 | GPU → Frame Debugger, 메인 스레드 → Profiler Hierarchy, 렌더 스레드 → 드로우콜·SetPass |
| 매 프레임 할당 | 프레임의 80% 이상에서 할당, 평균 256B/프레임 이상 | 경고 | Profiler GC Alloc 열 |
| GC 때문에 끊김 | 튄 프레임 중 GC와 겹친 것이 2개 이상이고 절반 이상 | 경고 | 할당 줄이기, Incremental GC |
| 끊김 | GC와 무관하게 튄 프레임 3개 이상 | 경고 | 동기 로딩, Instantiate 몰림, 셰이더 워밍업 |
| 메모리 증가 | 2분 창의 앞 15초 최솟값 대비 뒤 15초 최솟값이 50MB 이상 | 경고 | Memory Profiler 스냅샷 비교 |
| SetPass 많음 | 평균 SetPass 300 이상 | 참고 | SRP Batcher 호환, 머티리얼 정리 |

**튄 프레임**의 기준은 `max(목표 × 1.5, 중앙값 × 2)`다. 목표를 늘 못 맞추는 장면에서 모든 프레임이 "튄 것"으로 세어지지 않게 중앙값도 본다.

**병목 판정**은 Unity `FrameTimingManager` 문서의 방식을 그대로 따른다. 프레임 시간의 80%를 넘는 쪽을 "거의 꽉 찬" 것으로 보고, GPU만 꽉 차면 GPU 병목, CPU 스레드만 꽉 차면 그 스레드, 아무것도 안 찼는데 Present 대기가 0.5ms를 넘으면 vSync 대기, 나머지는 "둘 다 바쁨"이다.

### 측정이 측정을 흐리지 않게
- HUD도 글자를 바꿀 때 할당한다. 할당 규칙을 "할당한 바이트"가 아니라 **"할당한 프레임의 비율"**로 본 이유다. HUD는 0.25초마다(4 Hz) 갱신하므로 비율 80%에 닿지 않는다.
- 메모리는 GC 직전에 높고 직후에 낮은 톱니 모양이다. 처음과 끝 값을 바로 비교하면 톱니의 어느 지점에서 쟀느냐에 따라 결과가 뒤집힌다. 그래서 **구간별 최솟값(바닥)**을 비교한다.

## 5. 게임 탭 끼우기 (`IPerfHudPanel`)

HUD는 게임 시스템을 모른다. 게임 쪽 상태를 보여 주려면 탭을 구현해 등록한다.

```csharp
public sealed class MyPanel : MonoBehaviour, IPerfHudPanel
{
    public string Title => "게임";
    void OnEnable()  => PerfHudPanels.Register(this);
    void OnDisable() => PerfHudPanels.Unregister(this);

    public void Build(VisualElement root) { /* 탭 화면을 만든다 */ }
    public void Refresh(float now, bool visible) { /* 0.25초마다. 안 보여도 불린다 */ }
}
```

- `Refresh`는 탭이 안 보여도 불린다. 타임라인처럼 **숨겨진 동안에도 관찰을 이어 가야 하는** 탭이 있기 때문이다. 그리기는 `visible`일 때만 하면 된다.
- 탭 하나가 예외를 던져도 HUD와 다른 탭은 계속 돈다.
- 데모의 `GameDiagnosticsPanel`이 이 방식으로 붙는다. 예전에 F3로 따로 띄우던 진단 오버레이를 HUD의 탭 하나로 옮겼다.

## 6. AI에게 물어보기 (선택)

패키지는 `IPerfAdvisorClient` 인터페이스만 안다. 구현을 `PerfHudController.AdvisorClient`에 넣으면 버튼이 생긴다.

```csharp
public interface IPerfAdvisorClient
{
    Task<string> AskAsync(string instructions, string report, CancellationToken cancellationToken);
}
```

- **보내는 것**: `AdvisorReport.Build`가 만든 글 하나. 환경(플랫폼, GPU·CPU 이름, 해상도, 품질 설정), 최근·10초 통계, 떠 있는 진단, 메모리 추세. **씬 이름, 오브젝트 이름, 스크립트 이름은 넣지 않는다.**
- **지시문**(`AdvisorReport.Instructions`): 3~5개 항목, 항목마다 이유와 확인 방법, 수치로 알 수 없는 것은 지어내지 말 것, 15줄 이내.
- 요청 중에 HUD 오브젝트가 꺼지거나 파괴되면 요청을 취소한다. 실패하면 이유가 조언 자리에 글로 나온다.

### 데모 구현: Claude
`Demo.PerfAdvisor`의 `ClaudePerfAdvisorClient`가 공식 Anthropic C# SDK로 `claude-opus-5-5`에 묻는다. `PerfAdvisorBootstrap`이 게임 시작 때 자동으로 꽂는다.

| 항목 | 처리 |
|---|---|
| 인증 | 이 PC의 `ant auth login`(브라우저 로그인) 또는 환경 변수 `ANTHROPIC_API_KEY`. **빌드에 키를 넣지 않는다** |
| 빌드 범위 | 어셈블리와 SDK DLL 모두 `UNITY_EDITOR \|\| DEVELOPMENT_BUILD`에서만 컴파일. 릴리스 빌드에는 들어가지 않는다 |
| IL2CPP | `link.xml`로 SDK와 System.Text.Json을 코드 제거 대상에서 뺐다 |
| 실패 | 인증 실패, 한도 초과, 서버 혼잡, 네트워크 실패를 짧은 한국어 문구로 바꿔 보여 준다 |

환경 변수를 쓰면 Unity Hub까지 다시 켜야 에디터가 값을 읽는다. 사용료는 Claude Console 조직에 청구된다.

## 7. 씬에 배치하기

`Tools > Demo > 마을 데모 오디오 배치`가 HUD 오브젝트(`UIDocument` + `PerfHudController` + `GameDiagnosticsPanel`)를 함께 만든다. 직접 붙일 때:

1. 빈 GameObject에 `PerfHudController`를 붙인다(`UIDocument`는 자동으로 붙는다).
2. 필요하면 `targetFps`, `startMode`, `diagnosisWindowSeconds`를 조정한다.
3. 릴리스 빌드에서도 남겨야 하면 `keepInReleaseBuilds`를 켠다. 단, 일부 지표는 비어 있다(3장).

## 8. 테스트

| 어셈블리 | 개수 | 내용 |
|---|---:|---|
| `PerfHud.Tests` (EditMode, 엔진 없음) | 26 | 링 버퍼, 통계(중앙값·P99·튄 프레임), 병목 판정, 규칙별 표시·숨김 지연, 메모리 바닥 비교, 보고서 내용 |
| `PerfHud.PlayModeTests` | 9 | 샘플러 할당 0, 에디터에서 FrameTiming 동작, F9 모드 순환, 일시정지 중 갱신, 탭 생성·숨김 갱신, 예외 던지는 탭 격리, AI 요청 성공·실패·취소 |

## 9. 자주 하는 실수

- **에디터 수치를 그대로 믿기.** 에디터는 씬 뷰와 인스펙터 비용이 섞인다. 판단은 개발 빌드에서 한다. AI 지시문에도 이 점을 넣었다.
- **GC 할당이 `-`로 나온다고 0이라고 보기.** 릴리스 빌드에서는 그 카운터가 없다.
- **vSync를 켜 둔 채 "목표 미달"을 보기.** 목표가 주사율에서 나오므로, 모니터가 144Hz면 목표가 6.9ms가 된다. 인스펙터 `targetFps`로 고정한다.
- **`Refresh`에서 매번 화면을 다시 만들기.** 0.25초마다 불린다. 화면은 `Build`에서 만들고 `Refresh`에서는 값만 바꾼다.

## 부록: 확인하지 못한 것

- AI 조언의 실제 답. 인증 정보가 없어 인증 실패 경로(401)까지만 확인했다.
- IL2CPP 개발 빌드에서 SDK 동작.
- 모바일·콘솔 등 GPU 시간을 주지 않는 플랫폼에서의 표시.
