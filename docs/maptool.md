# MapTool — 격자 기반 맵 저작 도구

> 대상 독자: 이 프로젝트에 새로 합류한 유니티 개발자.
> **먼저 알아야 할 것 하나:** 이 패키지에는 런타임 맵 로더가 없다. 맵은 에디터에서 씬에 구워진다. 자세한 건 4장.

- 패키지: `com.kmj5515.maptool` v1.2.0 (`github.com/kmj5515/unity-maptool#v1.2.0`)
- Unity 6000.0 이상
- 아티스트용 사용법은 패키지 안의 `Documentation~/MapTool-Guide.md`에 있다. 이 문서는 **구조와 API**를 다룬다.

---

## 1. 무엇을 하는 도구인가

격자 위에 오브젝트를 놓아 맵을 만든다. 에디터 창에서 편집하고, 결과를 씬 GameObject로 굽는다.

```
MapAsset (.asset)  ──[에디터에서 Sync]──>  씬의 GameObject들
   맵의 유일한 진실                           결과물. 되돌아오지 않는다
```

**단방향이다.** 씬에서 오브젝트를 옮겨도 맵 에셋에 반영되지 않는다.
편집은 반드시 Map Tool 창에서 한다.

---

## 2. 어셈블리 구조

```
MapTool.Core      의존성 없음. 순수 로직 (데이터, 규칙, Undo, JSON, 브러시)
MapTool.Runtime   의존성 없음. SpawnPoint, PlayerSpawner 둘뿐
MapTool.Editor    → Core, Runtime.  창, 씬뷰, 브러시 UI, 에셋 타입
MapTool.Audio.Editor  → Core, Editor, Audio.  오디오 존 연동 (선택)
```

- `Audio.Editor`에는 `defineConstraints: ["KMJ_AUDIO"]`가 걸려 있고, `com.kmj5515.audio`가 설치돼 있을 때만 정의된다. 오디오 패키지가 없으면 이 어셈블리만 빠진다.
- `package.json`에 `dependencies`가 없다. 오디오는 **선택 의존**이다.
- `Editor/AssemblyInfo.cs`가 `InternalsVisibleTo`를 `MapTool.Editor.Tests`와 **`Demo.Editor`**에 연다. 그래서 마을 데모 생성기(`Assets/Demo/Editor/Village/`)가 internal API(`MapAsset.Initialize()`, `MapObjectDefinition.Configure()`)를 부를 수 있다.

> **README의 오류:** `README.md:51`은 "MapTool.Runtime = 맵 에셋·오브젝트 정의"라고 쓰지만 사실이 아니다.
> `MapAsset`과 `MapObjectDefinition`은 **`MapTool.Editor`** 어셈블리에 있다.
> 그 결과 **맵 에셋 타입은 플레이어 빌드에서 참조할 수 없다.**

---

## 3. 핵심 타입

### `MapData` — 맵의 유일한 진실 (Core)

`[Serializable]` 클래스. `MapAsset`이 이것 하나를 담는다.

```csharp
Vector3Int size;      // 셀 범위는 [0, Size). 모든 축 1 이상
GridSpace  grid;      // Origin + CellSize. 보통 GridSpace.Unit
List<PlacedObject>  objects;   + nextInstanceId
List<PlacedZone>    zones;     + nextZoneId
List<PlacedScatter> scatters;  + nextScatterId
List<PlacedSpawn>   spawns;    + nextSpawnId + defaultSpawnId
```

**읽기 API는 public, 변경 메서드는 internal이다.** 직접 고칠 수 없고 `PlacementService`를 거쳐야 한다. Undo와 검증을 건너뛰지 못하게 하려는 의도다.

네 종류는 각자 ID 카운터를 쓴다.

| 타입 | 내용 |
|---|---|
| `PlacedObject` | `InstanceId, DefinitionId, Cell, Rotation` — 칸을 점유한다 |
| `PlacedZone` | 이름, `ProfileId`, 우선순위, **`ZoneBox` 여러 개** — 합쳐서 ㄱ자·ㄷ자 구역을 만든다 |
| `PlacedScatter` | `Position(Vector3), Rotation(Quaternion), Scale` — **칸 점유와 무관한** 자유 배치 장식 |
| `PlacedSpawn` | `Id, Name, Cell, Rotation` + `WorldPosition(grid)` |

`GridRotation`은 R0/R90/R180/R270 네 가지뿐이다.

### `MapObjectDefinition` — 팔레트에 나오는 정의 (Editor)

`Create > Map Tool/Object Definition`으로 만든다.

```csharp
string     id;        // 비우면 에셋 이름을 쓴다
ObjectKind kind;      // Grid (칸 점유) | Scatter (브러시용)
Vector3Int size;      // 점유 칸 수
GameObject prefab;    // 직접 참조 (어드레서블 아님)
string     category;  // 팔레트 분류. 기본 "기타"
```

- **프리팹 피벗은 점유 영역의 바닥 중심, 정면은 -Z**로 맞춰야 한다.
- `IsFloor`는 프리팹 메시 윗면이 `0.3f` 이하면 자동으로 true다 (바닥 타일 판정).
- `EditorObjectCatalog.LoadAll()`이 `AssetDatabase`로 프로젝트 전체에서 모은다. **위치는 어디든 상관없다.** ID가 비었거나 중복이면 경고하고 제외한다.

### `PlacementService` — 변경의 유일한 통로 (Core)

```csharp
new PlacementService(map, catalog, PlacementService.CreateDefaultRules())
// 기본 규칙 = MapBoundsRule(범위) + OverlapRule(겹침)
```

- 조회: `CanPlace`, `CanPlaceZone`, `CanPlaceSpawn`, `CanPlaceScatter`
- 실행: `Execute(MapCommand)` → `PlacementResult`(`IsValid`)
- 이력: `Undo`, `Redo`, `BeginGroup`/`EndGroup`, `ClearHistory`
- 이벤트: `OnPlaced/OnRemoved/OnMoved`, `OnZone*`, `OnSpawn*`, `OnScatters*` — **씬 동기화 클래스들이 이걸 구독한다**

커맨드: `PlaceCommand`, `MoveCommand`, `RemoveCommand`, `Add/Modify/RemoveZoneCommand`, `Add/Modify/RemoveSpawnCommand`, `SetDefaultSpawnCommand`, `Add/RemoveScattersCommand`, `ReplaceMapCommand`(JSON 덮어쓰기).

### `MapValidator` — 검증 (Core)

`Validate(map, catalog)` → `ValidationIssue` 목록. 코드 상수:

```
Overlap, OutOfBounds, UnknownDefinition, WrongKind,
InvalidScatter, InvalidZone, DuplicateId, NoSpawn, SpawnBlocked
```

`TryFindSpawnBlocker(map, catalog, cell, out blocker)`는 public이라 외부에서도 쓴다 (데모 생성기가 빈 칸을 고를 때 쓴다).

#### 빌드 전 검사 — `MapBuildCheck` / `MapBuildGate` (Editor)

검증 탭은 누군가 열어야 돈다. 정의를 지우거나 크기를 바꾸면 아무도 열지 않은 맵이 깨진 채 빌드에 들어갈 수 있다. 그래서 **같은 규칙**(`EditorMapValidator`)을 프로젝트의 모든 `MapAsset`에 돌린다.

- 메뉴: `Tools/Map Tool/모든 맵 검사`. 빌드할 때는 자동으로 실행된다.
- 오류(겹침, 범위 이탈, 없는 정의, 중복 ID 등)가 하나라도 있으면 **빌드를 멈춘다.** 경고(스폰 없음, 프로필 비어 있음)는 통과한다.
- 맵은 씬에 구워지므로 씬만 보고는 어느 맵이 빌드에 쓰이는지 알 수 없다. 그래서 **전부 검사하고**, 연습용이나 작업 중인 맵은 에셋 라벨 `MapTool-SkipBuildCheck`를 붙여 뺀다.
- 현재 프로젝트 결과: 맵 2개, 오류 0, 경고 5(`Assets/Map.asset`의 프로필 미지정 존 4, 스폰 없음 1).

### `MapJson` — 텍스트 직렬화 (Core)

`ToJson(map, pretty)` / `FromJson(string)`. `format: "MapTool.Map"`, `version: 1`.
내부 필드와 **분리된 고정 형식**이라 리팩터링에 깨지지 않는다. 깨진 파일은 `MapJsonException`으로 거부한다.

```json
{ "format":"MapTool.Map", "version":1,
  "size":[64,16,64], "origin":[0,0,0], "cellSize":[1,1,1],
  "objects":[{"id":1,"definition":"village.house_1","cell":[10,0,10],"rotation":0}],
  "zones":[{"id":1,"name":"마을","profile":"<guid>","priority":0,
            "boxes":[{"min":[0,0,0],"size":[20,4,20]}]}],
  "scatters":[…], "spawns":[…], "defaultSpawn":1 }
```

---

## 4. 런타임에서는 무슨 일이 일어나는가

**거의 아무 일도 일어나지 않는다.** 이게 중요하다.

```
[에디터]  MapAsset  →  MapSceneView.Sync()  →  씬에 프리팹 인스턴스 생성
                                                       │
                                                  씬을 저장
                                                       ▼
[런타임]                                        그냥 평범한 씬이다
                                          MapTool 코드는 거의 돌지 않는다
```

확인된 사실:

- 패키지 전체에 **어드레서블도 `Resources.Load`도 없다.** `MapObjectDefinition.prefab`은 직접 참조다.
- `Instantiate` 호출은 에디터 코드 3곳(`GhostPreview`, `MapSceneView`, `ScatterSceneView`)뿐이다.
- `MapAsset`이 Editor 어셈블리에 있으므로 **빌드에서는 맵 에셋을 읽을 수조차 없다.**
- 런타임에 도는 MapTool 코드는 `SpawnPoint`와 `PlayerSpawner`뿐이다.

> 런타임 로더를 만든다면 `MapJson.FromJson`이 `MapTool.Core`에 있어 런타임에서 참조 가능하다.
> 다만 **그런 코드는 지금 패키지에도 프로젝트에도 없다.**

### `MapTool.Runtime`의 두 컴포넌트

**`SpawnPoint`** — 씬에 구워진 스폰 지점. `Configure(id, name, isDefault)`로 설정되며 **직접 고치지 않는다** (맵 데이터에서 동기화되는 결과물).
정적 API: `FindDefault()`, `Find(id)`, `PickDefault(candidates)`, `PickById(...)`.

**`PlayerSpawner`** — `[DefaultExecutionOrder(-1000)]`. `Awake`에서 `target`(비우면 자기 자신)을 기본 스폰 위치로 순간이동시킨다.
- 스폰이 없으면 경고만 남기고 넘어간다
- 에디터에서는 `SessionState` 키 `"MapTool.PlayFromSpawnId"`를 먼저 본다 — "여기서 플레이"가 고른 스폰이 우선이다
- `MoveTo`가 CharacterController와 Rigidbody를 안전하게 처리한다 (그냥 `transform.position`을 바꾸면 되돌아간다)

---

## 5. 에디터 도구

메뉴는 세 개다.

| 메뉴 | 하는 일 |
|---|---|
| `Tools/Map Tool/Map Tool 창` | 편집 창을 연다 |
| `Tools/Map Tool/모든 맵 검사` | 프로젝트의 모든 맵 에셋을 검증해 콘솔에 결과를 낸다 (빌드 게이트와 같은 검사) |
| `Tools/Map Tool/샘플 오브젝트 생성` | `Assets/MapToolSamples`에 정의·프리팹·머티리얼 10종 생성. 여러 번 눌러도 안전 |

프로젝트 창 우클릭: `Create > Map Tool/Map`, `Create > Map Tool/Object Definition`.
코드 진입점: `MapToolWindow.Open()` / `MapToolWindow.Open(MapAsset)`.

### 창 모드

```
끄기 | 선택 | 배치 | 브러시 | 존 | 스폰
```

`MapToolWindow`는 partial class로 쪼개져 있다.

| 파일 | 역할 |
|---|---|
| `MapToolWindow.cs` | 세션 수명, 팔레트, 선택·배치 |
| `.Brush.cs` / `.BrushScene.cs` | 장식 브러시 |
| `.Zones.cs` / `.Spawns.cs` | 존·스폰 편집 |
| `.Validation.cs` | 검증 목록 + 빠른 수정 |
| `.Json.cs` | JSON 내보내기·덮어쓰기·새 맵 |

### 단축키

`[Shortcut]`으로 등록되어 **`Edit > Shortcuts`의 "Map Tool" 항목에서 바꿀 수 있다.**

| 키 | 동작 |
|---|---|
| Ctrl+Z / Ctrl+Y, Ctrl+Shift+Z | Undo / Redo |
| R | 회전 |
| `[` `]` | 브러시 반경 |
| E | 브러시 지우개 |
| Delete | 삭제 |

### 씬 동기화 클래스

전부 `IDisposable`이고 `PlacementService` 이벤트를 구독한다.

| 클래스 | 만드는 것 |
|---|---|
| `MapSceneView` | 씬 루트 `[MapTool] 맵이름` 아래 프리팹 인스턴스. 자식으로 `Zones`, `Scatters`, `Spawns` |
| `ScatterSceneView` | 장식 인스턴스 |
| `SpawnSceneSync` | `SpawnPoint` 오브젝트 |
| `GhostPreview` | 배치 미리보기 (초록=가능, 빨강=불가) |

오브젝트 이름은 `정의ID#인스턴스ID` 형식이다.
**유니티 Undo에 기록하지 않고 씬뷰 피킹을 막는다** — 맵 도구의 Undo와 충돌하지 않게.

### 존 확장점 — `ZoneBridge`

추상 클래스다. 다른 어셈블리가 상속해 프로필 목록(`GetProfiles`), 생성, 핑, 씬 반영(`CreateSceneSync`)을 제공한다.
구현은 `TypeCache`로 찾아 **이름순 첫 번째**를 쓴다. 없으면 `Current`가 null이고, 창은 프로필 ID를 직접 입력받으며 씬에 반영하지 않는다.

이 프로젝트의 구현은 `AudioZoneBridge`다.

- `ProfileId`에 **`AudioZoneProfile` 에셋의 GUID**를 저장한다 → 이름을 바꾸거나 옮겨도 연결이 유지된다
- `AudioZoneSceneSync`가 씬에 실제 `AudioZone` 컴포넌트를 만든다
- 이후 런타임 동작은 [audio-wwise.md](audio-wwise.md) 4장 참고

---

## 6. 실제 사용 예: 마을 데모 생성기

`Assets/Demo/Editor/Village/` 폴더에 단계별 클래스로 나뉘어 있다.

| 클래스 | 역할 |
|---|---|
| `VillageDemoMenu` | 메뉴 4개와 단계 호출 순서 |
| `VillageDefinitionBuilder` | 팔레트 머티리얼 보정, 래퍼 프리팹 + `MapObjectDefinition` |
| `VillageMapBuilder` | `AudioZoneProfile` 3종, 맵 에셋 구성(`VillageLayout`), 데모 스폰 |
| `VillageSceneBuilder` | 새 데모 씬: 바닥, 꾸밈, 굽기, 플레이어, 오디오 |
| `VillageDecor` | 맵 밖 꾸밈(흙길 바닥, 남쪽 숲띠, 배경 산) |
| `VillagePlayerSetup` | 스폰 동기화, 플레이어·추적 카메라 배치 |
| `VillageSceneServices` | 오디오·UI 서비스 오브젝트 배치 |
| `VillageUndo` | 고치기 메뉴를 Undo 한 번으로 묶음 |
| `VillageDemoConfig` | 경로·맵 크기 같은 상수 |

| 메뉴 (`Tools/Demo/…`) | 하는 일 |
|---|---|
| `마을 데모 맵 생성` | 아래 전체 단계. 이미 있는 에셋은 건너뛴다 |
| `마을 데모 플레이어 배치` | 기존 씬에 스폰 동기화 + 플레이어 배치(빠진 컴포넌트만 채움) |
| `마을 데모 배경 새로 고침` | 맵 밖 꾸밈만 지우고 다시 만든다(확인 창) |
| `마을 데모 오디오 배치` | 오디오·UI 오브젝트만 다시 배치 |

고치기 메뉴 3개는 씬을 저장하지 않고 **Ctrl+Z 한 번으로 되돌아간다.** 저장은 사용자가 한다.

**원칙: 이미 있는 에셋은 건너뛴다.** 아티스트가 고친 맵과 씬을 덮어쓰지 않는다.
산출물은 `Assets/LocalContent/Village/`에 두고 이 폴더는 **gitignore 대상**이다 (라이선스 에셋이라서).

```
1. 원본 폴더 확인 + 수정된 씬 저장
2. FixPaletteMaterial()          — Color.mat 텍스처 연결 보정
3. GenerateDefinitions()         — 원본 프리팹 → 래퍼 프리팹 + MapObjectDefinition
4. GenerateProfiles()            — AudioZoneProfile 3종, GUID 반환
5. GenerateMap(profiles)         — MapData 구성 (기존 맵이면 스폰만 보충)
6. GenerateScene(...)            — 씬 생성 + 굽기 (기존 씬이면 건너뜀)
7. 씬 열기 + MapToolWindow.Open(map)
```

### 3단계 — 정의 생성

래퍼 프리팹이 원본을 중첩 프리팹으로 품고, **렌더러 Bounds 중심(나무는 줄기)을 피벗으로 옮긴다.**
크기는 `RoundToInt(bounds.size)`, 높이는 `CeilToInt(max.y - 0.05f)`. 나무는 `Trunk` 기준 2x2만 점유한다.

접두사로 카테고리를 정한다: `House_`→건물, `Tree_`→나무, `Cliff_`/`Rock_`→지형, `Path`→길, `Flower`→꽃, 나머지→소품.
`Showcase`, `Village`, `Mountain_`은 제외.
ID 규칙은 `"village." + 소문자 + 공백→_`.

### 5단계 — 맵 구성

```csharp
map.Initialize(new Vector3Int(64, 16, 64), GridSpace.Unit);
var catalog = EditorObjectCatalog.LoadAll();
var service = new PlacementService(map.Data, catalog, PlacementService.CreateDefaultRules());
new VillageLayout(...).Build(...);
AssetDatabase.CreateAsset(map, ".../VillageMap.asset");
```

`VillageLayout.Build` 순서: `Roads()`(길 십자) → `Houses()`(고정 좌표 3채) → `Props()` → `Nature()`(시드 `20261117` 랜덤) → `Zones()` → `AddDemoSpawns()`.

**스폰이 마지막인 이유:** 배치가 다 끝나야 빈 칸을 고를 수 있다. `MapValidator.TryFindSpawnBlocker`로 막히지 않은 칸을 가까운 순으로 찾는다.

모든 변경은 `service.Execute(command)`로만 하고, 실패는 `Failures`에 모아 한 번에 경고한다.

### 6단계 — 씬에 굽기

```csharp
var mapRoot = MapSceneView.CreateRoot(scene, map.name);
using (var view = new MapSceneView(service, catalog, mapRoot)) view.Sync();
using (var zones = ZoneBridge.Current?.CreateSceneSync(service, mapRoot)) zones?.Sync();
using (var spawns = new SpawnSceneSync(service, mapRoot)) spawns.Sync();
```

이 세 줄이 4장에서 말한 "굽기"의 실체다. 동기화 클래스는 `IDisposable`이라 한 번 굽고 바로 해제한다.
이어서 `VillagePlayerSetup.PlacePlayer`가 기본 스폰 위치에 Player를 세우고 `PlayerSpawner`를 붙인다.

> `PlacePlayer`, `SetupAudio`, 날씨, Esc 메뉴, `PlayerMover`, `PlayerOutfit`은 **MapTool 기능이 아니라 이 프로젝트의 데모 코드**다.

---

## 7. 테스트

패키지 테스트는 기본적으로 Test Runner에 안 보인다. `manifest.json`의 `testables`에 `com.kmj5515.maptool`을 넣어야 한다 (이 프로젝트는 넣어 뒀다).

| 어셈블리 | 파일 (개수) |
|---|---|
| `MapTool.Core.Tests` | GridTests(7), PlacementTests(15), UndoTests(10), MapValidatorTests(12), MapJsonTests(10), ScatterTests(22), SpawnTests(19), ZoneTests(15) |
| `MapTool.Editor.Tests` | MapSceneViewTests(8), ScatterSceneViewTests(8), ScatterBrushSceneTests(8), ScatterBrushStateTests(14), SpawnSceneSyncTests(11), IssueQuickFixTests(9), EditorMapValidatorTests(4), MapBuildCheckTests(4), MapJsonSceneTests(2), FloorDetectionTests(2) |
| `MapTool.Audio.Editor.Tests` | AudioZoneSceneSyncTests(8) |

코어 테스트는 엔진과 무관해서 빠르게 돈다. 규칙을 바꿀 때 먼저 여기를 깨뜨려 보면 된다.

---

## 8. 자주 하는 실수

| 증상 | 원인 |
|---|---|
| 씬에서 옮겼는데 맵에 반영이 안 된다 | 단방향이다. Map Tool 창에서 편집하라 |
| 프리팹이 땅에 묻히거나 뜬다 | 피벗이 점유 영역 바닥 중심이 아니다 |
| 오브젝트가 엉뚱한 방향을 본다 | 정면은 -Z다 |
| 팔레트에 안 나온다 | `id`가 비었거나 다른 정의와 중복이다. 콘솔 경고를 보라 |
| 존 프로필이 드롭다운이 아니라 텍스트 입력이다 | `ZoneBridge` 구현이 없다. `com.kmj5515.audio`가 빠졌는지 확인하라 |
| 빌드에서 맵을 못 읽는다 | 정상이다. `MapAsset`은 Editor 어셈블리다. 씬에 구워진 결과만 런타임에 존재한다 |
| 저장했는데 다음에 열면 비어 있다 | **맵 에셋만 저장하면 안 된다. 씬도 저장해야 한다** |
| 플레이하면 플레이어가 엉뚱한 데 있다 | `PlayerSpawner`가 기본 스폰으로 옮긴 것이다. 에디터라면 "여기서 플레이"로 고른 스폰일 수도 있다 |
| 검증에 "스폰 지점이 없습니다" | 스폰을 추가하지 않은 옛 맵이다 |
| 빌드가 "맵 검증 오류"로 실패한다 | 콘솔에 적힌 맵을 Map Tool 검증 탭에서 고친다. 빌드에 쓰지 않는 맵이면 라벨 `MapTool-SkipBuildCheck`를 붙인다 |

---

## 부록: 확인된 미정리 사항

- `README.md:51`의 어셈블리 설명이 실제와 다르다 (2장 참고). 패키지 저장소에 고칠 거리다.
- `Assets/Map.asset`은 샘플 오브젝트로 만든 연습용 맵이다. 크기 20x4x20, 오브젝트 13개, 존 4개(프로필 비어 있음), 스폰 없음. **어디에서도 참조하지 않는다** — 데모와 무관하다.
- 같은 이유로 그 맵은 검증 시 "스폰 지점이 없습니다" 경고가 난다.
