using System;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace AssetLoader
{
    /// <summary>
    /// 실제 로드·해제 한 건을 맡는 하위 계층. 참조 카운트·대기열·지연 해제는 provider 가 하고,
    /// 소스는 "로드 시작"과 "해제"만 안다. 테스트에서 Addressables 대신 가짜를 끼우기 위한 경계.
    /// </summary>
    internal interface IAssetSource
    {
        /// <summary>
        /// 로드를 시작하고 해제 때 넘겨받을 토큰을 돌려준다. 끝나면 completed(asset, error)를 정확히 한 번 부른다
        /// (Load 안에서 동기로 불러도 된다). 실패한 로드는 소스가 스스로 정리하고, 토큰은 다시 쓰이지 않는다.
        /// </summary>
        object Load<T>(object key, Action<Object, Exception> completed) where T : Object;

        /// <summary>성공한 로드의 토큰을 해제한다.</summary>
        void Release(object token);
    }

    internal sealed class AddressablesAssetSource : IAssetSource
    {
        public object Load<T>(object key, Action<Object, Exception> completed) where T : Object
        {
            AsyncOperationHandle<T> op = Addressables.LoadAssetAsync<T>(key);
            op.Completed += h =>
            {
                if (h.Status == AsyncOperationStatus.Succeeded && h.Result != null)
                {
                    completed(h.Result, null);
                    return;
                }
                var error = h.OperationException ?? new InvalidOperationException($"Failed to load '{key}'.");
                if (h.IsValid()) Addressables.Release(h);
                completed(null, error);
            };
            return (AsyncOperationHandle)op;
        }

        public void Release(object token)
        {
            if (token is AsyncOperationHandle h && h.IsValid()) Addressables.Release(h);
        }
    }
}
