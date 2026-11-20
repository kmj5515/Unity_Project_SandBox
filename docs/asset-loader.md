# 어드레서블 에셋 관리 시스템 (AssetLoader)

> 대상 독자: 이 프로젝트에 새로 합류한 유니티 개발자.
> Addressables가 무엇인지는 안다고 가정하고, **이 프로젝트가 왜 그 위에 한 겹을 더 얹었는지**를 설명한다.

- 위치: `SandBox/Assets/AssetLoader/`
- 어셈블리: `AssetLoader` (Runtime), `AssetLoader.Tests` (EditMode)
- 의존: UniTask, Unity.Addressables, Unity.ResourceManager

---

## 1. 한 줄 요약

**"같은 에셋을 여러 곳에서 동시에 쓰고, 금방 다시 쓸 것 같으면 조금 붙잡아 두는" 로더.**

상위 모듈(AvatarDress 등)은 Addressables를 전혀 모른 채 `IAssetProvider` 하나만 보고 일한다.

---

## 2. 왜 Addressables를 그냥 쓰지 않는가

Addressables에도 자체 참조 카운트가 있다. 그런데 두 가지가 부족했다.

### 문제 1 — `Addressables.Release`는 즉시 해제한다

아바타 옷을 갈아입히는 화면을 생각해 보자. 사용자가 모자 A → B → 다시 A를 누른다.

```
A 입음   → 로드
B 입음   → A 해제(즉시 디스크에서 내려감), B 로드
A 다시   → A를 처음부터 다시 로드   ← 방금 버린 걸 또 읽는다
```

옷을 연달아 바꿔 보는 UI에서는 이 왕복이 그대로 끊김으로 보인다.
그래서 **참조가 0이 돼도 바로 버리지 않고 30초 기다린다.** 그 사이에 다시 요청되면 로드 없이 되살린다.

### 문제 2 — 테스트에서 Addressables를 띄울 수 없다

로더의 규칙(참조 카운트, 유예, 취소, 대기열)은 EditMode에서 빠르게 검증하고 싶은데,
Addressables는 실제 카탈로그와 빌드된 번들을 요구한다.
그래서 "로드 한 건"을 `IAssetSource`로 잘라내고, 테스트에서는 가짜를 끼운다.

---

## 3. 2층 참조 카운트

이 설계에서 가장 헷갈리는 부분이니 먼저 짚는다.

```
┌─────────────────────────────────────────────┐
│ 호출자들 (DressController, UI, …)            │
│   handle1   handle2   handle3               │
└───────┬─────────┬─────────┬─────────────────┘
        │         │         │
        ▼         ▼         ▼
┌─────────────────────────────────────────────┐
│ AddressablesAssetProvider                   │
│   Entry("hat_a", Texture2D)                 │
│     RefCount = 3   ← 여기가 "진짜 사용자 수"  │
└───────────────────┬─────────────────────────┘
                    │  LoadAssetAsync 는 (key,Type)당 단 한 번
                    ▼
┌─────────────────────────────────────────────┐
│ Addressables 내부 카운트 = 1  (항상 1로 유지) │
└─────────────────────────────────────────────┘
```

| 계층 | 세는 것 | 값 |
|---|---|---|
| `Entry.RefCount` | 실제로 이 에셋을 들고 있는 사용자 수 | 0, 1, 2, 3 … |
| Addressables 자체 카운트 | 우리가 호출한 `LoadAssetAsync` 횟수 | **항상 1** |

provider는 같은 `(key, Type)`에 대해 `LoadAssetAsync`를 **딱 한 번만** 부른다.
두 번째 요청자는 이미 만들어진 `Entry`에 붙어서 `RefCount`만 올린다.

---

## 4. 구성 요소

### 공개 인터페이스 — 상위 모듈이 보는 전부

```csharp
public interface IAssetProvider
{
    UniTask<IAssetHandle<T>> LoadAsync<T>(object key, int priority = 0, CancellationToken ct = default)
        where T : UnityEngine.Object;
}

public interface IAssetHandle<out T> : IDisposable where T : UnityEngine.Object
{
    T Asset { get; }
    bool IsDisposed { get; }
}
```

핵심 규약 세 가지:

1. **핸들 하나 = 소유권 하나.** 다 쓰면 `Dispose()`. 여러 번 불러도 안전하다.
2. **실패하면 예외를 던진다.** 콜백 + 상태 폴링을 쓰지 않는다.
3. **취소하면 참조를 잡지 않는다.** 취소 직후 로드가 끝나도 누수되지 않는다 (§6 참고).

### 내부 경계 — `IAssetSource`

```csharp
internal interface IAssetSource
{
    object Load<T>(object key, Action<Object, Exception> completed) where T : Object;
    void Release(object token);
}
```

"로드 시작"과 "해제" 두 가지만 안다. 참조 카운트·대기열·유예는 전부 provider의 몫이다.

| 구현체 | 쓰이는 곳 | 하는 일 |
|---|---|---|
| `AddressablesAssetSource` | 런타임 | `Addressables.LoadAssetAsync` / `Release` 래핑 |
| `FakeAssetSource` | EditMode 테스트 | 로드를 끝내지 않고 들고 있다가 테스트가 `Complete()`/`Fail()`로 끝낸다 |

`Load`가 돌려주는 `object token`은 나중에 `Release`에 그대로 넘길 불투명한 값이다
(실제로는 `AsyncOperationHandle`, 테스트에서는 `FakeAssetSource.Load` 객체).

### 설정

```csharp
public sealed class AssetProviderOptions
{
    public float ReleaseDelaySeconds = 30f;  // 참조 0 → 실제 해제까지 유예
    public int   MaxConcurrentLoads  = 3;    // 동시 로드 상한
}
```

---

## 5. 수명주기 — 싱글턴이 아니다

provider는 **소유자마다 하나씩** 만든다. 전역 싱글턴이 아니다.
소유 MonoBehaviour가 죽으면 그 provider가 들고 있던 에셋도 함께 정리된다.

```csharp
public class PlayerOutfit : MonoBehaviour
{
    private AddressablesAssetProvider provider;

    private void Start()
    {
        provider = new AddressablesAssetProvider();
        avatar.Initialize(provider, settings.SlotRules);
    }

    private void Update()   => provider?.Tick();     // ← 지연 해제를 굴리는 심장박동
    private void OnDestroy()
    {
        provider?.Dispose();
        provider = null;
    }
}
```

> **`Tick()`을 부르지 않으면 아무것도 해제되지 않는다.**
> 유예 시간이 지났는지 검사하는 곳이 `Tick()`뿐이다. provider를 만들었으면 반드시 매 프레임 돌려라.

실제 호출자:
- `SandBox/Assets/Demo/Runtime/PlayerOutfit.cs` (77 / 83 / 85행)
- `SandBox/Assets/AvatarDress/Demo/DressDemo.cs` (41 / 51 / 53행)

---

## 6. 에셋 하나의 일생

```
LoadAsync("hat_a")
      │
      ▼
   ┌────────┐  동시 로드 상한에 걸리면 대기
   │ Queued │  (우선순위 높은 것부터, 같으면 먼저 온 순)
   └───┬────┘
       ▼
   ┌─────────┐
   │ Loading │  source.Load() 진행 중
   └───┬─────┘
       ▼
   ┌────────┐
   │ Loaded │  RefCount++ 하고 핸들을 넘겨줌
   └───┬────┘
       │  마지막 핸들 Dispose → RefCount == 0
       │  이 순간 ReleasedAt 에 현재 시각을 찍는다
       ▼
   ┌──────────────────────┐
   │ 유예 중 (30초)        │──── 다시 요청되면 ──→ 되살아남 (로드 없음)
   └───┬──────────────────┘
       │  Tick(now) 에서 now - ReleasedAt >= 30 확인
       ▼
   ┌──────────┐
   │ Released │  source.Release(token), 딕셔너리에서 제거
   └──────────┘
```

### 취소를 어떻게 처리하는가

취소는 두 지점에서 문제가 될 수 있다.

**(a) 로드가 끝나기 전에 취소** — 호출자는 `OperationCanceledException`을 받고 `RefCount`는 오르지 않는다.
그런데 로드 자체는 계속 진행돼서 결국 완료된다. 아무도 가져가지 않은 이 에셋이 영원히 남으면 누수다.

해결: **로드 완료 시점에도 `ReleasedAt`을 찍는다.**

```csharp
entry.State = EntryState.Loaded;
entry.ReleasedAt = Now;  // 아무도 안 가져가면 그대로 유예 대상이 된다
entry.Completion.TrySetResult(asset);
```

누군가 정상적으로 가져가면 `RefCount`가 1 이상이 되므로 유예 검사에서 걸러진다.
아무도 안 가져가면 `RefCount == 0`인 채 30초 뒤 조용히 회수된다.

**(b) 완료와 해제가 같은 프레임에 겹침** — 기다리던 작업이 깨어났는데 그사이 entry가 `Released`가 된 극단적 경우.
이때는 재귀로 새로 요청한다 (`AwaitEntry`).

---

## 7. 대기열과 우선순위

동시 로드는 `MaxConcurrentLoads`(기본 3)개로 제한한다. 썸네일 그리드처럼 요청이 한꺼번에 몰릴 때,
정작 급한 것(지금 입고 있는 옷)이 뒤로 밀리지 않게 하기 위함이다.

- 값이 **클수록 먼저** 나간다.
- 같은 우선순위끼리는 먼저 온 순서.
- **대기 중에 더 급한 요청이 같은 key로 합류하면 우선순위가 끌어올려진다.**

```csharp
provider.LoadAsync<Texture2D>("c");             // 우선순위 0 으로 대기열에
provider.LoadAsync<Texture2D>("c", priority: 9); // 같은 key, 더 급함 → "c" 가 앞으로 당겨짐
```

---

## 8. 디버그 들여다보기

```csharp
provider.LoadedEntryCount   // 지금 들고 있는 항목 수
provider.QueuedCount        // 대기 중
provider.ActiveLoadCount    // 로드 진행 중
provider.TotalLoadCount     // 누적 실제 로드 수 (공유·부활은 세지 않음)
provider.TotalReleaseCount  // 누적 실제 해제 수

var list = new List<AssetEntryInfo>();
provider.GetEntries(list);  // 항목별 상태 스냅샷
```

`AssetEntryInfo.ReleaseIn`은 **유예 카운트다운 남은 초**다. 잡혀 있는 항목은 `-1`.

`DressDemo` 씬에서 **F1**을 누르면 `LoaderStatsOverlay`가 이 정보를 화면에 띄운다.

---

## 9. 테스트

`SandBox/Assets/AssetLoader/Tests/EditMode/AddressablesAssetProviderTests.cs`

테스트는 **시간을 직접 움직인다.** 실제로 30초를 기다리지 않는다.

```csharp
private float now = 100f;
provider = new AddressablesAssetProvider(source, options, () => now);  // 시계 주입

private void Advance(float seconds)
{
    now += seconds;
    provider.Tick();
}
```

검증하는 규칙:

| 테스트 | 확인하는 것 |
|---|---|
| `SameKey_SharesOneLoad_…` | 같은 key는 로드 1회, 마지막 핸들 + 유예 뒤에만 해제 |
| `Reacquire_WithinDelay_Revives_WithoutNewLoad` | 유예 중 재요청은 새 로드 없이 부활, 유예는 마지막 반납 시점부터 다시 셈 |
| `Reacquire_AfterRelease_LoadsAgain` | 완전히 해제된 뒤에는 새로 로드 |
| `HandleDispose_Twice_CountsOnce` | 같은 핸들을 두 번 반납해도 남의 몫을 빼앗지 않음 |
| `CancelledRequest_HoldsNoRef_…` | 취소된 요청은 참조를 잡지 않고, 늦게 도착한 결과도 유예 뒤 회수 |
| `LoadFailure_Throws_AndNextRequestRetries` | 실패 항목은 남지 않고 다음 요청은 새로 로드 |
| `Queue_LimitsConcurrentLoads_…` | 동시 로드 상한, 우선순위 순서 |
| `Dispose_ReleasesLoaded_AndCancelsPending` | Dispose가 잡힌 것·유예 중인 것 모두 해제, 진행 중 요청은 취소 |
| `RepeatedSwaps_LeaveOnlyCurrentItemHeld` | 아이템 5개를 20번 갈아입어도 로드는 5회, 끝에는 현재 것만 남음 |

마지막 테스트가 §2에서 말한 설계 의도를 그대로 못박은 것이다.

---

## 10. 아직 없는 것 — `IContentUpdater`

```csharp
public interface IContentUpdater
{
    UniTask<IReadOnlyList<string>> UpdateCatalogsAsync(CancellationToken ct = default);
    UniTask<long> GetDownloadSizeAsync(IEnumerable<object> keys, CancellationToken ct = default);
    UniTask DownloadAsync(IEnumerable<object> keys, IProgress<float> progress = null,
                          int maxRetry = 3, CancellationToken ct = default);
}
```

**인터페이스만 있고 구현체는 아직 없다.** 원격 콘텐츠 배포를 붙일 때의 계약을 미리 적어둔 것이다.

의도적으로 `IAssetProvider`와 분리했다 — "에셋 한 건을 빌려 쓰는 일"과
"콘텐츠를 통째로 갱신·다운로드하는 일"은 수명주기도 실패 처리도 다르기 때문이다.

구현할 때 지킬 것: Addressables 핸들을 메서드 안에서 `using`으로 놓아, 호출자에게 핸들이 새어나가지 않게 한다.

---

## 11. 자주 하는 실수

| 증상 | 원인 |
|---|---|
| 메모리가 계속 는다 | `Tick()`을 안 부르고 있다 (§5) |
| 씬을 나가도 에셋이 안 내려간다 | `OnDestroy`에서 `Dispose()`를 안 했다 |
| 같은 에셋이 자꾸 다시 로드된다 | 핸들을 받자마자 `Dispose`하고 `Asset`만 들고 다닌다. 쓰는 동안은 핸들을 살려 둬야 한다 |
| 테스트에서 유예 해제가 안 걸린다 | 시각만 올리고 `Tick()`을 안 불렀다. `Advance()`를 쓸 것 |
| `ObjectDisposedException` | `Dispose()`된 provider에 `LoadAsync`를 불렀다 |
