using System;
using System.IO;
using System.Reflection;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Demo.Net.Editor
{
    /// <summary>
    /// 같이 하기 프리팹을 만든다(Tools/Demo/같이 하기 프리팹 만들기, 또는 -executeMethod Demo.Net.Editor.CoopPrefabBuilder.Build).
    ///   Prefabs/NetPlayer.prefab: 사람마다 하나(NetworkObject + NetPlayer, 구성은 CoopPrefabBuilder.Player.cs)
    ///   Prefabs/NetWorld.prefab: 방에 하나(NetworkObject + NetWorld, 구성은 CoopPrefabBuilder.World.cs)
    ///   Resources/CoopNetwork.prefab: NetworkManager + UnityTransport + CoopNetwork(위 두 프리팹 참조)
    /// 다시 실행하면 같은 경로에 덮어쓴다. 프리팹 GUID가 유지되므로 네트워크 해시(GlobalObjectIdHash)도 그대로다.
    /// 호스트와 참가자는 같은 빌드여야 한다(해시가 같아야 서로의 오브젝트를 알아본다).
    /// </summary>
    public static partial class CoopPrefabBuilder
    {
        public const string Root = "Assets/Demo/Net";
        public const string PlayerPath = Root + "/Prefabs/NetPlayer.prefab";
        public const string WorldPath = Root + "/Prefabs/NetWorld.prefab";
        public const string NetworkPath = Root + "/Resources/" + CoopNetwork.ResourcePath + ".prefab";

        /// <summary>네트워크 틱(초당). 위치 보간과 대역폭의 절충.</summary>
        public const uint TickRate = 30;

        [MenuItem("Tools/Demo/같이 하기 프리팹 만들기")]
        public static void Build()
        {
            EnsureFolder(Root + "/Prefabs");
            EnsureFolder(Root + "/Resources");

            var player = SaveNetworkPrefab(PlayerPath, "NetPlayer", go =>
            {
                go.AddComponent<NetPlayer>();
                ConfigurePlayer(go);
            });
            var world = SaveNetworkPrefab(WorldPath, "NetWorld", go =>
            {
                go.AddComponent<NetWorld>();
                ConfigureWorld(go);
            });

            var root = new GameObject("CoopNetwork");
            try
            {
                var transport = root.AddComponent<UnityTransport>();
                var manager = root.AddComponent<NetworkManager>();
                manager.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = transport,
                    PlayerPrefab = player,
                    EnableSceneManagement = false,
                    ConnectionApproval = true,
                    TickRate = TickRate,
                };
                var coop = root.AddComponent<CoopNetwork>();
                coop.PlayerPrefab = player;
                coop.WorldPrefab = world;
                PrefabUtility.SaveAsPrefabAsset(root, NetworkPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Coop] 같이 하기 프리팹을 만들었습니다: {PlayerPath}, {WorldPath}, {NetworkPath}");
        }

        // 프리팹을 저장한 뒤 NetworkObject의 해시를 만든다(해시는 에셋 GUID에서 나오므로 저장 뒤에야 정해진다).
        private static GameObject SaveNetworkPrefab(string path, string name, Action<GameObject> configure)
        {
            var go = new GameObject(name);
            try
            {
                go.AddComponent<NetworkObject>();
                configure(go);
                PrefabUtility.SaveAsPrefabAsset(go, path);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var networkObject = asset.GetComponent<NetworkObject>();
            typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                ?.Invoke(networkObject, null);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);

            uint hash = GlobalObjectIdHash(networkObject);
            if (hash == 0) Debug.LogError($"[Coop] {path}의 네트워크 해시가 비었습니다. 프리팹을 열었다 저장해 주세요.");
            return asset;
        }

        /// <summary>프리팹의 네트워크 해시(테스트·점검용). 없으면 0.</summary>
        public static uint GlobalObjectIdHash(NetworkObject networkObject)
        {
            if (networkObject == null) return 0;
            using var so = new SerializedObject(networkObject);
            var property = so.FindProperty("GlobalObjectIdHash");
            return property != null ? property.uintValue : 0;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // 각 프리팹의 구성은 따로 둔다(플레이어: CoopPrefabBuilder.Player.cs, 세계: CoopPrefabBuilder.World.cs).
        static partial void ConfigurePlayer(GameObject root);
        static partial void ConfigureWorld(GameObject root);
    }
}
