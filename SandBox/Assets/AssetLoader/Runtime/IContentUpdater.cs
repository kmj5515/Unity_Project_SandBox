using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace AssetLoader
{
    /// <summary>
    /// 카탈로그 갱신 / 사전 다운로드. 에셋 로딩(IAssetProvider)과 책임을 나눈다.
    /// 완료를 콜백이 아니라 async 반환값으로 알린다. 구현체는 Addressables 핸들을 안에서 놓아(using) 호출자에게 핸들이 새지 않게 한다.
    /// (아직 구현체 없음 — 원격 콘텐츠 배포를 붙일 때의 계약)
    /// </summary>
    public interface IContentUpdater
    {
        /// <summary>갱신된 카탈로그를 적용하고, 갱신된 카탈로그 id 목록을 반환한다(없으면 빈 목록).</summary>
        UniTask<IReadOnlyList<string>> UpdateCatalogsAsync(CancellationToken ct = default);

        /// <summary>label/key 들의 다운로드 필요 용량(byte).</summary>
        UniTask<long> GetDownloadSizeAsync(IEnumerable<object> keys, CancellationToken ct = default);

        /// <summary>재시도 포함 일괄 다운로드. progress는 0~1.</summary>
        UniTask DownloadAsync(IEnumerable<object> keys, IProgress<float> progress = null,
            int maxRetry = 3, CancellationToken ct = default);
    }
}
