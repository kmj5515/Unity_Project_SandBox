# 같이 하기 (Netcode for GameObjects)

> 대상 독자: 이 프로젝트에 새로 합류한 유니티 개발자.
> 한 마을을 최대 4명이 같이 걷는 협동 모드다. **각자 자기 몸은 자기가 움직이고, 세계(날씨·NPC·동물)는 호스트가 정한다.**

- 위치: `SandBox/Assets/Demo/Net/` (어셈블리 `Demo.Net`), 게임 쪽 접점 `SandBox/Assets/Demo/Runtime/Net/`
- 패키지: Netcode for GameObjects 2.14.0, Unity Transport, Multiplayer Play Mode 2.0.2(에디터 시험용)
- 프로토콜: `sandbox-coop/2` · 기본 포트 7777 · 최대 4명 · 틱 30

---

## 1. 한눈에 보기

```
            호스트 (서버 + 플레이어 1)                      참가자 (플레이어 2~4)
 ┌──────────────────────────────────────┐        ┌──────────────────────────────────┐
 │ NetWorld   씬 이름          ─────────┼──────▶ │ 같은 씬을 SceneTransition으로 연다 │
 │ NetWeather 날씨·계절·시각    ─────────┼──────▶ │ WeatherDirector.IsFollower        │
 │ NetAmbient NPC·동물 위치 0.2초 ───────┼──────▶ │ AmbientSync.IsFollower (따라가기) │
 │ NetPlayer  내 위치·옷·대화 중 NPC ◀──┼──────▶ │ NetPlayer  내 위치·옷·대화 중 NPC │
 └──────────────────────────────────────┘        └──────────────────────────────────┘
      저장은 호스트만 한다                              저장하지 않는다(옷은 내 모습 파일)
```

| 무엇 | 누가 쓰나 | 전송 |
|---|---|---|
| 플레이어 위치·방향·걷기 정도 (`PlayerPose`) | 주인 | NetworkVariable, 최소 0.05초 간격, 바뀔 때만 |
| 옷차림 (DressPreset JSON) | 주인 | NetworkVariable `FixedString4096Bytes` |
| 대화 중인 NPC 번호 (`talkingTo`) | 주인 | NetworkVariable `short` (-1 = 없음) |
| 자리 번호 (`slot`) | 호스트 | NetworkVariable |
| 게임 씬 이름 (`NetWorld`) | 호스트 | NetworkVariable |
| 날씨·계절·시각 (`NetWeather`) | 호스트 | NetworkVariable, 큰 변화는 즉시·나머지 0.5초 |
| 번개 | 호스트 | 신뢰 RPC |
| NPC·동물 위치·동작 (`NetAmbient`) | 호스트 | **비신뢰** RPC 0.2초마다 |

## 2. 어셈블리 구조

```
Demo (게임)                         Demo.Net (Netcode)
  NetSession ◀── ICoopLauncher ──── NgoCoopLauncher   BeforeSceneLoad에 스스로 등록
  CoopCommandLine                   NetWorld · NetPlayer · NetWeather · NetAmbient
  TitleMenu · PauseMenu             RemoteAvatar · NameTagOverlay · CoopAudioRelay
```

- 게임 코드는 Netcode를 모른다. `NetSession`(모드·끊김 이유)과 `ICoopLauncher`(HostAsync / JoinAsync / Leave)만 본다.
  `Demo.Net`이 빠진 빌드에서는 런처가 등록되지 않아 타이틀의 '같이 하기'가 숨는다.
- 반대 방향 연결(NPC가 원격 플레이어를 피하기, 원격 대화 상태 표시)은 게임 쪽 정적 지점으로 한다:
  `PlayerPresence.AddRemote`, `AmbientSync.IsFollower`, `NpcTalker.SetRemoteListener`.
- `Demo.Net`은 Wwise 어셈블리를 참조하지 않는다. 원격 아바타 발소리는 `CoopAudioRelay`가 씬의 오디오 서비스를 이어 준다(소리 자체는 네트워크로 보내지 않는다).

## 3. 세션 흐름

**씬 관리는 끈다** (`EnableSceneManagement = false`). 각자 `SceneTransition`으로 씬을 열고(로딩 그림·팁·게이트를 그대로 쓰려고),
네트워크 오브젝트는 `DontDestroyOnLoad`로 씬을 넘는다. 호스트는 `NetWorld`에 열 씬 이름을 싣는다.

| 단계 | 동작 |
|---|---|
| 방 열기 | `StartHost` → `NetWorld` 스폰 → 호스트 모드. 타이틀의 '이어서'는 저장으로, '새 게임'은 새로 연다 |
| 참가 | 주소 `host[:port]`(비우면 127.0.0.1:7777)로 접속. `NetWorld`의 씬 이름을 받으면 성공, **10초** 안에 못 받으면 실패 |
| 승인 | 프로토콜 이름이 다르면 "게임 버전이 달라…", 4명이 차면 "방이 가득 찼습니다". 이유는 참가자 화면에 뜬다 |
| 씬 없음 | 호스트의 씬이 내 빌드에 없으면 바로 나가고 알린다 |
| 끊김 | 서버 정지·전송 오류·강제 퇴장 → `NetSession.ReportDisconnected` → `CoopDisconnectWatcher`가 타이틀로, 타이틀이 이유를 한 번 보여 준다 |
| 나가기 | 일시정지 메뉴 '타이틀로'. 호스트가 나가면 방이 닫히고 참가자는 끊김 처리 |

같이 하는 중에는 일시정지 메뉴를 열어도 **시간이 멈추지 않는다** (`GamePause`).

## 4. 무엇을 어떻게 맞추나

### 4.1 플레이어: 주인 권한 + 보간 + 순간이동 감지

`PlayerPose` = Present · Position · Yaw · Speed(0~20단계) · Warp (약 19바이트).

- 보내는 쪽(`PlayerSync`): 0.05초가 지났고 **1cm·1도 넘게** 바뀌었거나 걷기 단계가 바뀌었을 때만. 걷는 중 속도 값이 흔들려도 매 틱 보내지 않게 20단계로 자른다.
- 받는 쪽: `1 - exp(-14·dt)`로 위치는 Lerp, 방향은 Slerp. 프레임과 무관하게 같은 속도로 따라붙는다.
- **순간이동**: 한 프레임 이동이 `max(2m, 12m/s × dt × 2)`를 넘으면 `Warp`를 올린다. 받는 쪽은 Warp가 바뀌면 보간 없이 옮긴다.
  집 문(실내는 같은 씬 y = -60)이나 불러오기 뒤에 아바타가 땅을 뚫고 미끄러지지 않는 이유다.

### 4.2 아바타·이름표·자리

- 옷차림은 주인의 `DressPreset` JSON을 그대로 보낸다(4096바이트를 넘으면 안 보내고 기본 옷). 받는 쪽 `RemoteAvatar`는 다 입을 때까지 모델을 숨기고, 5초가 지나면 그냥 보인다. 새 옷이 오면 입던 로딩을 취소한다.
- 이름표는 머리 위 UI Toolkit. 자리 0은 "호스트", 나머지는 "플레이어 N", 자리마다 색 4가지. 들어오고 나갈 때 3초 알림.
- 참가자는 스폰 둘레 1.6m 고리에서 자리별 방향으로 비켜 선다(막히면 후보 6개까지).

### 4.3 날씨: 호스트 시계를 믿되 지연만큼 앞당긴다

`NetWeather`가 계절·날씨·시간 속도가 바뀌거나 시각이 흐름에서 1분 넘게 벗어나면 즉시, 그 밖에는 0.5초 주기로 값이 달라졌을 때만 보낸다.
참가자는 받은 시각을 **경과 시간만큼 앞당겨**(최대 1초까지만 믿는다) 쓴다. 참가자는 번개를 스스로 치지 않고, F2 날씨 관리자는 개발 빌드에서는 읽기 전용으로 열리고, 릴리스 빌드에서는 버튼째 숨는다(`WeatherAdminPanel.HideForFollower`).

### 4.4 NPC·동물: 호스트가 판단, 참가자는 따라가기

돌아다니는 콩이와 양·염소 6마리는 각자 무작위로 움직이므로 PC마다 판단하면 금방 어긋난다. 그래서 판단은 호스트만 한다.

- `NetAmbient`가 0.2초마다 `AmbientRpc(sceneName, frames)`를 **비신뢰**로 보낸다. 다음 프레임이 곧 덮어쓰니 놓쳐도 된다.
- `AmbientFrame` 14바이트 = X·Y·Z(int, cm) + Yaw(byte, 256단계) + Anim(byte). 7개면 한 번에 약 100바이트.
- 번호를 따로 주지 않는다. 대상은 **씬 계층 경로**(`scene:이름#형제순서/…`)로 정렬해서 모든 PC에서 순서가 같다. 씬 이름이나 개수가 다르면(아직 로딩 중 등) 버린다.
- 참가자는 `AmbientSync.IsFollower`가 켜져 스스로 판단하지 않고 `1 - exp(-10·dt)`로 따라간다. 3m 넘게 어긋나면 바로 옮긴다.
- 동물이 도망가고 콩이가 비켜 서는 판단은 `PlayerPresence`로 **원격 플레이어까지** 본다.

### 4.5 NPC 대화 상태

대사 문장은 각자 로컬에서 본다. 맞추는 것은 "누가 누구와 이야기 중인가"뿐이다.

- 주인이 대화를 열고 닫으면 `talkingTo`에 NPC 번호(`NpcTalker.IndexOf`, 같은 정렬 순서)를 쓴다.
- 받는 쪽은 그 NPC에 `SetRemoteListener`를 걸어 둔다. NPC는 멈추고(`IsBusy`) 말 거는 사람을 돌아본다. 아바타가 사라지면 함께 푼다.

### 4.6 맞추지 않는 것

| 항목 | 이유 |
|---|---|
| 저장 | 호스트만 저장한다(`NetSession.CanSaveWorld`). 참가자는 자동·종료 저장도 하지 않는다 |
| 대사 문장·대화창 | 각자 읽는 속도가 다르다 |
| 문 여닫기 | 각자 자기 몸만 옮긴다. 다른 사람은 순간이동(4.1)으로 보인다 |
| 소리 | 각자 로컬에서 낸다(원격 아바타 발소리 포함) |

## 5. 프리팹 만들기

`Tools/Demo/같이 하기 프리팹 만들기`가 코드로 세 프리팹을 다시 만든다.

| 프리팹 | 구성 |
|---|---|
| `Net/Prefabs/NetPlayer.prefab` | NetworkObject + NetPlayer |
| `Net/Prefabs/NetWorld.prefab` | NetworkObject + NetWorld + NetWeather + NetAmbient |
| `Net/Resources/CoopNetwork.prefab` | NetworkManager(틱 30, 씬 관리 끔, 승인 켬) + UnityTransport + CoopNetwork |

같은 경로에 덮어써서 GUID를 유지하고, 저장 뒤 `GlobalObjectIdHash`를 만들어 0이면 오류를 낸다.
**NetworkBehaviour를 추가했으면 빌더에도 넣고 다시 만든다.** 테스트 `Prefabs_HaveEverythingTheBuilderAdds`가 빠진 컴포넌트를 잡는다.

## 6. 시험하기

| 방법 | 쓰는 법 |
|---|---|
| 에디터 자동 시작 | `Tools/Demo/같이 하기 자동 시작 (에디터)` 체크 → Multiplayer Play Mode에서 플레이어를 켜고 Title 씬에서 Play. 메인 에디터는 방을 열고, 클론은 127.0.0.1로 참가(호스트가 늦으면 30초까지 2초 간격으로 다시 시도). 설정은 EditorPrefs라 클론도 같이 본다 |
| 시험 씬 | `Tools/Demo/같이 하기 시험 씬 만들기` → `Assets/Scenes/CoopTest.unity`. 마을 에셋 없이 바닥·상자·계단·캡슐 플레이어로 시험 |
| 시험 빌드 | `Tools/Demo/같이 하기 시험 빌드` → Addressables 빌드 후 `Builds/CoopTest/SandBox.exe`(개발 빌드). 릴리스는 `Tools/Demo/릴리스 빌드` → `Builds/Release/SandBox.exe` |
| 명령줄 | `-coopHost` · `-coopJoin [주소]` · `-gameScene 이름` · `-coopQuitAfter 초`. 예: `SandBox.exe -coopHost -gameScene CoopTest` |

창 여러 개를 띄워 확인할 것: 네 명 모두 들어오는가, 옷이 맞는가, 비가 모두에게 오는가, 양·콩이 자리가 같은가,
다른 사람이 다가가도 양이 도망가는가, 대화 중인 NPC가 모든 화면에서 멈추는가, 문을 드나들 때 아바타가 미끄러지지 않는가.

## 7. 테스트

EditMode 15 + PlayMode 4 (`Demo.Net.Tests`, `Demo.Net.PlayModeTests`), 게임 쪽 동기화 규칙은 `Demo.Tests`에 함께 있다.

| 무엇 | 예 |
|---|---|
| 프리팹 | 빌더가 넣는 컴포넌트가 프리팹에 다 있는가(NetWeather가 빠져 날씨가 안 맞던 버그를 고친 뒤 추가) |
| 포즈 | 속도 양자화, 순간이동 판정, 스폰 자리, 이름표 문구 |
| NPC·동물 | `AmbientFrame` 왕복(cm·방향 정밀도), 계층 경로 정렬, 원격 대화 상대가 있으면 NPC가 바쁜가 |
| 세션 (PlayMode) | 실제 NetworkManager로 방 열기·참가·거절·끊김 |

## 8. 자주 하는 실수

- **NetworkBehaviour를 추가하고 프리팹을 다시 만들지 않는다.** 에디터 단독 플레이에서는 티가 안 나고 같이 할 때만 안 맞는다(실제로 날씨가 그랬다).
- **같이 하는 중 시간이 멈춘다고 가정한다.** 일시정지 메뉴를 열어도 세계는 흐른다.
- **NPC·동물에 무작위 판단을 새로 넣으면서 `AmbientSync.IsFollower`를 확인하지 않는다.** 참가자 화면에서만 어긋난다.
- **동기화 대상 계층을 PC마다 다르게 만든다.** 런타임에 생성 순서가 달라지면 정렬 순서도 달라져 다른 동물을 따라간다.
- 호스트와 참가자는 **같은 빌드**여야 한다(프로토콜 이름과 `GlobalObjectIdHash`).

## 부록: 확인하지 못한 것

- 같은 PC(127.0.0.1) 밖, 실제 네트워크 지연·손실 환경에서는 시험하지 않았다.
- 시험 빌드(exe)는 2026-12-14에 한 PC에서 4개(`-coopHost` 1 + `-coopJoin` 3)로 접속·마을 입장·뱅크 로드까지 로그로 확인했다. 화면으로 동기화를 본 것은 Multiplayer Play Mode 4명에서다.
