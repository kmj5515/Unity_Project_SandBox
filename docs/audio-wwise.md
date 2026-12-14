# Wwise 사운드 관리 시스템

> 대상 독자: 이 프로젝트에 새로 합류한 유니티 개발자.
> Wwise를 처음 만져도 읽을 수 있게 썼다. **게임 코드를 짤 때는 Wwise를 몰라도 된다**는 것이 이 설계의 핵심이다.

- 패키지: `com.kmj5515.audio` (코어) + `com.kmj5515.audio.wwise` (Wwise 구현)
- 출처: 같은 저장소 `kmj5515/unity-wwise-audio`의 두 경로, 둘 다 v1.3.0
- Wwise SDK 2026.1.5 Build 9357 / Unity Integration 2026.1.5.4494 / Wwise Addressables v26.1.5
---

## 1. 왜 패키지가 두 개인가

게임 코드가 Wwise API를 직접 부르면 이런 일이 생긴다.

- Wwise 없이는 컴파일조차 안 된다 → 테스트를 돌릴 수 없다
- 사운드 엔진을 바꾸려면 게임 코드를 전부 고쳐야 한다

그래서 **인터페이스와 구현을 패키지 단위로 갈랐다.**

```
┌──────────────────────────────────────────┐
│ 게임 코드 (Demo, AvatarDress, …)          │
│   "Play_Footstep 틀어줘"                  │
└───────────────┬──────────────────────────┘
                │ IAudioService 만 본다
                ▼
┌──────────────────────────────────────────┐
│ com.kmj5515.audio   (어셈블리: Audio)     │
│   references: []  ← Wwise 참조가 0개      │
│   인터페이스 + 존/발소리/볼륨 로직         │
└───────────────┬──────────────────────────┘
                │ 런타임에 구현체가 꽂힌다
                ▼
┌──────────────────────────────────────────┐
│ com.kmj5515.audio.wwise (Audio.Wwise)    │
│   AkUnitySoundEngine 호출은 여기에만      │
└───────────────┬──────────────────────────┘
                ▼
        Wwise SDK + Addressables
```

**`AkUnitySoundEngine` 호출은 `Audio.Wwise` 어셈블리 안에만 존재한다.** 이 선을 넘지 않는 것이 규칙이다.

실제로 데모 어셈블리를 보면 이 분리가 지켜진다:

| 어셈블리 | Wwise 참조 |
|---|---|
| `Demo` (게임 런타임) | 없음. `Audio`만 참조 |
| `Demo.Editor` (배치 도구) | 있음 |

### `KMJ_WWISE` 조건부 컴파일

`Audio.Wwise`에는 `defineConstraints: ["KMJ_WWISE"]`가 걸려 있고,
`com.audiokinetic.wwise.addressables` 패키지가 설치돼 있을 때만 이 심볼이 정의된다.

즉 **Wwise Addressables 패키지가 없으면 구현체 어셈블리가 통째로 컴파일되지 않는다.**
코어는 멀쩡히 남으므로 게임 코드와 테스트는 계속 빌드된다.

---

## 2. 사운드를 재생하는 법

### 참조는 전부 "문자열 이름"이다

`AK.Wwise.Event` 같은 Wwise 타입이나 ScriptableObject를 쓰지 않는다.
이벤트·스위치·스테이트·RTPC·Aux 버스·뱅크 모두 Wwise 프로젝트에 정의된 **이름 문자열**로 가리킨다.

> 장단점이 분명하다. 코어가 Wwise를 몰라도 되는 대신, 이름 오타는 런타임 경고로만 드러난다.
> (`AudioZoneProfile`에 "나중에 피커 드롭다운을 붙인다"는 주석이 있지만 아직 구현되지 않았다.)

### `IAudioService` — 이것이 전부다

```csharp
AudioPlayback PostEvent(string eventName, GameObject emitter);
void Stop(AudioPlayback playback, int fadeOutMs = 0);
void StopAll(GameObject emitter);

void SetSwitch(string group, string value, GameObject emitter);  // emitter 단위
void SetState(string group, string value);                       // 전역
void SetRtpc(string name, float value, GameObject emitter = null); // null이면 전역
void SetAuxSend(string auxBusName, float level, GameObject emitter);

// 1.2.0 — 기본 구현이 있어 기존 구현체는 고치지 않아도 된다
void SetPaused(bool paused);                                        // PostEvent로 낸 소리를 멈춤/이어서 재생
AudioPlayback PostEventIgnoringPause(string eventName, GameObject emitter); // 일시정지를 따르지 않는 재생
```

`PostEvent`가 돌려주는 `AudioPlayback`은 `uint Id`를 감싼 struct다.
**실패해도 예외를 던지지 않는다.** `IsValid`(= `Id != 0`)로 확인한다.

```csharp
var pb = audio.PostEvent("Play_Amb_Village", gameObject);
if (pb.IsValid)
    audio.Stop(pb, fadeOutMs: 1000);
```

구현체가 챙기는 실무적인 것들:

- emitter의 `AkGameObj` 등록은 Wwise 통합이 첫 호출 때 자동으로 한다
- RTPC 실패 경고는 **같은 이름당 한 번만** 낸다 (매 프레임 로그가 도배되지 않게)
- `SetAuxSend`의 레벨은 0~1로 clamp하고, 빈 이름을 넘기면 send를 전부 해제한다
- **Wwise GameObject 하나당 Aux Send는 최대 4개**다

---

## 3. 사운드뱅크는 어드레서블로 로드한다

이 시스템에서 가장 많은 코드가 들어간 부분이다. 4계층이다.

```
게임/존:  banks.Acquire("Amb_Village")   ← 문자열로 요청
             │
             ▼
┌─────────────────────────────────────────────────┐
│ SoundBankManager            [코어, Wwise 모름]   │
│   참조 카운트 + 지연 언로드(기본 10초)            │
└─────────────┬───────────────────────────────────┘
              │ ISoundBankBackend
              ▼
┌─────────────────────────────────────────────────┐
│ WwiseSoundBankBackend       [Wwise]             │
│   LoadState 폴링, 언로드 예약 처리                │
└─────────────┬───────────────────────────────────┘
              │ 이름 → 에셋
              ▼
┌─────────────────────────────────────────────────┐
│ WwiseBankRegistry (ScriptableObject)            │
│   WwiseAddressableSoundBank 목록                 │
└─────────────┬───────────────────────────────────┘
              ▼
        AkAddressableBankManager → Addressables
```

### `SoundBankManager` — AssetLoader와 같은 패턴

[AssetLoader](asset-loader.md)의 지연 해제와 **똑같은 구조**다. 한쪽을 이해하면 다른 쪽도 이해된다.

- 같은 뱅크는 한 번만 로드하고 참조 카운트만 올린다
- 마지막 핸들을 놓으면 `UnloadDelaySeconds`(기본 10초) 뒤 `Tick()`에서 내린다
- 유예 중에 다시 요청되면 재로드 없이 재사용한다
- 시계를 `Func<float>`로 주입받아 테스트가 시간을 직접 움직인다

```csharp
using var handle = banks.Acquire("Amb_Village");  // 참조 획득
// … 쓰는 동안 핸들을 살려 둔다 …
// Dispose → 10초 뒤 실제 언로드
```

로드가 **즉시** 실패하면 예외를 던지고 등록하지 않는다.
**비동기** 실패는 백엔드의 `LoadFailed` 이벤트로 항목을 제거해, 다음 `Acquire`가 재시도하게 한다.

진단용 읽기 API(1.2.0)는 AssetLoader의 `GetEntries`와 같은 모양이다. 호출자가 넘긴 리스트를 비우고 채우므로 매 갱신마다 할당하지 않는다.

| API | 내용 |
|---|---|
| `GetEntries(List<BankEntryInfo>)` | 뱅크 이름, 참조 수, 준비 여부, 언로드까지 남은 초 |
| `TotalLoadCount` · `TotalUnloadCount` | 실제 로드·언로드 횟수. 뱅크를 자꾸 올렸다 내리는지(churn) 게임 중에 확인한다 |
| `UnloadDelaySeconds` | 지연 언로드 시간 |

성능 HUD의 게임 탭([perf-hud.md](perf-hud.md))이 이 값을 보여 준다.

### `WwiseSoundBankBackend` — 까다로운 부분

Wwise Addressables의 로드는 비동기인데 완료 콜백이 없어서 **`LoadState`를 폴링한다.**

| LoadState | 처리 |
|---|---|
| `Loaded`, `WaitingForPrepareEvent` | 완료 |
| `Loading`, `WaitingForInitBankToLoad` | 계속 대기 |
| `LoadFailed`, `TimedOut`, `Unloaded` | 경고 + `LoadFailed` 이벤트 |

두 가지 함정을 코드가 직접 처리한다:

1. **로드 중에 언로드 요청이 오면** 바로 내리지 않고 `UnloadRequested`로 표시해 뒀다가 로드가 끝난 뒤 처리한다. (로드 중에 언로드하면 Wwise가 꼬인다.)
2. **`UnloadBank`만 부르면 내려가지 않는다.** Wwise Addressables 패키지의 `UnloadBank`는 예약만 하므로, 뒤이어 `DoUnloadBank()`까지 불러야 실제로 내려간다.

### `WwiseBankRegistry` — 이름을 에셋으로 바꾸는 표

`WwiseAddressableSoundBank` 에셋 목록을 들고 있는 ScriptableObject다. 키는 에셋 이름.

**Init 뱅크는 여기에 넣지 않는다.** Init은 Wwise 통합의 `InitBankHolder`가 직접 올린다.
인스펙터의 "프로젝트의 뱅크 수집" 버튼이 프로젝트 전체에서 뱅크를 모으되 Init만 제외한다.
이 프로젝트에서는 `BankRegistryAutoRefresh`(Demo.Editor)가 뱅크 에셋이 생기거나 지워질 때 자동으로 다시 모은다.

### 이 프로젝트의 실제 구성

| 어드레서블 그룹 | 내용 |
|---|---|
| `WwiseData_Windows` | `Player.bnk`, `Amb_Village.bnk`, `Amb_Forest.bnk`, `Weather.bnk`, `UI.bnk`, `Pasture.bnk`, `Music.bnk` |
| `WwiseData_Windows_InitBank` | `Init.bnk` (버스, RTPC, State 정의) |

레지스트리 에셋: `Assets/LocalContent/Village/Demo/WwiseBankRegistry.asset` (Init 제외)

**Auto-defined SoundBanks는 끈다.** Wwise Launcher가 통합을 업그레이드할 때 이 설정을 켜서 리버브 Aux 버스마다 뱅크(`Bank/Windows/Bus/`)가 따로 생겼다. 리버브 버스는 Init에 이미 있으므로 중복이고, 레지스트리에 끼어든다. 업그레이드 후에는 프로젝트 설정을 확인한다.

---

## 4. 오디오 존 — 장소에 따라 소리가 바뀐다

마을에 들어가면 마을 앰비언스, 숲에 들어가면 숲 앰비언스와 리버브가 걸리는 기능이다.

### 구성 요소

| 타입 | 역할 |
|---|---|
| `AudioZone` | 로컬 공간 박스(`Bounds[]`) 여러 개 + `priority`. 활성 존을 정적 `Active` 리스트로 관리 |
| `AudioZoneProfile` | 그 존이 내는 소리 정의 (ScriptableObject) |
| `ZoneTracker` | 어느 존에 있는지 판정하고 전환을 수행하는 **순수 C# 로직** |
| `AudioZoneListener` | `LateUpdate`에서 플레이어 위치를 tracker에 먹이는 MonoBehaviour |

`ZoneTracker`가 MonoBehaviour가 아닌 덕분에 존 전환 규칙 19가지를 EditMode에서 전부 테스트한다.

### 프로필에 들어가는 것

```csharp
string ambienceEvent;      // 앰비언스 이벤트 이름
int    ambienceFadeOutMs;  // 기본 1000
string reverbAuxBus;       // 리버브 Aux 버스 이름
float  reverbSendLevel;
string[] banks;            // 이 존에 필요한 뱅크
```

이 프로젝트의 세 프로필:

| 프로필 | 앰비언스 | 리버브 | 뱅크 |
|---|---|---|---|
| `AZP_Village` | `Play_Amb_Village` | — | `Amb_Village` |
| `AZP_Forest` | `Play_Amb_Forest` | `Reverb_Forest` (0.6) | `Amb_Forest` |
| `AZP_CliffEcho` | — | `Reverb_Cliff` (1.0) | — |

`AZP_CliffEcho`가 설계 의도를 잘 보여준다. 앰비언스 없이 리버브만 있어서,
숲 존과 겹쳐 놓으면 **숲 소리는 그대로 두고 메아리만 더한다.**

### 전환 규칙 (`ZoneTracker`)

```
앰비언스와 리버브를 각각 독립적으로 고른다
   ↓
우선순위 높은 쪽이 이긴다
   ↓ 같으면
부피가 작은 쪽이 이긴다   (작은 존이 큰 존 안에 박힌 구조를 위해)
   ↓ 그래도 같으면
현재 존을 유지한다        (경계에서 덜덜 떨리지 않게)
```

세부 동작:

- 앰비언스는 **크로스페이드**한다. 단, 새 존이 같은 이벤트면 **끊지 않는다** (마을 존이 여러 개로 쪼개져 있어도 소리가 끊기지 않는다)
- 뱅크는 **새 것을 먼저 Acquire하고 이전 것을 나중에 Release한다** — 두 존이 같은 뱅크를 쓰면 이동 중 언로드되지 않는다
- **뱅크가 아직 안 올라왔으면 앰비언스를 보류**(`IsAmbiencePending`)했다가, 로드된 뒤의 Update에서 재생한다. 보류 중에 존을 벗어나면 재생하지 않는다

---

## 5. 발소리

`FootstepAudio`. 기본값은 이벤트 `Play_Footstep`, 스위치 그룹 `Footstep_Surface`, 기본 재질 `Grass`, 뱅크 `Player`.

```
애니메이션 이벤트 OnFootstep
      ↓
FootstepEvents.sound.Play(발 위치)
      ↓
발 위에서 아래로 레이캐스트 (probeHeight 0.5, probeDistance 1.5)
      ↓
가장 가까운 FootstepSurface 를 찾는다 (부모의 것도 인식)
      ↓
재질이 바뀐 경우에만 SetSwitch → PostEvent
```

Wwise 쪽 `Play_Footstep`은 두 개를 함께 재생한다.

| 대상 | 내용 |
|---|---|
| Switch Container `Footstep` (`Footstep_Surface`) | `Grass` 3개, `Dirt` 3개, `Wood` 8개(실내 바닥). Random, 피치·볼륨을 조금씩 흔든다 |
| Blend Container `Footstep_Weather` | 날씨 층. `Footstep_Snow` 8개(`Snow_Cover`로 커짐), `Footstep_Wet` 8개(`Ground_Wetness`로 커지고 눈이 쌓이면 줄어듦). 실내(`Player_Indoor` 1)에서는 끈다 |

실내 방 바닥에는 배치 도구(`VillageInteriors`)가 `FootstepSurface`를 `Wood`로 붙인다.

### 문 여닫는 소리

`DoorSounds`(IAudioClient)는 `DoorInteractor`가 플레이어에 붙인다. 뱅크는 발소리와 같은 `Player`다.
E로 문을 쓰면 출발할 때 `Play_Door_Open`을 내고, 화면이 검게 덮인 동안 반대편 문 앞으로 옮긴 뒤 `Play_Door_Close`를 낸다.
소리는 플레이어 오브젝트에서 내므로 발소리처럼 존 리버브를 받는다. 뱅크가 로딩 중이면 건너뛰고, 없으면 로그 한 줄 뒤 꺼진다.

Wwise 쪽: Random Container `Door_Open`(2개)·`Door_Close`(4개). 2D, `SFX` 버스, -3 dB, 피치 ±100센트·볼륨 ±1 dB 흔들기. 음원은 Kenney "RPG Audio"(CC0).

- 재질이 같으면 `SetSwitch`를 생략한다 (매 걸음 보내지 않는다)
- **뱅크가 아직 로딩 중이면 그 걸음은 건너뛴다**
- `FootstepSurface`가 없는 콜라이더는 무시한다

존 리버브가 발소리에 걸리려면 **`AudioZoneListener`와 `FootstepAudio`가 같은 GameObject**에 있어야 한다.
Wwise에서 Aux Send는 emitter 단위이기 때문이다. 배치 도구가 둘 다 플레이어 루트에 붙이는 이유다.

---

## 6. 볼륨 설정

`VolumeSettings`. 채널 4개(`Master`, `Ambience`, `Sfx`, `Music`), 값은 **0~100 정수**. `Music`은 패키지 1.3.0에서 enum 맨 뒤에 붙였다(기존 값·저장 키 그대로).

```
VolumeChannel.Master   → RTPC "Volume_Master"
VolumeChannel.Ambience → RTPC "Volume_Ambience"
VolumeChannel.Sfx      → RTPC "Volume_SFX"
VolumeChannel.Music    → RTPC "Volume_Music"
```

- 저장은 `IVolumeStore`. 기본 구현 `PlayerPrefsVolumeStore`의 키는 `Audio.Volume.{채널}`
- `Bind(IAudioService)` 시 전 채널 값을 한꺼번에 전송한다. **Bind 전에 바꾼 값도 그때 반영된다**
- `Set`은 clamp → 저장 → 적용 → `Changed` 이벤트 순. 같은 값이면 아무것도 하지 않는다
- 서비스가 없어도 값 저장과 UI는 동작한다 (일시정지 메뉴가 Wwise 없이도 열린다)

일시정지 메뉴(`PauseMenu`)가 `IAudioClient`로 이걸 쓴다. UI 요소명은 `volume-master`, `volume-music`, `volume-ambience`, `volume-sfx`(화면 순서: 전체·음악·환경음·효과음).

Wwise 쪽: RTPC 범위 0~100, 각각 `Main Audio Bus` / `Ambience` / `SFX` / `Music`의 Bus Volume에 연결(0 → -96 dB, 25 → -12, 50 → -6, 100 → 0 dB).

### 일시정지

두 겹으로 처리한다. `PauseMenu`가 `GamePause.Changed`를 받아 둘을 함께 보낸다.

| 층 | 하는 일 |
|---|---|
| `IAudioService.SetPaused(true/false)` (패키지 1.2.0) | `PostEvent`로 낸 소리를 **멈춘 자리에서 세웠다가 이어서** 재생한다. 멈춘 동안 새로 낸 소리도 바로 멈춘 상태가 된다 |
| RTPC `Game_Paused` 1 / 0 | Wwise에서 `SFX` 버스는 -96 dB(끔), `Ambience` 버스(날씨 포함)는 -10 dB, `Music` 버스는 -8 dB로 낮춘다. Slew Rate 4/초라 0.25초에 걸쳐 바뀐다 |

일시정지를 따르지 않아야 하는 소리는 `PostEventIgnoringPause`로 낸다. 오디오 존 앰비언스(메뉴에서 볼륨을 바꾸면 바로 들려야 한다)와 메뉴 소리가 그렇다.
볼륨 RTPC와 `Game_Paused`는 같은 버스 볼륨에 걸려 있어 둘이 더해진다. 그래서 멈춘 상태에서 볼륨을 바꿔도 바로 들린다.

Wwise 구현은 재생 ID마다 `ExecuteActionOnPlayingID`로 Pause/Resume하고, `AK_EndOfEvent` 콜백으로 끝난 재생을 장부(`PausablePlaybacks`, 엔진 무관)에서 뺀다.
엔진 전체 `Suspend`는 쓰지 않는다. Wwise 통합이 창 포커스가 돌아올 때 `WakeupFromSuspend`로 풀어 버리기 때문이다.

게임 쪽 `GamePause`는 **소유자**별로 멈춤을 건다. UI 스택 연결(`DemoUIRouting`)은 열린 화면 중 하나라도 일시정지를 원하면 자기 이름으로 멈춤을 걸고, 다른 시스템의 멈춤은 건드리지 않는다. 모든 소유자가 풀어야 재개된다. 타이틀로 나갈 때는 `GamePause.ResumeAll()`로 한 번에 푼다.

## 6-1. 날씨 소리

`WeatherDirector`(IAudioClient)가 만든 `WeatherAudio`가 Wwise에 값만 보낸다. 소리를 어떻게 바꿀지는 Wwise가 정한다.

| Unity가 보내는 것 | Wwise 쪽 |
|---|---|
| 뱅크 `Weather` | 아래 두 이벤트와 음원 |
| `Play_Weather` (시작 시 1회, 끝날 때 2초 페이드 아웃) | Blend Container `Weather_Loop` = 비 루프 + 바람 루프 + 돌풍(Random, Continuous, 2.5초 간격) |
| `Rain_Intensity` 0~100 | 비 루프 볼륨 (0 → 무음, 25 → -14, 100 → 0 dB) |
| `Wind_Intensity` 0~100 | 바람 루프 볼륨, 돌풍은 40 이상에서만 들림 |
| `Play_Thunder` + `Thunder_Distance` km | 천둥 3종 Random. 거리에 따라 볼륨(10 km → -24 dB)과 Low-pass |
| `Snow_Cover` 0~100 | 풀·흙 발소리 볼륨 0 / -5 / -12 dB, Low-pass 0 / 15 / 35 (0·40·100에서). 눈 밟는 층은 -96 → 0 dB로 커지고, 젖은 땅 층은 70 이상에서 꺼진다 |
| `Ground_Wetness` 0~100 | 숲 앰비언스(새소리) 0 → -8 dB(비가 오면 새가 줄어든다). 젖은 땅 발소리 층 -96 → 0 dB |
| `Time_Of_Day` 0~24 | 숲은 밤(20:30~04:30) -12 dB, 마을은 밤(22~05시) -10 dB. 해 뜰 녘·질 녘에 서서히 바뀐다 |
| State `Season`, `Weather` | Init에 정의만 있다. 계절별 음원이 생기면 연결한다 |

### 실내 (`Player_Indoor`)

`ShelterAudio`가 플레이어가 실내 방(`InteriorRoom`) 안에 있으면 RTPC `Player_Indoor` 1, 바깥이면 0을 보낸다. 값이 바뀔 때만 보낸다.
위치로만 판단하므로 문으로 들어왔든 실내에서 저장을 불러왔든 같다. `DoorInteractor`가 없으면 붙인다.

| Wwise 대상 | 실내(1)일 때 |
|---|---|
| `Ambience` 버스 | 볼륨 -6 dB, Low-pass 40. 바깥 앰비언스·날씨가 벽 너머처럼 들린다 |
| `Weather` 버스(`Ambience` 아래) | 추가로 -3 dB |
| `Footstep_Weather` | -96 dB(눈·젖은 땅 발소리 끔) |

전환은 RTPC Slew(약 0.3초)로 부드럽게 바뀐다.

날씨 오브젝트는 `Weather` 버스(`Ambience` 아래)로 나가므로 환경음 볼륨을 따른다. 천둥은 번개 거리 ÷ 소리 속도만큼 늦게 재생된다(Unity 쪽 계산).
뱅크가 레지스트리에 없으면 `WeatherAudio`는 경고 한 번 뒤 아무것도 보내지 않는다(`Silenced`).

## 6-2. 메뉴 소리

`UiSounds`(IAudioClient)가 뱅크 `UI`를 잡고 `Play_UI_Move`(이동·마우스 올림) / `Play_UI_Confirm`(클릭·결정) / `Play_UI_Back`(돌아가기)을 보낸다.
버튼마다 달지 않고 화면 루트에서 이벤트를 받는다(`UiSoundHooks`). 클래스 `ui-back`이 붙은 버튼과 Esc·B는 돌아가기 소리.
`PauseMenu`·`TitleMenu`가 Awake에서 없으면 붙인다. 음원은 ffmpeg로 합성한 짧은 사인 톤(`Originals/SFX/UI/`)이다.

일시정지 메뉴 안에서도 소리가 나야 하므로 `PostEventIgnoringPause`로 보낸다.

Wwise 쪽: `UI` 버스(`Main Audio Bus` 바로 아래)라 일시정지 덕킹(SFX·Ambience)을 받지 않고 전체 볼륨만 따른다. `UI_Move`는 연타에 대비해 인스턴스 2개 제한.

타이틀 씬에도 Wwise(WwiseGlobal·부트스트랩·리스너)가 있다. 레지스트리는 커밋되는 `Assets/Demo/Audio/WwiseBankRegistry.asset`.
`TitleMenu`가 숲 앰비언스(`Amb_Forest`)를 배경으로 틀고, 게임을 시작하면 페이드 아웃(0.3초)한 뒤 씬을 바꾼다.

### 배경음악

`BackgroundMusic`(IAudioClient)이 뱅크 `Music`을 잡고, 올라오면 반복곡 이벤트를 한 번 튼다. `TitleMenu`는 `Play_Music_Title`, 게임 씬(마을·CoopTest)의 `PauseMenu`는 `Play_Music_Village`로 Awake에서 붙인다.
씬을 떠날 때(새 게임·이어하기, '타이틀로') `FadeOut`으로 0.6초에 걸쳐 줄이고 다시 틀지 않는다.
일시정지 메뉴에서도 곡이 이어져야 하므로 `PostEventIgnoringPause`로 낸다. 멈춘 동안에는 `Game_Paused`가 `Music` 버스를 -8 dB 낮춘다. 같이 하기에서는 각자 자기 PC에서 튼다(동기화하지 않음).

Wwise 쪽: `Music` 버스(`Main Audio Bus` 아래, `Volume_Music`·`Game_Paused`), 묶음 `Music`(Vorbis Quality Medium)에 반복 Sound `Music_Title`·`Music_Village`(-4 dB). 이벤트는 1.5초 페이드 인.
음원은 `tools/music_synth.py`로 합성한 **임시곡**이다(`Originals/SFX/Music/`, 약 -16 LUFS). 다른 곡으로 바꿀 때는 같은 이름 wav로 덮어쓰고 뱅크를 다시 생성한다.

### NPC 대사 소리

`NpcVoice`(IAudioClient)는 `NpcDialogueView`가 같은 오브젝트에 붙인다. 뱅크는 메뉴 소리와 같은 `UI`다.
대사가 한 글자씩 나올 때 새로 나온 글자에 글자·숫자가 있으면 `Play_Npc_Voice`를 낸다. 공백·문장부호만 나왔으면 조용하다.
소리 사이는 최소 0.075초라 1초에 40글자가 나와도 13번쯤만 난다(`VoiceBlipPacer`). 눌러서 한 줄을 한 번에 다 보여 줄 때와 게임이 멈춰 있을 때는 내지 않는다.
내기 직전 말하는 사람의 목소리 높이를 RTPC `Voice_Pitch`(-12~12반음)로 보낸다. 높이는 `NpcTalker.VoiceSemitones`다. 기본값은 이름별 표(`DefaultVoiceSemitones`)에서 고르고, 인스펙터에서 바꿀 수 있다. 덕배 아저씨 -5, 순덕 할머니 -3, 뭉게 -1, 준 +1, 로즈 +3, 콩이 +6.

Wwise 쪽: `UI` 묶음 아래 Random Container `Npc_Voice`(3개, Shuffle). -8 dB, 피치 ±60센트·볼륨 ±1.5 dB 흔들기, 인스턴스 2개 제한. `Voice_Pitch`가 피치 -1200~1200센트를 움직인다. 음원은 numpy로 합성한 '아·오·에' 짧은 소리(`Originals/SFX/Voice/`)다.

## 6-3. 목장 울음

`PastureArea`가 스스로 `PastureSounds`를 붙인다(씬을 다시 만들 필요 없음). 뱅크 `Pasture`, 이벤트 `Play_Sheep_Baa`.

- 동물마다 6~15초 간격으로 그 동물 위치에서 운다. 처음 타이머를 무작위로 깔아 서로 어긋나게 시작한다
- 다른 동물이 1.2초 안에 울었으면 차례를 조금 미룬다(겹쳐 울지 않게)
- 울기 직전 그 동물에 RTPC `Bleat_Pitch`(-12~12반음)를 보낸다. 이름에 `Goat`가 들어가면 +4, 양은 0(인스펙터에서 조정)
- 뱅크가 레지스트리에 없으면 조용히 꺼진다

Wwise 쪽: Random Container `Sheep_Baa`(3D, 피치·볼륨 흔들기), 감쇠 `Sheep_25m`. 음원은 CC0 녹음 하나를 원래·3반음 위·2반음 아래로 만든 3개다.

## 6-4. Wwise 프로젝트 작업

- 위치: `SandBox/HelloWorld_WwiseProject`. Wwise 2026.1.5 Build 9357, Unity 통합 2026.1.5.4494.
- 통합을 업그레이드할 때는 Unity 에디터를 닫고, **git이 PATH에 있어야 한다**(UniTask·MapTool·Audio·Wwise Addressables가 git URL 패키지).
- 뱅크 생성: Wwise에서 Generate SoundBanks(Windows) 또는 `WwiseConsole generate-soundbank <wproj> --platform Windows`. 결과는 `Assets/WwiseData/Bank/Windows/`에 바로 써지고, 이 폴더는 커밋한다(Wwise 없이 클론해도 소리가 나게).
- 음원은 `Originals/SFX/`(날씨는 `Weather/`, 메뉴는 `UI/`). 같은 이름으로 덮어쓰면 이벤트·코드 변경 없이 교체된다. 출처와 변환 내역은 `Originals/SFX/CREDITS.txt`에 적는다. 앰비언스·날씨는 Vorbis Quality Medium으로 변환한다.
- 이름을 바꾸거나 추가했으면 뱅크를 다시 생성한 뒤 두 이름 검사 메뉴를 돌린다(8장).

---

## 7. 초기화 순서 — 누가 언제 켜지는가

```
[씬 로드]
   │
   ├─ WwiseGlobal (AkInitializer + InitBankHolder)
   │     └ Wwise 엔진 초기화, Init 뱅크 로드   ← Wwise 통합의 몫
   │
   ├─ WwiseAudioBootstrap.Awake()   [DefaultExecutionOrder(-100)]
   │     ├ new WwiseAudioService()
   │     └ registry 가 있으면 WwiseSoundBankBackend + SoundBankManager 생성
   │
   ├─ WwiseAudioBootstrap.Start()
   │     └ 씬의 모든 IAudioClient 를 찾아 Initialize(service, banks)
   │          (비활성 오브젝트도 포함)
   │
   ├─ 매 프레임 Update()
   │     └ backend.Tick()  →  banks.Tick()
   │          로드 완료 감시 + 지연 언로드
   │
   └─ OnDestroy()
         └ banks.Dispose() (전부 언로드) + service.Dispose()
```

### `IAudioClient` 규약

```csharp
public interface IAudioClient
{
    void Initialize(IAudioService service, SoundBankManager banks);
}
```

**`Initialize` 전에는 아무 소리도 내지 않아야 한다.**

`Initialize`는 bootstrap의 `Start`에서 불린다. 따라서 **각 컴포넌트의 `Awake`/`OnEnable` 시점에는 아직 서비스가 없다.**
`DefaultExecutionOrder(-100)`이 보장하는 것은 bootstrap이 먼저 돈다는 것뿐이다.

현재 구현체: `AudioZoneListener`, `FootstepAudio`, `PauseMenu`, `WeatherDirector`.

> `Start` 이후에 생성된 오브젝트는 자동으로 연결되지 않는다. `bootstrap.Initialize(client)`를 직접 불러야 한다.

레지스트리가 없으면 bootstrap이 경고를 내고 `banks`는 null이 된다. **이벤트 재생만 동작하고 뱅크 관리는 죽는다.**

---

## 8. 씬에 배치하기

메뉴: `Tools/Demo/마을 데모 오디오 배치`

**멱등하다** — 이미 있는 것은 건드리지 않으므로 몇 번 눌러도 안전하다.

하는 일:

1. `WwiseBankRegistry` 확보 (없으면 생성, 매번 뱅크 재수집)
2. `WwiseGlobal` 루트 — `AkInitializer` + `InitBankHolder`
   - `InitBank` 참조가 비어 있으면 찾아서 직렬화한다. **에디터에서는 자동으로 찾지만 빌드에는 직렬화된 참조가 필요하다**
3. `Audio` 루트 — `WwiseAudioBootstrap`에 레지스트리 연결
4. `MainCamera` 태그 카메라에 `AkAudioListener` (`isDefaultListener = true`)
5. 플레이어 루트에 `AudioZoneListener` + `FootstepAudio`
6. 플레이어 하위의 모든 `FootstepEvents.Sound`를 연결
7. 지형 재질 — `Ground` → `Grass`, `RoadBed` → `MeshCollider` + `Dirt`

"마을 데모 맵 생성"과 "마을 데모 플레이어 배치"도 내부적으로 이 단계를 호출한다.

### 이름 검증과 빌드 게이트

메뉴: `Tools/Audio/Wwise 이름 검사`. 빌드할 때는 자동으로 실행된다.

이름이 틀리면 컴파일 오류도 예외도 없이 소리만 나지 않는다. 그래서 게임이 쓰는 이름을 **Wwise가 뱅크와 함께 생성하는 `SoundbanksInfo.json`**과 대조한다. 이 파일에는 실제로 뱅크에 들어간 이름만 있으므로, 런타임이 쓸 수 있는 이름과 정확히 같다. 이 파일은 Wwise에서 뱅크를 다시 생성할 때마다 갱신된다.

| 검사 대상 | 어디서 모으나 |
|---|---|
| 앰비언스 이벤트, 리버브 Aux 버스, 뱅크 | 모든 `AudioZoneProfile` 에셋 |
| 볼륨 RTPC | `VolumeSettings`의 채널 4개 |
| 발소리 이벤트, Switch 그룹, 기본 표면, 뱅크 | 프리팹과 씬의 `FootstepAudio` |
| 표면 Switch 값 | 프리팹과 씬의 `FootstepSurface` (같은 오브젝트에 `FootstepAudio`가 없으면 그룹은 `Footstep_Surface`로 본다) |

| 심각도 | 종류 | 이유 |
|---|---|---|
| **오류** (빌드 실패) | 이벤트, 뱅크, Aux 버스 | 소리가 아예 나지 않는다 |
| 경고 | RTPC, Switch 그룹, Switch 값 | 기본값으로 동작은 한다 |

- Wwise는 이름을 소문자로 해시하므로 **대소문자 차이는 문제로 보지 않는다.**
- 오타에는 가장 가까운 이름을 제안한다(`'Play_Amb_Forrest' … 'Play_Amb_Forest'을(를) 말한 건가요?`).
- 빌드 게이트(`WwiseNameBuildGate`)는 빌드 시작 시 에셋을 검사하고, 씬은 **빌드에 들어가는 씬이 처리될 때 그 씬만** 검사한다. 플레이 모드 진입에서는 돌지 않는다.
- `SoundbanksInfo.json`이 없으면(뱅크를 아직 생성하지 않음) 기준이 없으므로 경고만 남기고 빌드를 통과시킨다.
- 메뉴는 **열려 있는 씬만** 검사한다. 프리팹 검사는 `Assets`의 프리팹을 전부 읽으므로 프로젝트가 커지면 느려질 수 있다.

첫 실행 결과(이름 17개): 오류 0, 경고 3. **볼륨 RTPC 3개가 Wwise 프로젝트에 없었다.** 볼륨 슬라이더는 저장되고 움직였지만 실제 소리에는 영향이 없었다. 이후 Wwise에 만들어 버스 볼륨에 연결했다(6장).

### 날씨·일시정지 이름 검사 (프로젝트)

패키지 검사기는 날씨와 일시정지 이름을 모른다. 그래서 `ProjectAudioNameCheck`(Demo.Editor)가 같은 규칙으로 따로 검사한다.
메뉴 `Tools/Audio/날씨·일시정지 이름 검사`, 빌드할 때는 빌드 씬마다 자동으로 돈다.

- 대상: 씬의 `WeatherDirector`(뱅크, 이벤트 2, RTPC 6)와 `PauseMenu`(`Game_Paused`). 씬에 없으면 코드 기본값.
- 그 뒤에 더한 것: `UiSounds`(UI 뱅크·이벤트 3), `TitleMenu`(배경 앰비언스), `ShelterAudio`(`Player_Indoor`), `DoorSounds`(`Player` 뱅크, 문 이벤트 2), `NpcVoice`(`UI` 뱅크, `Play_Npc_Voice`, `Voice_Pitch`), 목장이 있는 씬의 `PastureSounds`(뱅크 `Pasture`, `Play_Sheep_Baa`, `Bleat_Pitch`), `TitleMenu`·`PauseMenu`가 붙이는 `BackgroundMusic`(뱅크 `Music`, `Play_Music_Title`·`Play_Music_Village`).
- 심각도는 패키지 규칙과 같다. 이벤트·뱅크가 없으면 오류(빌드 실패), RTPC·State가 없으면 경고.
- 패키지 검증기에는 State 종류가 없어서, State 그룹과 값(`Season`·`WeatherKind` enum 이름)은 `SoundbanksInfo.json`의 `StateGroups`를 직접 읽어 검사한다(경고).
- EditMode 테스트 `RealBanks_HaveEveryWeatherAndPauseName`이 실제 뱅크 기준으로 이름 10개와 State가 모두 있는지 확인한다.

---

## 9. 테스트

### 코어 — EditMode 79개, Wwise 없이 돈다

| 파일 | 개수 | 검증 |
|---|---|---|
| `ZoneTrackerTests` | 20 | 존 전환 규칙 전부 |
| `AudioNameValidatorTests` | 14 | 이름 대조, 대소문자 무시, 오타 제안, 심각도, Switch 그룹별 검사 |
| `SoundBankManagerTests` | 13 | 참조 카운트, 지연 언로드, 실패 처리, 진단 읽기 API |
| `PausablePlaybacksTests` | 7 | 일시정지 장부: 멈춘 동안 낸 소리, 끝난 재생 빼기, 같은 값 반복 |
| `FootstepAudioTests` | 11 | 레이캐스트 판정, 스위치 생략, 뱅크 대기 |
| `VolumeSettingsTests` | 8 | clamp, 저장, Bind 타이밍 |
| `BankChurnTests` | 4 | 존 왕복 시 뱅크 로드 횟수 계측 (아래 표) |
| `AudioZoneDebugDrawTests` | 2 | |

`FakeAudioService`, `FakeSoundBankBackend`, `MemoryVolumeStore`를 끼워 Wwise 없이 전부 검증한다.

`BankChurnTests`는 마을 존(뱅크 `Amb_Village`)과 숲 존(뱅크 `Amb_Forest`)을 10회 왕복하는 시나리오다. 지연 언로드 값을 바꾸면 이 수치가 바뀌어 테스트가 깨진다.

| 언로드 지연 | 존 체류 | 뱅크 로드 | 언로드 | 최대 상주 뱅크 |
|---|---|---|---|---|
| 0초 | 3초 | 21 | 20 | 1 |
| 10초 (기본) | 3초 | 2 | 0 | 2 |
| 10초 (기본) | 30초 | 21 | 20 | 1 |

짧게 오갈 때는 로드가 90% 줄고 뱅크 하나를 더 들고 있다. 지연보다 오래 머물면 지연이 없는 경우와 같다.

### Wwise 에디터 — EditMode 6개

`SoundbanksInfoReaderTests`: `SoundbanksInfo.json`에서 종류별 이름 읽기, 미디어 파일명을 이벤트로 오인하지 않기, 여러 플랫폼 파일 합치기, 비었거나 일부만 있는 JSON.

### Wwise — PlayMode 통합 테스트 5개

실제 엔진과 실제 뱅크로 돈다. 귀로 확인할 수는 없으니 **엔진이 요청을 받아들였는지**를 본다.
이벤트·뱅크 이름은 `HelloWorld_WwiseProject`와 일치해야 한다.

| 테스트 | 확인 |
|---|---|
| `Registry_HasProjectBanks` | `Amb_Village`·`Amb_Forest`·`Player`가 있고 Init은 없다 |
| `ZoneEnter_WaitsForBank_PlaysAmbience_AndUnloadsAfterExit` | 보류 → 로드 → 재생 → 퇴장 후 언로드 전 과정 |
| `Footstep_SwitchAndAuxSend_PostsEvent` | 스위치 + Aux Send + 이벤트 |
| `Pause_HoldsFootstep_UntilResume_ThenEndCallbackForgetsIt` | 일시정지 중 발소리가 멈췄다가 재개 후 끝나면 장부에서 빠진다 |
| `UnknownBank_ThrowsWithoutTouchingEngine` | 모르는 뱅크는 엔진을 건드리지 않고 예외 |

---

## 10. 자주 하는 실수

| 증상 | 원인 |
|---|---|
| 아무 소리도 안 난다 | `WwiseAudioBootstrap`이 씬에 없거나 `bankRegistry`가 비었다 |
| 뱅크가 안 내려간다 | `Update`에서 `Tick()`이 안 돌고 있다 (bootstrap이 비활성) |
| `Awake`에서 소리를 냈는데 무시된다 | `Initialize`는 `Start`에 온다. `IAudioClient`를 구현해서 거기서 시작하라 |
| 존 리버브가 발소리에 안 걸린다 | `AudioZoneListener`와 `FootstepAudio`가 다른 GameObject에 있다 |
| 이름을 고쳤는데 조용하다 | Wwise 프로젝트 이름과 불일치. `Tools/Audio/Wwise 이름 검사`를 돌려라. Wwise에서 이름을 바꿨다면 뱅크를 다시 생성해야 검사 기준도 바뀐다 |
| 빌드가 "Wwise 이름 오류"로 실패한다 | 콘솔 목록의 에셋·씬에서 이름을 고친다. 제안된 이름이 있으면 대개 오타다 |
| 동적 생성한 오브젝트가 소리를 안 낸다 | `Start` 이후 생성분은 `bootstrap.Initialize(client)`를 직접 불러야 한다 |
| 빌드에서만 Init 뱅크가 없다 | `InitBankHolder.InitBank` 직렬화 참조가 비었다. 배치 메뉴를 다시 돌려라 |
| `Audio.Wwise`가 통째로 사라졌다 | `com.audiokinetic.wwise.addressables`가 빠져서 `KMJ_WWISE`가 정의되지 않았다 |
| 날씨가 조용하다 | 콘솔에 "날씨 뱅크를 올리지 못해" 경고가 있으면 레지스트리에 `Weather`가 없다. 뱅크 생성 후 Unity로 돌아오면 자동 등록된다 |
| 레지스트리에 `Reverb_*` 뱅크가 생겼다 | Wwise 프로젝트의 Auto-defined SoundBanks가 다시 켜졌다(통합 업그레이드 후 흔함). 끄고 뱅크를 다시 생성한다 |

---

## 부록: 미해결 / 확인 필요

- **소리를 귀로 확인하지 않았다.** 데모 에셋이 없는 환경에서 작업해 날씨·일시정지·실내·마을 앰비언스 믹스는 LUFS와 RTPC 커브 수치로만 맞췄다. 데모 씬에서 들어 보고 조정한다.
- State `Season`, `Weather`는 정의만 있고 아무 소리도 바꾸지 않는다. (RTPC `Ground_Wetness`·`Snow_Cover`·`Time_Of_Day`는 연결됐다 — 5장, 6-1장)
- 발소리 `Grass`·`Dirt`는 3개씩뿐이고(`Wood`·눈·젖은 땅은 8개씩), `Dirt`는 실제로 돌길(콘크리트) 소리다.
- 염소는 양 울음을 4반음 올려 쓴다. 따로 녹음한 음원이 없다.
- 소리가 없는 동작: 옷장 열기·옷 갈아입기.
- 배경음악 두 곡은 합성 임시곡이고 귀로 들어 보지 않았다(LUFS·피크·반복 이음매만 수치로 확인). 실내·대화 중 음악을 줄이는 처리는 없다.
- `LoadBanksAsynchronously`(`WwiseRuntimeSettings.json`)가 Addressables 경로에 영향을 주는지 확인하지 않았다.
- `AudioZoneProfile`의 Wwise 이름 피커는 미구현이다. 이름 오류는 검사 메뉴와 빌드 게이트로 잡는다.
- 존 프로필이 씬의 `AudioZone`으로 구워지는 경로는 MapTool 쪽이다 — [maptool.md](maptool.md).
