using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AssetLoader
{
    [Serializable]
    public sealed class AssetProviderOptions
    {
        /// <summary>참조 카운트가 0이 된 뒤 실제 Release까지 유예 시간(초). 옷을 연달아 바꿔 볼 때 같은 에셋을 다시 로드하지 않게 한다.</summary>
        public float ReleaseDelaySeconds = 30f;

        /// <summary>동시에 진행할 수 있는 Addressables 로드 수. 썸네일 그리드처럼 요청이 몰릴 때 우선순위가 높은 것부터 처리한다.</summary>
        public int MaxConcurrentLoads = 3;
    }

    /// <summary>디버그 표시용 항목 상태.</summary>
    public enum AssetEntryState { Queued, Loading, Loaded }

    /// <summary>디버그 표시용 항목 하나의 스냅샷.</summary>
    public readonly struct AssetEntryInfo
    {
        public AssetEntryInfo(object key, Type type, AssetEntryState state, int refCount, float releaseIn)
        {
            Key = key;
            Type = type;
            State = state;
            RefCount = refCount;
            ReleaseIn = releaseIn;
        }

        public object Key { get; }
        public Type Type { get; }
        public AssetEntryState State { get; }
        public int RefCount { get; }

        /// <summary>참조 0으로 해제를 기다리는 중이면 남은 초, 아니면 -1.</summary>
        public float ReleaseIn { get; }
    }

    /// <summary>
    /// Addressables 기반 IAssetProvider.
    ///  1) (key, type)별 Entry 공유 + 참조 카운트
    ///  2) 우선순위 대기열(높은 값 먼저) + 최대 동시 로드 수 제한
    ///  3) refCount 0 → ReleaseDelaySeconds 뒤 Addressables.Release (그 사이 재요청되면 부활)
    ///  4) 취소된 요청은 refCount 를 올리지 않는다. 아무도 가져가지 않은 로드 결과는 지연 해제로 회수된다.
    /// 시간은 Tick(now)로 주입받는다. 기본 시계는 Time.realtimeSinceStartup.
    /// </summary>
    public sealed class AddressablesAssetProvider : IAssetProvider, IDisposable
    {
        private readonly AssetProviderOptions options;
        private readonly IAssetSource source;
        private readonly Func<float> clock;
        private readonly Dictionary<(object, Type), Entry> entries = new();
        private readonly List<Entry> queue = new();
        private readonly List<Entry> releaseBuffer = new();
        private int activeLoads;
        private bool disposed;

        public AddressablesAssetProvider(AssetProviderOptions options = null)
            : this(new AddressablesAssetSource(), options, null)
        {
        }

        /// <summary>테스트용: 로드 소스와 시계를 바꿔 끼운다.</summary>
        internal AddressablesAssetProvider(IAssetSource source, AssetProviderOptions options, Func<float> clock)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.options = options ?? new AssetProviderOptions();
            this.clock = clock ?? (() => Time.realtimeSinceStartup);
        }

        public int LoadedEntryCount => entries.Count;
        public int QueuedCount => queue.Count;
        public int ActiveLoadCount => activeLoads;

        /// <summary>지금까지 시작한 실제 로드 수(같은 키 공유·부활은 세지 않음).</summary>
        public int TotalLoadCount { get; private set; }

        /// <summary>지금까지 실제로 해제한 수(지연 해제 + Dispose).</summary>
        public int TotalReleaseCount { get; private set; }

        public float ReleaseDelaySeconds => options.ReleaseDelaySeconds;

        private float Now => clock();

        public UniTask<IAssetHandle<T>> LoadAsync<T>(object key, int priority = 0, CancellationToken ct = default)
            where T : Object
        {
            if (disposed) throw new ObjectDisposedException(nameof(AddressablesAssetProvider));
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (ct.IsCancellationRequested) return UniTask.FromCanceled<IAssetHandle<T>>(ct);

            var id = (key, typeof(T));
            if (!entries.TryGetValue(id, out var entry))
            {
                entry = new Entry
                {
                    Id = id,
                    Priority = priority,
                    Completion = new UniTaskCompletionSource<Object>(),
                };
                var e = entry;
                entry.Start = () => source.Load<T>(key, (asset, error) => OnLoadCompleted(e, asset, error));
                entries.Add(id, entry);
                Enqueue(entry);
                Pump();
            }
            else if (entry.State == EntryState.Queued && priority > entry.Priority)
            {
                // 대기 중인 요청에 더 급한 요청이 합류하면 우선순위를 끌어올린다.
                queue.Remove(entry);
                entry.Priority = priority;
                Enqueue(entry);
            }

            return AwaitEntry<T>(entry, ct);
        }

        private async UniTask<IAssetHandle<T>> AwaitEntry<T>(Entry entry, CancellationToken ct) where T : Object
        {
            var asset = await entry.Completion.Task.AttachExternalCancellation(ct);
            if (entry.State == EntryState.Released)
            {
                // 완료 직후 같은 프레임에 해제된 극단적인 경우: 새로 요청한다.
                return await LoadAsync<T>(entry.Id.Key, entry.Priority, ct);
            }

            entry.RefCount++;
            return new Handle<T>(this, entry, (T)asset);
        }

        private void Enqueue(Entry entry)
        {
            // 같은 우선순위는 먼저 온 것이 먼저.
            int index = queue.FindIndex(e => e.Priority < entry.Priority);
            if (index < 0) queue.Add(entry);
            else queue.Insert(index, entry);
        }

        private void Pump()
        {
            while (!disposed && activeLoads < Math.Max(1, options.MaxConcurrentLoads) && queue.Count > 0)
            {
                var entry = queue[0];
                queue.RemoveAt(0);
                StartLoad(entry);
            }
        }

        private void StartLoad(Entry entry)
        {
            entry.State = EntryState.Loading;
            activeLoads++;
            TotalLoadCount++;

            try
            {
                // 완료 콜백이 이 호출 안에서(동기로) 올 수도 있다. 토큰은 해제 때만 쓰므로 순서는 상관없다.
                entry.Token = entry.Start();
            }
            catch (Exception e)
            {
                activeLoads--;
                Fail(entry, e);
            }
        }

        private void OnLoadCompleted(Entry entry, Object asset, Exception error)
        {
            activeLoads--;
            if (disposed || entry.State == EntryState.Released) return;

            if (error == null && asset != null)
            {
                entry.State = EntryState.Loaded;
                entry.ReleasedAt = Now; // 아무도 가져가지 않으면(전부 취소) 지연 해제 대상이 된다
                entry.Completion.TrySetResult(asset);
            }
            else
            {
                // 실패한 로드의 정리는 소스가 한다.
                Fail(entry, error ?? new InvalidOperationException($"Failed to load '{entry.Id.Key}'."));
            }
            Pump();
        }

        private void Fail(Entry entry, Exception e)
        {
            entry.State = EntryState.Released;
            entries.Remove(entry.Id);
            entry.Completion.TrySetException(e);
        }

        /// <summary>지연 해제 처리. 런타임에선 매 프레임(또는 주기적으로) 호출.</summary>
        public void Tick() => Tick(Now);

        public void Tick(float now)
        {
            if (disposed) return;

            foreach (var entry in entries.Values)
            {
                if (entry.State == EntryState.Loaded && entry.RefCount == 0 &&
                    now - entry.ReleasedAt >= options.ReleaseDelaySeconds)
                    releaseBuffer.Add(entry);
            }

            foreach (var entry in releaseBuffer) ReleaseNow(entry);
            releaseBuffer.Clear();
        }

        private void ReleaseNow(Entry entry)
        {
            entries.Remove(entry.Id);
            entry.State = EntryState.Released;
            ReleaseToken(entry);
        }

        private void ReleaseToken(Entry entry)
        {
            if (entry.Token == null) return;
            source.Release(entry.Token);
            entry.Token = null;
            TotalReleaseCount++;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;

            foreach (var entry in queue) entry.Completion.TrySetCanceled();
            queue.Clear();

            foreach (var entry in entries.Values)
            {
                if (entry.State != EntryState.Loaded) entry.Completion.TrySetCanceled();
                entry.State = EntryState.Released;
                ReleaseToken(entry);
            }
            entries.Clear();
        }

        /// <summary>디버그 표시용: 지금 가진 항목을 results 에 채운다(먼저 비움).</summary>
        public void GetEntries(List<AssetEntryInfo> results)
        {
            if (results == null) throw new ArgumentNullException(nameof(results));
            results.Clear();
            float now = Now;
            foreach (var entry in entries.Values)
            {
                var state = entry.State switch
                {
                    EntryState.Queued => AssetEntryState.Queued,
                    EntryState.Loading => AssetEntryState.Loading,
                    _ => AssetEntryState.Loaded,
                };
                float releaseIn = state == AssetEntryState.Loaded && entry.RefCount == 0
                    ? Mathf.Max(0f, options.ReleaseDelaySeconds - (now - entry.ReleasedAt))
                    : -1f;
                results.Add(new AssetEntryInfo(entry.Id.Key, entry.Id.Type, state, entry.RefCount, releaseIn));
            }
        }

        private void ReleaseOne(Entry entry)
        {
            if (entry.State == EntryState.Released || entry.RefCount <= 0) return;
            if (--entry.RefCount == 0) entry.ReleasedAt = Now;
        }

        private enum EntryState { Queued, Loading, Loaded, Released }

        private sealed class Entry
        {
            public (object Key, Type Type) Id;
            public EntryState State;
            public int Priority;
            public int RefCount;
            public float ReleasedAt;
            public Func<object> Start;
            public object Token;
            public UniTaskCompletionSource<Object> Completion;
        }

        private sealed class Handle<T> : IAssetHandle<T> where T : Object
        {
            private readonly AddressablesAssetProvider owner;
            private readonly Entry entry;

            public Handle(AddressablesAssetProvider owner, Entry entry, T asset)
            {
                this.owner = owner;
                this.entry = entry;
                Asset = asset;
            }

            public T Asset { get; }
            public bool IsDisposed { get; private set; }

            public void Dispose()
            {
                if (IsDisposed) return;
                IsDisposed = true;
                owner.ReleaseOne(entry);
            }
        }
    }
}
