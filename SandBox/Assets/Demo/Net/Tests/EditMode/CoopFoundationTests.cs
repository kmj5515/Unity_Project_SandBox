using Demo.Net.Editor;
using NUnit.Framework;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace Demo.Net.Tests
{
    public sealed class CoopFoundationTests
    {
        [Test]
        public void Approval_RequiresSameProtocolAndFreeSeat()
        {
            Assert.IsNull(NgoCoopLauncher.ApprovalError(CoopNetwork.ProtocolVersion, 0), "호스트 자신");
            Assert.IsNull(NgoCoopLauncher.ApprovalError(CoopNetwork.ProtocolVersion, NetSession.MaxPlayers - 1));
            StringAssert.Contains("가득", NgoCoopLauncher.ApprovalError(CoopNetwork.ProtocolVersion, NetSession.MaxPlayers));
            StringAssert.Contains("버전", NgoCoopLauncher.ApprovalError("sandbox-coop/0", 1));
            StringAssert.Contains("버전", NgoCoopLauncher.ApprovalError("", 1));
        }

        [TestCase("127.0.0.1", "127.0.0.1")]
        [TestCase("localhost", "127.0.0.1")]
        [TestCase(" 10.1.2.3 ", "10.1.2.3")]
        [TestCase("", null)]
        public void Resolve_IpAndLocalhost(string address, string expected) =>
            Assert.AreEqual(expected, NgoCoopLauncher.Resolve(address));

        [Test]
        public void Prefabs_ExistWithNetworkHashAndConfig()
        {
            var network = AssetDatabase.LoadAssetAtPath<GameObject>(CoopPrefabBuilder.NetworkPath);
            Assert.IsNotNull(network, "Tools/Demo/같이 하기 프리팹 만들기");
            var coop = network.GetComponent<CoopNetwork>();
            Assert.IsNotNull(coop.PlayerPrefab);
            Assert.IsNotNull(coop.WorldPrefab);
            Assert.AreSame(Resources.Load<CoopNetwork>(CoopNetwork.ResourcePath), coop, "Resources에서 찾을 수 있어야 한다");

            var config = network.GetComponent<NetworkManager>().NetworkConfig;
            Assert.IsFalse(config.EnableSceneManagement, "씬은 각자 연다");
            Assert.IsTrue(config.ConnectionApproval);
            Assert.AreSame(coop.PlayerPrefab, config.PlayerPrefab);
            Assert.IsNotNull(config.NetworkTransport);

            foreach (var prefab in new[] { coop.PlayerPrefab, coop.WorldPrefab })
                Assert.AreNotEqual(0u, CoopPrefabBuilder.GlobalObjectIdHash(prefab.GetComponent<NetworkObject>()), prefab.name);
            Assert.IsNotNull(coop.PlayerPrefab.GetComponent<NetPlayer>());
            Assert.IsNotNull(coop.WorldPrefab.GetComponent<NetWorld>());
        }

        // 생성기(CoopPrefabBuilder.*.cs)에 붙이는 컴포넌트를 더했는데 프리팹을 다시 만들지 않으면
        // 저장소의 프리팹에는 빠진 채로 남는다(날씨가 동기화되지 않았던 원인). 생성기가 붙이는 것은 여기에도 적는다.
        [Test]
        public void Prefabs_HaveEverythingTheBuilderAdds()
        {
            var coop = AssetDatabase.LoadAssetAtPath<GameObject>(CoopPrefabBuilder.NetworkPath).GetComponent<CoopNetwork>();
            Assert.IsNotNull(coop.WorldPrefab.GetComponent<NetWeather>(),
                "NetWorld 프리팹에 NetWeather가 없다 → Tools/Demo/같이 하기 프리팹 만들기 를 다시 실행");
            Assert.IsNotNull(coop.WorldPrefab.GetComponent<NetAmbient>(),
                "NetWorld 프리팹에 NetAmbient가 없다 → Tools/Demo/같이 하기 프리팹 만들기 를 다시 실행");
        }
    }
}
