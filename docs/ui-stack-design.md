# UI Stack 설계: 레이어 스택과 입력 라우팅

> 상태: 패키지 1.0.0 배포(`v1.0.0` 태그), 데모 이전 완료. 패키지 테스트는 EditMode 25개, PlayMode 13개이고 데모 연결 PlayMode 테스트가 3개다. **플레이로 확인하는 일은 남아 있다**([9장](#9-데모-이전)).
> 패키지: `com.kmj5515.uistack` (저장소 `unity-ui-stack`. Audio · MapTool과 같이 git URL과 태그로 배포)
> 참고: UE5 CommonUI의 Activatable Widget, Lyra의 `PrimaryGameLayout`

---

## 1. 왜 필요한가: 화면끼리 서로를 알고 있다

데모의 화면은 일시정지 메뉴와 옷 꾸미기 두 개뿐이다. 그런데도 이미 다섯 군데에서 "다른 화면이 열렸나"를 직접 확인한다.

| 코드 | 직접 확인하는 것 | 왜 필요했나 |
|---|---|---|
| `PauseMenu.DressHasEscape` | 꾸미기 화면이 열렸는지, 그리고 **직전 프레임에 열려 있었는지** | Esc가 두 곳에 묶여 있다. 같은 Esc로 꾸미기 화면이 먼저 닫히면 일시정지 메뉴가 바로 열려 버린다 |
| `PlayerOutfit.backScreen` | (PauseMenu와 **같은 Esc 키**를 따로 바인딩) | 꾸미기 화면의 뒤로가기 |
| `PlayerOutfit.OnOpenPressed` | 일시정지 중인지 | 일시정지 중에 C를 눌러 꾸미기 화면이 열리면 안 된다 |
| `QuarterViewCamera.Blocked` | 일시정지 중인지, 꾸미기 화면이 열렸는지 | 메뉴 위에서 휠이나 Q/E가 카메라를 돌리면 안 된다 |
| `PlayerMover.Blocked` | 꾸미기 화면이 열렸는지 | 꾸미기 중에 WASD로 캐릭터가 걸어가면 안 된다 |

문제는 세 가지다.
1. **화면이 늘수록 의존이 곱으로 는다.** 화면을 하나 더할 때마다 "이 화면이 열리면 무엇을 막나"를 여러 파일에 흩어서 적어야 한다.
2. **같은 키의 주인이 둘이다.** Esc를 누가 처리할지 정하는 규칙이 없다. 프레임 순서에 기대는 꼼수(`dressOpenLastFrame`)로 버틴다.
3. **화면의 성격이 화면이 아니라 확인하는 쪽에 적혀 있다.** "꾸미기는 게임을 멈추지 않지만 이동은 막는다"는 사실이 꾸미기 화면이 아니라 이동·카메라 코드에 있다.

## 2. 한눈에 보기

```
   Esc ──▶ UIBackInput ──▶ UIRouter.Back()
                              │
                              ▼  포커스를 가진 화면 하나에만 전달
  ┌─ Modal ─────┐  [확인 창]                    ← 가장 위 레이어
  ├─ Menu ──────┤  [일시정지] [설정]← 맨 위
  ├─ GameMenu ──┤  [옷 꾸미기]
  └─ Game ──────┘  [HUD]                         ← 가장 아래 레이어
                              │
              ┌───────────────┴────────────────┐
              ▼                                ▼
     InputConfigChanged                   PauseChanged
     (포커스 화면의 입력 모드·커서)        (열린 화면 중 하나라도 멈춤을 원하나)
              │                                │
              ▼                                ▼
   이동·카메라는 GameplayInputAllowed     GamePause · 오디오 SetPaused
   하나만 확인                            (UIGameBridge 옵션 또는 이벤트.
                                          데모는 DemoUIRouting)
```

핵심은 이것이다. **화면은 자기 성격(입력 모드, 일시정지, 뒤로가기 처리)만 선언하고 다른 화면을 모른다. 게임 코드는 화면이 아니라 계산된 결과만 본다.**

## 3. 개념

### 3.1 레이어
레이어마다 **독립된 스택**이 하나씩 있다. 기본 레이어는 Lyra와 같은 네 개다.

| 레이어 | 용도 | 데모에서 |
|---|---|---|
| Game | HUD | (지금은 없음) |
| GameMenu | 게임을 보면서 쓰는 메뉴 | 옷 꾸미기 |
| Menu | 게임을 덮는 메뉴 | 일시정지 메뉴 |
| Modal | 확인 창, 알림 | (꾸미기의 "나갈까요?"를 나중에 옮길 후보) |

화면은 자기가 Popup인지 Modal인지 **모른다**. 어느 레이어에 Push하느냐가 그것을 정한다. 같은 확인 창 프리팹을 Menu에 넣으면 메뉴가 되고 Modal에 넣으면 모달이 된다.

레이어 옵션은 두 개이고 기본은 둘 다 꺼져 있다(CommonUI와 같은 동작).
- `keepLowerVisible`: 레이어 안에서 맨 위가 아닌 화면도 보인다. 입력은 맨 위만 받는다. 인벤토리 위에 아이템 상세를 띄울 때 쓴다.
- `hidesLowerLayers`: 이 레이어에 화면이 있으면 아래 레이어를 전부 숨긴다. 메뉴가 열리면 HUD를 숨기고 싶을 때 쓴다. 처음 생각했던 "Sticky"를 이 옵션으로 대신했다.

### 3.2 화면의 세 가지 상태
| 상태 | 언제 | 화면이 할 일 | 개수 |
|---|---|---|---|
| **보임** | 자기 레이어의 맨 위이고, 위 레이어가 숨기지 않을 때 | 그리기 | 여럿 |
| **활성** | 보임과 같은 조건(맨 위). CommonUI의 Activated | 애니메이션·갱신 재개 | 레이어마다 최대 하나 |
| **입력 포커스** | 비어 있지 않은 **가장 위 레이어**의 맨 위 화면 | 버튼 누르기, 뒤로가기 받기, 게임패드 선택 | **전체에서 하나** |

예를 들어 꾸미기(GameMenu) 위에 일시정지(Menu)가 열리면 다음과 같다.
- 꾸미기는 **보이고 활성**이지만 **포커스는 없다**. 화면에 남아 있지만 누를 수 없다.
- 포커스는 일시정지 메뉴가 갖는다.

### 3.3 화면이 선언하는 것
| 항목 | 값 | 누구의 값이 적용되나 |
|---|---|---|
| 입력 모드 | Game: 게임만 / Menu: UI만(게임 입력 막음) / All: 둘 다 | **포커스를 가진 화면 하나** (CommonUI와 같음) |
| 커서 | Visible / Hidden / Locked | 포커스를 가진 화면 하나 |
| 일시정지 | 켬 / 끔 | **열린 화면 중 하나라도 켜면 멈춤** (가려진 화면 포함) |
| 뒤로가기 처리 | 처리함(기본: 닫기) / 처리 안 함 | 포커스를 가진 화면 하나 |

입력 모드와 일시정지의 규칙이 다른 이유:
- **입력 모드**는 "지금 조작하는 화면"이 정해야 한다. 예를 들어 게임을 보면서 조작하는 화면(All) 위에 일시정지 메뉴(Menu)가 뜨면 게임 입력은 막혀야 한다.
- **일시정지**는 "멈추게 한 화면이 아직 열려 있는가"로 정해야 한다. 일시정지 메뉴(멈춤) 위에 설정 화면(멈춤 안 함)을 열었다고 게임이 다시 흐르면 안 된다.

### 3.4 뒤로가기
- Esc 액션을 듣는 곳은 `UIBackInput` **하나**뿐이다.
- 뒤로가기는 포커스를 가진 화면 **하나에만** 간다. 아래 화면으로 넘기지 않는다.
- 그 화면이 처리하지 않으면(HUD처럼 `IsBackHandler`가 꺼진 경우), 또는 열린 화면이 없으면 `UnhandledBack` 이벤트가 온다. 데모는 여기서 일시정지 메뉴를 연다. Lyra에서 HUD가 Escape를 받아 메뉴를 Push하는 것과 같은 흐름이다.

## 4. 시나리오로 따라가기

### 4.1 게임 중 Esc → 일시정지 메뉴
| 순서 | 일어나는 일 |
|---|---|
| 1 | Esc → `router.Back()`. 열린 화면이 없다 → `UnhandledBack` |
| 2 | 데모가 일시정지 메뉴를 Menu 레이어에 연다 |
| 3 | 메뉴: 열림 → 보임 → 활성 → 포커스 |
| 4 | 입력 설정이 Game에서 Menu로 바뀐다 → `InputConfigChanged(Menu)` → 이동·카메라가 멈춘다 |
| 5 | 일시정지가 꺼짐에서 켜짐으로 바뀐다 → `PauseChanged(true)` → `GamePause.Pause`, `audio.SetPaused(true)` |

### 4.2 일시정지 메뉴에서 설정을 열고 Esc (예시: 데모에는 아직 설정 화면이 없다)
| 순서 | 메뉴 | 설정 | 게임 |
|---|---|---|---|
| 설정 열기(Menu 레이어) | 포커스 해제 → 비활성 → **숨김** | 열림 → 보임 → 활성 → 포커스 | 계속 멈춤(메뉴가 아직 열려 있음) |
| Esc | 다시 보임 → 활성 → 포커스. **직전에 고른 "설정" 버튼이 다시 선택됨** | 닫힘 | 계속 멈춤 |
| 한 번 더 Esc | 닫힘 | | `PauseChanged(false)` → 다시 흐름 |

### 4.3 옷 꾸미기 중 Esc (지금 버그가 나던 곳)
| 순서 | 일어나는 일 |
|---|---|
| 1 | C → 꾸미기를 GameMenu 레이어에 연다. 입력 모드 Menu, 일시정지 끔 → 게임은 흐르지만 캐릭터와 카메라는 멈춘다(미리보기 회전은 UI 안의 포인터 입력이라 상관없다) |
| 2 | Esc → 포커스를 가진 꾸미기의 `HandleBack()`만 불린다 |
| 3 | 꾸미기가 안쪽 확인 창을 닫거나 돌아가기를 시작한다 → `true`(처리함) |
| 4 | **끝.** 처리됐으므로 `UnhandledBack`이 오지 않고, 일시정지 메뉴는 열리지 않는다 |

예전에는 같은 Esc를 `PauseMenu`와 `PlayerOutfit`이 따로 들었다. 그래서 "어느 쪽이 먼저 처리했나"를 프레임으로 추측해야 했다. 새 구조에서는 Esc를 받는 곳이 `UIBackInput` 하나이므로 추측할 일이 없다. 이 시나리오는 데모 PlayMode 테스트 `Esc_WhileGameMenuScreenOpen_GoesToThatScreen_NotPauseMenu`로 확인한다.

### 4.4 꾸미기 화면 위에 확인 창(Modal)이 뜬 상태
| 화면 | 보임 | 활성 | 포커스 |
|---|---|---|---|
| 꾸미기(GameMenu) | O | O | X: 누를 수 없음 |
| 확인 창(Modal) | O | O | O |

입력 모드는 확인 창의 값(Menu)이 적용된다. 확인 창을 Esc로 닫히지 않게 하려면 `HandleBack()`에서 `true`만 반환한다. 처리는 했지만 닫지는 않는다는 뜻이다.

## 5. 게임 쪽 연결 옵션

`UIGameBridge` 하나를 씬에 두고 인스펙터에서 고른다.

| 옵션 | 기본 | 동작 |
|---|---|---|
| Pause Time Scale | 켬 | 멈출 때 `timeScale` 0, 풀 때 원래 값 |
| Pause Audio Listener | 끔 | Unity 오디오 일시정지 |
| Apply Cursor | 켬 | 커서 표시와 잠금을 적용 |
| Pause Changed / Input Mode Changed | | 위 옵션으로 부족할 때 연결할 UnityEvent |

**데모는 `UIGameBridge`를 쓰지 않는다.**
- 데모에는 이미 `GamePause`가 있다. `GamePause`는 `timeScale`과 오디오 일시정지(`IAudioService.SetPaused`)를 함께 관리한다.
- 대신 라우터 옆의 작은 컴포넌트 `DemoUIRouting`이 두 가지를 잇는다.
  - 처리 안 된 뒤로가기 → 일시정지 메뉴 열기
  - 스택의 일시정지 결과 → `GamePause.Pause/Resume`
- 커서는 늘 보이므로 바꿀 것이 없다.

게임플레이 입력을 막는 방법은 두 가지다.
- 액션 맵을 쓰는 게임: `UIInputModeActionMaps`가 Menu 모드일 때 `Player` 맵을 끈다. 게임 코드는 아무것도 확인하지 않는다.
- **데모처럼** 컴포넌트마다 `InputAction` 필드를 가진 경우: `router.GameplayInputAllowed` 하나만 확인한다.

## 6. 규칙 (테스트로 고정)

| # | 규칙 | 이유 |
|---|---|---|
| R1 | 레이어마다 독립된 스택이다. 레이어 안에서는 맨 위만 보이고 활성이다 | CommonUI의 Activatable Widget Stack |
| R2 | 포커스는 비어 있지 않은 가장 위 레이어의 맨 위 하나다. Push한 순서와 상관없다 | Modal이 먼저 떠 있으면 나중에 연 Menu는 포커스를 못 가져간다 |
| R3 | 뒤로가기 한 번은 화면 하나에만 간다. 처리 안 되면 아래로 넘기지 않고 `UnhandledBack` | **같은 Esc로 화면 두 개가 반응하지 않는다**(`DressHasEscape` 꼼수가 막던 버그) |
| R4 | 입력 설정은 포커스 화면의 값이다 | 지금 조작하는 화면이 정한다 |
| R5 | 일시정지는 열린 화면 전부의 OR이다 | 일시정지 메뉴 위에 설정을 열어도 계속 멈춤 |
| R6 | 두 이벤트는 값이 실제로 바뀔 때만 온다 | 오디오 `SetPaused` 중복 호출 방지 |
| R7 | 콜백 순서. 끄기는 위에서부터(포커스 → 활성 → 표시), 켜기는 아래에서부터(열림 → 표시 → 활성 → 포커스) | 화면이 "가려지기 전에 포커스를 잃는다"를 믿을 수 있게 |
| R8 | 콜백 안에서 다른 화면을 열고 닫아도 순서가 꼬이지 않는다 | 뒤로가기를 받은 화면이 확인 창을 여는 경우 |
| R9 | 콜백에서 예외가 나도 스택은 망가지지 않는다. 끝없이 서로 열고 닫으면 예외를 낸다 | 화면 하나의 버그가 UI 전체를 멈추지 않게 |

R8을 지키는 방법은 이렇다. 구조를 바꾼 뒤 "지금 상태"와 "화면에 마지막으로 알린 상태"의 **차이를 콜백 하나씩** 메운다. 콜백 하나가 끝날 때마다 상태를 처음부터 다시 계산한다. 그래서 콜백 안에서 스택이 바뀌어도 다음 콜백은 최신 상태를 기준으로 나간다.

## 7. 패키지 구조

| 어셈블리 | 내용 | 의존 |
|---|---|---|
| `UIStack` | `UILayout`, `UILayer`, `IActivatableView`, `UIInputConfig`. 규칙 전부. **엔진 참조 없음** | 없음 |
| `UIStack.Unity` | `UIRouter`(레이어 루트, 프리팹 Push와 풀링), `ActivatableViewBase`(화면 공통), `ActivatableView`(uGUI), `ToolkitActivatableView`(UI Toolkit), `UILayerDefinition`(레이어 에셋), `UIGameBridge` | uGUI |
| `UIStack.InputSystem` | `UIBackInput`, `UIInputModeActionMaps` | Input System이 있을 때만 컴파일 |

- 다른 패키지(AvatarDress, Audio)에 의존하지 않는다. 연결은 게임(Demo) 쪽이 한다.
- 테스트
  - EditMode 25개: 레이어 규칙. 엔진 없이 돈다.
  - PlayMode 13개
    - uGUI 8개: 레이어 루트 순서, 풀링, `CanvasGroup` 표시, 처리 안 된 뒤로가기, `timeScale` 옵션 켜짐과 꺼짐, 포커스 복원
    - UI Toolkit 5개: 표시와 비활성, `sortingOrder`, 풀링 후 트리가 새로 만들어져도 상태 반영, 포커스 복원, Canvas 없는 레이어 루트

## 8. UI Toolkit 지원 (결정: A안)

데모의 두 화면은 UI Toolkit(`UIDocument`)이다. 처음 만든 Unity 쪽 컴포넌트는 uGUI 기준이라 그대로는 붙일 수 없었다. 세 가지 안을 비교했다.

| 안 | 내용 | 결과 |
|---|---|---|
| **A. UI Toolkit용 화면 컴포넌트 추가** | 화면 공통을 `ActivatableViewBase`로 올리고, uGUI용과 UI Toolkit용 구현을 둔다 | **채택** |
| B. 데모 화면을 uGUI로 다시 만들기 | 패키지는 그대로 | 화면 두 개와 AvatarDress.UI 패키지까지 바뀌어서 버림 |
| C. 데모 쪽 어댑터만 | `IActivatableView`를 데모에서 직접 구현 | 공용 패키지가 UI Toolkit을 모르는 채로 남아서 버림 |

```
                  IActivatableView        ← 코어(엔진 무관). 레이어 규칙은 이것만 안다
                         ▲
                ActivatableViewBase       ← 입력 설정 · 일시정지 · 뒤로가기 · 열기/닫기 · 이벤트 · 포커스 복원 흐름
                 ▲                ▲
      ActivatableView      ToolkitActivatableView
        (uGUI)                (UI Toolkit)
```

기술별로 다른 것은 네 가지뿐이다.

| | uGUI | UI Toolkit |
|---|---|---|
| 보임 / 숨김 | `CanvasGroup.alpha`, `blocksRaycasts` | 루트 요소 `style.display` |
| 포커스 없음 | `interactable = false` | `SetEnabled(false)` |
| 그리기 순서 | 레이어 루트 안의 형제 순서 | `UIDocument.sortingOrder` = 레이어 순서 × 100 + 레이어 안 위치 |
| 게임패드 포커스 | `EventSystem.SetSelectedGameObject` | `Focusable.Focus()` |

UI Toolkit에서 신경 쓴 점은 세 가지다.
- **UIDocument는 켜질 때마다 요소 트리를 새로 만든다.** 풀에서 꺼내 다시 켜면 이전 트리에 적용한 `display`가 사라진다. 그래서 켜질 때 상태를 다시 반영하고, 트리가 아직 없으면 다음 프레임에 반영한다. PlayMode 테스트로 확인했다.
- **그리기 순서는 같은 `PanelSettings` 안에서만 `sortingOrder`를 따른다.** 레이어에 넣는 문서들은 하나의 `PanelSettings`를 쓴다는 조건을 README에 적었다.
- **라우터 오브젝트에 `UIDocument`가 있으면 안 된다.** 레이어 루트 아래로 옮겨진 화면이 그 문서의 자식 문서가 되어 버린다.

이 결정은 "레이어 규칙을 UI 기술과 무관한 코어에 둔" 설계가 실제로 쓸모 있었다는 근거가 된다. 코어의 규칙과 테스트 25개는 바뀌지 않았다. 코어에서 바뀐 것은 라우터가 그리기 순서를 맞추도록 레이어의 화면 목록을 읽기 전용으로 공개한 것 하나다.

## 9. 데모 이전

| 단계 | 바뀌는 것 | 사라지는 것 |
|---|---|---|
| 단계 | 바뀐 것 | 사라진 것 |
|---|---|---|
| 1 | 씬 생성기(`VillageSceneServices`)가 `UI` 오브젝트에 `UIRouter`, `UIBackInput`(Esc · 패드 B), `DemoUIRouting`을 둔다 | |
| 2 | `PauseMenu`가 `ToolkitActivatableView`를 상속한다. 기본 레이어 Menu, 입력 Menu, 일시정지 켬, 첫 포커스 '계속하기' | `PauseMenu`의 Esc 바인딩, `DressHasEscape`, `dressOpenLastFrame`, `LateUpdate`, `GamePause.Pause/Resume` 직접 호출 |
| 3 | `DressScreenView`(데모)가 `DressCustomizeScreen`과 같은 오브젝트에 붙는다. 기본 레이어 GameMenu, 입력 Menu, 일시정지 끔. 상태는 `screen` 요소에만 반영(구석 '옷 갈아입기' 버튼은 그대로 보임). Esc → `RequestReturn()`. 씬 생성기(`VillagePlayerSetup`)가 붙인다 | `PlayerOutfit.backScreen`(두 번째 Esc) |
| 4 | `DressCustomizeScreen`에 `Opened`·`Closed` 이벤트를 더했다. C 키, 구석 버튼, 완료, 돌아가기 어느 경로로 열고 닫혀도 스택이 따라간다 | |
| 5 | 이동·카메라·C 단축키는 `UIRouter.GameplayInputAllowed`만 확인한다 | `PlayerMover`·`QuarterViewCamera`의 꾸미기 화면 참조와 `FindAnyObjectByType`, `PlayerOutfit`의 `GamePause.IsPaused` 확인 |

달라진 점이 하나 있다. 꾸미기의 입력 모드는 처음 계획한 All이 아니라 **Menu**로 정했다. 꾸미는 동안 캐릭터가 걸어가거나 카메라가 돌면 안 되기 때문이다(예전 동작과 같다). 미리보기 회전은 UI 안의 포인터 입력이라 입력 모드와 상관없다.

**완료 기준**
- [x] 코드에서 `customizeScreen.IsOpen`, `DressHasEscape`, `dressOpenLastFrame` 검색 결과 0줄(테스트 설명 문구 한 곳만 남음)
- [x] 전체 테스트 통과: EditMode 420개, PlayMode 21개(오디오 5, UI 스택 13, 데모 연결 3)
- [ ] 로컬 데모 씬에 반영: `Tools/Demo/마을 데모 플레이어 배치`를 실행하고 씬을 저장한다. 씬 파일은 git 밖(LocalContent)에 있고, 메뉴는 씬을 저장하지 않는다
- [ ] 4장 시나리오를 플레이로 확인한다

참고: 일시정지 메뉴와 꾸미기 화면은 서로 다른 `PanelSettings`를 쓴다(일시정지 1000, 꾸미기 0). 그래서 문서 `sortingOrder`가 아니라 패널 순서로 그려진다. 패널 순서가 레이어 순서와 같으므로 문제는 없다.

## 10. 결정 기록

| 논의 | 처음 안 | 최종 | 이유 |
|---|---|---|---|
| 범위 | 데모 전용 단일 스택, 레이어 없음 | **공용 UPM 패키지**, CommonUI 방식 | 포트폴리오용 공용 패키지로 방향을 바꿨다. 레이어가 있어야 다른 게임에서도 쓸 수 있다 |
| Popup과 Modal 구분 | 화면이 종류(`Kind`)를 가짐 | **레이어로 구분** | 화면이 자기 쓰임을 몰라야 재사용된다. 레이어 구성은 게임마다 다르다 |
| 레이어 구성 | | **Lyra와 같은 네 개**를 기본 에셋으로 제공 | 익숙한 구성. 에셋을 추가하면 늘릴 수 있다 |
| 입력 설정 | 열린 화면 전부의 OR | **포커스 화면 하나** | CommonUI와 같게. 게임을 보며 조작하는 화면(All) 위에 메뉴(Menu)가 뜨면 Menu가 맞다 |
| 일시정지 | (OR) | **OR 유지** | 가려진 일시정지 메뉴도 게임을 멈춰야 한다 |
| 레이어 안의 아래 화면 | | 기본은 맨 위만 보임. `keepLowerVisible` 옵션 | CommonUI 기본값을 따르되, 인벤토리와 상세 같은 경우를 열어 둔다 |
| Sticky(상시 UI) | 화면이 Id로 고름 | **Game 레이어 + `hidesLowerLayers` 옵션** | CommonUI에 없는 개념을 새로 만들기보다 레이어 규칙으로 표현 |
| 화면 생성 | 씬에 배치 | **프리팹 Push + 풀링**, 씬 배치도 허용 | CommonUI의 위젯 풀. 화면을 미리 다 깔아 둘 필요가 없다 |
| 게임패드 포커스 | 뺌 | **첫 포커스와 복원을 넣음**, 입력 장치 아이콘은 뺌 | 포커스 복원은 스택과 붙어 있는 문제다. 아이콘은 별개 시스템이다 |
| 게임 쪽 연결 | 사용자가 코드로 | **`UIGameBridge` 옵션** + 이벤트 | 흔한 처리(시간, 커서, 액션 맵)는 설정만으로 끝나게 |
| UI 기술 | uGUI만 | **uGUI와 UI Toolkit 둘 다**(공통 기반 클래스 + 기술별 구현) | 데모가 UI Toolkit이고, 공용 패키지라면 둘 다 지원해야 한다(8장) |

## 11. 버린 대안

| 대안 | 버린 이유 |
|---|---|
| 전역 static 카운터(`UIBlock.Count++`) | 간단하지만 뒤로가기 순서와 "누가 막고 있나"를 표현하지 못한다. 짝이 안 맞으면 영원히 막힌다 |
| 각 화면이 열림·닫힘 이벤트를 쏘고 게임플레이가 구독 | 지금 구조의 이벤트 버전일 뿐이다. 게임플레이가 여전히 화면 목록을 안다 |
| 입력 설정도 OR | All과 Menu를 OR하면 의미가 없다. "지금 조작하는 화면"이 정해야 한다 |
| 뒤로가기를 처리 안 되면 아래 화면으로 넘기기 | 한 번 누름에 화면 두 개가 반응할 수 있다. 지금 버그와 같은 종류다 |
| 콜백 중 변경을 큐에 쌓았다가 나중에 처리 | 큐에 쌓인 동안 상태가 바뀌면 이미 의미 없는 콜백이 나간다. 차이를 매번 다시 계산하는 쪽이 단순하고 항상 최신이다 |

## 12. 하지 않은 것과 다음 단계

- **입력 장치별 버튼 아이콘**(CommonUI의 `CommonInputSubsystem`): 별도 시스템이다. 게임패드 대상이 생기면 추가한다.
- **비동기 로드**: `Push`는 로드된 프리팹을 받는다. AssetLoader 패키지로 로드한 뒤 넘기는 도우미를 다음에 둘 수 있다.
- **화면 전환 애니메이션**: `VisibilityChanged`에서 직접 한다.

## 13. 포트폴리오에서 말할 이야기

- **문제 → 원인 → 해결 → 검증**
  - 문제: 화면 두 개만으로 생긴 의존 다섯 군데와 Esc 꼼수
  - 원인: 입력의 주인이 없었다
  - 해결: 레이어 스택이 뒤로가기와 입력 설정을 소유한다
  - 검증: R3 테스트("같은 Esc는 화면 하나만")와 사라진 코드 목록
- **참고와 판단**: CommonUI에서 그대로 가져온 것(레이어, 포커스 화면이 입력 모드를 정함, 뒤로가기 처리자, 포커스 복원), 바꾼 것(일시정지는 OR), 뺀 것(입력 장치 아이콘)을 각각 이유와 함께 설명한다.
- **설계 근거**: 규칙을 엔진 없는 코어에 둔 덕분에 테스트 25개가 엔진 없이 돈다. UI Toolkit 지원을 더할 때 코어의 규칙과 테스트는 바뀌지 않았다(8장).
