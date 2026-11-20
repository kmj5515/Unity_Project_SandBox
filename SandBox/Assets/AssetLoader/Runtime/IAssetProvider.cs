using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Object = UnityEngine.Object;

namespace AssetLoader
{
    /// <summary>
    /// 에셋 로딩 추상화. 상위 모듈(AvatarDress 등)은 Addressables를 직접 알지 못하고 이 인터페이스만 사용한다.
    /// </summary>
    public interface IAssetProvider
    {
        /// <summary>
        /// key에 해당하는 에셋을 로드한다.
        /// - 같은 key의 동시 요청은 하나의 로드를 공유하고 참조 카운트만 증가한다.
        /// - ct 취소 시 OperationCanceledException. 이미 로드가 끝나 핸들이 만들어졌다면 provider가 내부에서 해제한다(누수 없음).
        /// - 실패 시 예외를 던진다(콜백 + State 폴링 방식 대체).
        /// </summary>
        /// <param name="priority">값이 클수록 먼저 로드 대기열에서 빠진다.</param>
        UniTask<IAssetHandle<T>> LoadAsync<T>(object key, int priority = 0, CancellationToken ct = default)
            where T : Object;
    }

    /// <summary>
    /// 로드된 에셋에 대한 소유권 1개. Dispose 시 참조 카운트가 감소한다. Dispose는 여러 번 호출해도 안전해야 한다.
    /// </summary>
    public interface IAssetHandle<out T> : IDisposable where T : Object
    {
        T Asset { get; }
        bool IsDisposed { get; }
    }
}
