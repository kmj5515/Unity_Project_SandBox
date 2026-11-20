using System.Runtime.CompilerServices;

// 테스트에서 internal 경계(IAssetSource, 시계 주입, GetEntries)에 접근하기 위함.
[assembly: InternalsVisibleTo("AssetLoader.Tests")]
