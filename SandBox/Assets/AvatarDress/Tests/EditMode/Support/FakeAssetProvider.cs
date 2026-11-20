using System;
using System.Collections.Generic;
using System.Threading;
using AssetLoader;
using Cysharp.Threading.Tasks;
using Object = UnityEngine.Object;

namespace AvatarDress.Tests
{
    /// <summary>
    /// 요청을 쌓아 두고 테스트가 원하는 순서/시점에 완료시키는 provider.
    /// 경쟁 상태(로드 중 재요청, 로드 중 해제)를 결정적으로 재현하기 위한 것.
    /// </summary>
    internal sealed class FakeAssetProvider : IAssetProvider
    {
        public readonly List<Request> Requests = new();

        public UniTask<IAssetHandle<T>> LoadAsync<T>(object key, int priority = 0, CancellationToken ct = default)
            where T : Object
        {
            var request = new Request(key, priority, ct);
            Requests.Add(request);
            return Await<T>(request, ct);
        }

        private static async UniTask<IAssetHandle<T>> Await<T>(Request request, CancellationToken ct) where T : Object
        {
            var asset = await request.Source.Task.AttachExternalCancellation(ct);
            request.HandleCount++;
            return new Handle<T>((T)asset, request);
        }

        public sealed class Request
        {
            public Request(object key, int priority, CancellationToken token)
            {
                Key = key;
                Priority = priority;
                Token = token;
            }

            public object Key { get; }
            public int Priority { get; }
            public CancellationToken Token { get; }
            public bool IsCancellationRequested => Token.IsCancellationRequested;
            public int HandleCount { get; internal set; }
            public int ReleaseCount { get; internal set; }

            internal readonly UniTaskCompletionSource<Object> Source = new();

            public void Complete(Object asset) => Source.TrySetResult(asset);
            public void Fail() => Source.TrySetException(new InvalidOperationException("fake load failure"));
        }

        private sealed class Handle<T> : IAssetHandle<T> where T : Object
        {
            private readonly Request request;

            public Handle(T asset, Request request)
            {
                Asset = asset;
                this.request = request;
            }

            public T Asset { get; }
            public bool IsDisposed { get; private set; }

            public void Dispose()
            {
                if (IsDisposed) return;
                IsDisposed = true;
                request.ReleaseCount++;
            }
        }
    }
}
