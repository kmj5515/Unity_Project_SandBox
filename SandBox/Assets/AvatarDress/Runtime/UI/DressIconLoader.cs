using System;
using System.Collections.Generic;
using System.Threading;
using AssetLoader;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 커스터마이징 화면의 썸네일 로더. "지금 보이는 탭"의 아이콘만 들고 있는다.
    ///  - Show(items): 새 목록에 없는 아이콘은 반납(로딩 중이면 취소), 새로 필요한 것만 로드. 겹치는 아이콘은 그대로 유지.
    ///  - Clear / Dispose: 전부 반납. 화면을 닫을 때 부른다.
    /// 같은 아이콘을 다른 곳에서도 쓰고 있으면 provider 의 참조 카운트가 알아서 지켜 준다.
    /// </summary>
    public sealed class DressIconLoader : IDisposable
    {
        private sealed class Entry
        {
            public readonly CancellationTokenSource Cts = new();
            public IAssetHandle<Sprite> Handle;
            public bool Failed;
        }

        private readonly IAssetProvider provider;
        private readonly Func<DressItemDefinition, object> keyOf;
        private readonly int priority;
        private readonly Dictionary<DressItemDefinition, Entry> entries = new();
        private readonly List<DressItemDefinition> removeBuffer = new();
        private readonly HashSet<DressItemDefinition> keepBuffer = new();
        private bool disposed;

        /// <summary>아이콘 하나가 로드되면 호출. 셀을 다시 그리는 데 쓴다.</summary>
        public event Action<DressItemDefinition, Sprite> Loaded;

        /// <param name="keyOf">아이템 → 로드 키. 비우면 item.IconKey. 키가 null 인 아이템은 아이콘 없이 둔다.</param>
        /// <param name="priority">아이콘 로드 우선순위. 기본은 장착 로드(아이템 우선순위 0 이상)보다 뒤.</param>
        public DressIconLoader(IAssetProvider provider, Func<DressItemDefinition, object> keyOf = null, int priority = -1)
        {
            this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
            this.keyOf = keyOf ?? (item => item.IconKey);
            this.priority = priority;
        }

        /// <summary>들고 있는(로드 끝난) 아이콘 수.</summary>
        public int HeldCount
        {
            get
            {
                int n = 0;
                foreach (var e in entries.Values) if (e.Handle != null) n++;
                return n;
            }
        }

        /// <summary>로딩 중인 아이콘 수.</summary>
        public int PendingCount
        {
            get
            {
                int n = 0;
                foreach (var e in entries.Values) if (e.Handle == null && !e.Failed) n++;
                return n;
            }
        }

        public bool TryGet(DressItemDefinition item, out Sprite sprite)
        {
            sprite = null;
            if (item == null || !entries.TryGetValue(item, out var e) || e.Handle == null) return false;
            sprite = e.Handle.Asset;
            return sprite != null;
        }

        /// <summary>보이는 아이템 목록을 바꾼다. 목록 밖의 아이콘은 반납한다.</summary>
        public void Show(IReadOnlyList<DressItemDefinition> items)
        {
            if (disposed) return;

            keepBuffer.Clear();
            if (items != null)
                foreach (var item in items) if (item != null) keepBuffer.Add(item);

            removeBuffer.Clear();
            foreach (var item in entries.Keys) if (!keepBuffer.Contains(item)) removeBuffer.Add(item);
            foreach (var item in removeBuffer) Release(item);

            if (items == null) return;
            foreach (var item in items)
            {
                if (item == null || entries.ContainsKey(item)) continue;
                var key = keyOf(item);
                if (key == null) continue;
                var entry = new Entry();
                entries[item] = entry;
                LoadAsync(item, key, entry).Forget();
            }
        }

        public void Clear() => Show(null);

        public void Dispose()
        {
            if (disposed) return;
            Clear();
            disposed = true;
            Loaded = null;
        }

        private void Release(DressItemDefinition item)
        {
            if (!entries.Remove(item, out var entry)) return;
            // Cts 는 Dispose 하지 않는다: 로딩 중인 provider 가 아직 토큰을 볼 수 있다(타이머 없는 CTS 라 해제할 자원도 없다).
            entry.Cts.Cancel();
            entry.Handle?.Dispose();
            entry.Handle = null;
        }

        private async UniTaskVoid LoadAsync(DressItemDefinition item, object key, Entry entry)
        {
            IAssetHandle<Sprite> handle;
            try
            {
                handle = await provider.LoadAsync<Sprite>(key, priority, entry.Cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                entry.Failed = true;
                Debug.LogWarning($"[DressIconLoader] '{item.ItemId}' 썸네일 로드 실패 — 이름으로 표시합니다. ({e.Message})", item);
                return;
            }

            // 기다리는 사이 탭이 바뀌어 반납된 항목이면 바로 돌려준다.
            if (!entries.TryGetValue(item, out var current) || current != entry)
            {
                handle.Dispose();
                return;
            }
            entry.Handle = handle;
            Loaded?.Invoke(item, handle.Asset);
        }
    }
}
