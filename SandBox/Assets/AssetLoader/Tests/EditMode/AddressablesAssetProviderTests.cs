using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AssetLoader.Tests
{
    /// <summary>
    /// 로더 자체 규칙: 참조 카운트, 지연 해제·부활, 취소, 실패, 대기열, Dispose.
    /// Addressables 대신 FakeAssetSource, 시계는 테스트가 직접 움직인다.
    /// </summary>
    public sealed class AddressablesAssetProviderTests
    {
        private const float Delay = 30f;

        private FakeAssetSource source;
        private AddressablesAssetProvider provider;
        private float now;
        private readonly List<Object> created = new();

        [SetUp]
        public void SetUp()
        {
            now = 100f;
            source = new FakeAssetSource();
            provider = Create(maxConcurrent: 3);
        }

        [TearDown]
        public void TearDown()
        {
            provider.Dispose();
            foreach (var o in created) Object.DestroyImmediate(o);
            created.Clear();
        }

        private AddressablesAssetProvider Create(int maxConcurrent)
        {
            var options = new AssetProviderOptions { ReleaseDelaySeconds = Delay, MaxConcurrentLoads = maxConcurrent };
            return new AddressablesAssetProvider(source, options, () => now);
        }

        private Texture2D Asset()
        {
            var t = new Texture2D(1, 1);
            created.Add(t);
            return t;
        }

        private void Advance(float seconds)
        {
            now += seconds;
            provider.Tick();
        }

        private async UniTask<IAssetHandle<Texture2D>> LoadNow(string key)
        {
            var task = provider.LoadAsync<Texture2D>(key);
            if (source.Pending.Contains(key)) source.Complete(key, Asset()); // 유예 중 부활이면 로드가 없음
            return await task;
        }

        [UnityTest]
        public IEnumerator SameKey_SharesOneLoad_AndReleasesAfterLastHandlePlusDelay() => UniTask.ToCoroutine(async () =>
        {
            var t1 = provider.LoadAsync<Texture2D>("a");
            var t2 = provider.LoadAsync<Texture2D>("a");
            source.Complete("a", Asset());
            var h1 = await t1;
            var h2 = await t2;

            Assert.AreEqual(1, source.StartedCount("a"), "같은 키는 로드 한 번");
            Assert.AreSame(h1.Asset, h2.Asset);

            h1.Dispose();
            Advance(Delay + 1f);
            Assert.AreEqual(0, source.ReleasedCount("a"), "핸들이 남아 있으면 해제하지 않음");

            h2.Dispose();
            Advance(Delay - 1f);
            Assert.AreEqual(0, source.ReleasedCount("a"), "유예 시간 전에는 해제하지 않음");
            Advance(1f);
            Assert.AreEqual(1, source.ReleasedCount("a"));
            Assert.AreEqual(0, provider.LoadedEntryCount);
            Assert.AreEqual(1, provider.TotalReleaseCount);
        });

        [UnityTest]
        public IEnumerator Reacquire_WithinDelay_Revives_WithoutNewLoad() => UniTask.ToCoroutine(async () =>
        {
            var h = await LoadNow("a");
            h.Dispose();
            Advance(Delay - 5f);

            var again = await provider.LoadAsync<Texture2D>("a");
            Assert.AreEqual(1, source.StartedCount("a"), "유예 중 재요청은 새 로드 없이 부활");
            Advance(Delay * 2f);
            Assert.AreEqual(0, source.ReleasedCount("a"), "다시 잡혀 있으면 해제하지 않음");

            again.Dispose();
            Advance(Delay);
            Assert.AreEqual(1, source.ReleasedCount("a"), "유예는 마지막 반납 시점부터 다시 셈");
        });

        [UnityTest]
        public IEnumerator Reacquire_AfterRelease_LoadsAgain() => UniTask.ToCoroutine(async () =>
        {
            var h = await LoadNow("a");
            h.Dispose();
            Advance(Delay);
            Assert.AreEqual(1, source.ReleasedCount("a"));

            var again = await LoadNow("a");
            Assert.AreEqual(2, source.StartedCount("a"));
            Assert.IsNotNull(again.Asset);
            Assert.AreEqual(2, provider.TotalLoadCount);
        });

        [UnityTest]
        public IEnumerator HandleDispose_Twice_CountsOnce() => UniTask.ToCoroutine(async () =>
        {
            var t1 = provider.LoadAsync<Texture2D>("a");
            var t2 = provider.LoadAsync<Texture2D>("a");
            source.Complete("a", Asset());
            var h1 = await t1;
            var h2 = await t2;

            h1.Dispose();
            h1.Dispose();
            Assert.IsTrue(h1.IsDisposed);
            Advance(Delay);
            Assert.AreEqual(0, source.ReleasedCount("a"), "두 번 반납해도 다른 핸들 몫을 빼앗지 않음");

            h2.Dispose();
            Advance(Delay);
            Assert.AreEqual(1, source.ReleasedCount("a"));
        });

        [UnityTest]
        public IEnumerator CancelledRequest_HoldsNoRef_AndLateResultIsReleasedAfterDelay() => UniTask.ToCoroutine(async () =>
        {
            var cts = new CancellationTokenSource();
            var task = provider.LoadAsync<Texture2D>("a", ct: cts.Token);
            cts.Cancel();

            bool cancelled = false;
            try { await task; }
            catch (OperationCanceledException) { cancelled = true; }
            Assert.IsTrue(cancelled);

            // 취소 뒤에 로드가 끝나도 누가 가져가지 않으니 유예 뒤 해제된다.
            source.Complete("a", Asset());
            Assert.AreEqual(1, provider.LoadedEntryCount);
            Advance(Delay);
            Assert.AreEqual(1, source.ReleasedCount("a"));
            Assert.AreEqual(0, provider.LoadedEntryCount);
        });

        [UnityTest]
        public IEnumerator LoadFailure_Throws_AndNextRequestRetries() => UniTask.ToCoroutine(async () =>
        {
            var task = provider.LoadAsync<Texture2D>("a");
            source.Fail("a");

            bool failed = false;
            try { await task; }
            catch (InvalidOperationException) { failed = true; }
            Assert.IsTrue(failed);
            Assert.AreEqual(0, provider.LoadedEntryCount, "실패한 항목은 남지 않음");
            Assert.AreEqual(0, provider.ActiveLoadCount);

            var h = await LoadNow("a");
            Assert.AreEqual(2, source.StartedCount("a"), "다음 요청은 새로 로드");
            Assert.IsNotNull(h.Asset);
        });

        [Test]
        public void Queue_LimitsConcurrentLoads_AndHigherPriorityGoesFirst()
        {
            provider.Dispose();
            provider = Create(maxConcurrent: 2);

            provider.LoadAsync<Texture2D>("a").Forget();
            provider.LoadAsync<Texture2D>("b").Forget();
            provider.LoadAsync<Texture2D>("c").Forget();
            provider.LoadAsync<Texture2D>("d", priority: 5).Forget();

            Assert.AreEqual(2, source.Loads.Count, "동시 로드는 최대 2개");
            Assert.AreEqual(2, provider.QueuedCount);

            source.Complete("a", Asset());
            Assert.AreEqual("d", source.Loads[2].Key, "자리가 나면 우선순위 높은 것부터");

            source.Complete("b", Asset());
            Assert.AreEqual("c", source.Loads[3].Key);
            Assert.AreEqual(0, provider.QueuedCount);
        }

        [Test]
        public void QueuedRequest_RaisedPriority_WhenMoreUrgentRequestJoins()
        {
            provider.Dispose();
            provider = Create(maxConcurrent: 1);

            provider.LoadAsync<Texture2D>("a").Forget();
            provider.LoadAsync<Texture2D>("b").Forget();
            provider.LoadAsync<Texture2D>("c").Forget();
            provider.LoadAsync<Texture2D>("c", priority: 9).Forget(); // 같은 키가 더 급하게 합류

            source.Complete("a", Asset());
            Assert.AreEqual("c", source.Loads[1].Key);
        }

        [UnityTest]
        public IEnumerator Dispose_ReleasesLoaded_AndCancelsPending() => UniTask.ToCoroutine(async () =>
        {
            var held = await LoadNow("a");
            var waiting = await LoadNow("b");
            waiting.Dispose(); // 유예 중
            var loading = provider.LoadAsync<Texture2D>("c");

            provider.Dispose();

            Assert.AreEqual(1, source.ReleasedCount("a"), "잡혀 있던 것도 해제");
            Assert.AreEqual(1, source.ReleasedCount("b"), "유예 중이던 것도 해제");
            bool cancelled = false;
            try { await loading; }
            catch (OperationCanceledException) { cancelled = true; }
            Assert.IsTrue(cancelled, "로드 중이던 요청은 취소");

            held.Dispose(); // Dispose 뒤 반납은 무시
            Assert.AreEqual(1, source.ReleasedCount("a"));
            Assert.Throws<ObjectDisposedException>(() => provider.LoadAsync<Texture2D>("a"));
        });

        [UnityTest]
        public IEnumerator GetEntries_ReportsStateRefCountAndCountdown() => UniTask.ToCoroutine(async () =>
        {
            var held = await LoadNow("a");
            var waiting = await LoadNow("b");
            waiting.Dispose();
            provider.LoadAsync<Texture2D>("c").Forget();
            now += 10f;

            var list = new List<AssetEntryInfo>();
            provider.GetEntries(list);
            Assert.AreEqual(3, list.Count);

            var a = list.Find(e => Equals(e.Key, "a"));
            Assert.AreEqual(AssetEntryState.Loaded, a.State);
            Assert.AreEqual(1, a.RefCount);
            Assert.Less(a.ReleaseIn, 0f, "잡혀 있으면 카운트다운 없음");

            var b = list.Find(e => Equals(e.Key, "b"));
            Assert.AreEqual(0, b.RefCount);
            Assert.AreEqual(Delay - 10f, b.ReleaseIn, 1e-3f);

            Assert.AreEqual(AssetEntryState.Loading, list.Find(e => Equals(e.Key, "c")).State);
            Assert.AreEqual(typeof(Texture2D), a.Type);
            held.Dispose();
        });

        [UnityTest]
        public IEnumerator RepeatedSwaps_LeaveOnlyCurrentItemHeld() => UniTask.ToCoroutine(async () =>
        {
            // 같은 슬롯에서 아이템 5개를 번갈아 20번 바꾸는 상황: 늘 하나만 잡고 나머지는 유예 뒤 모두 해제.
            IAssetHandle<Texture2D> current = null;
            for (int i = 0; i < 20; i++)
            {
                var next = await LoadNow("item" + (i % 5));
                current?.Dispose();
                current = next;
                Advance(1f);
            }
            Assert.AreEqual(5, provider.TotalLoadCount, "유예 중 재사용으로 5개만 로드");

            Advance(Delay);
            var list = new List<AssetEntryInfo>();
            provider.GetEntries(list);
            Assert.AreEqual(1, list.Count, "현재 아이템만 남음");
            Assert.AreEqual("item4", list[0].Key);
            Assert.AreEqual(4, source.TotalReleased);
            current.Dispose();
        });
    }
}
