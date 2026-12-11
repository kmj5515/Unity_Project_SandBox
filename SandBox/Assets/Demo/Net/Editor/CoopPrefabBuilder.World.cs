using UnityEngine;

namespace Demo.Net.Editor
{
    public static partial class CoopPrefabBuilder
    {
        /// <summary>NetWorld 프리팹 구성(NetworkObject와 NetWorld는 이미 붙어 있다). 날씨·계절·시간, 돌아다니는 것(NPC·동물) 동기화를 붙인다.
        /// 여기에 더하면 프리팹을 다시 만들고(Tools/Demo/같이 하기 프리팹 만들기) CoopFoundationTests에도 적는다.</summary>
        static partial void ConfigureWorld(GameObject root)
        {
            root.AddComponent<NetWeather>();
            root.AddComponent<NetAmbient>();
        }
    }
}
