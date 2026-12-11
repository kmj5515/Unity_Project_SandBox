using UnityEngine;

namespace Demo.Net.Editor
{
    public static partial class CoopPrefabBuilder
    {
        /// <summary>NetWorld 프리팹 구성(NetworkObject와 NetWorld는 이미 붙어 있다). 날씨·계절·시간 동기화를 붙인다.</summary>
        static partial void ConfigureWorld(GameObject root)
        {
            root.AddComponent<NetWeather>();
        }
    }
}
