using System.Collections;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;

namespace Demo.Net.Tests
{
    /// <summary>
    /// 실제 Netcode로 방을 열고 닫는다(한 프로세스에는 NetworkManager가 하나라 참가는 빈 포트 실패만 본다).
    /// 호스트·참가자가 함께 도는 시험은 빌드 두 개로 한다(CoopTestBuild + 명령줄 -coopHost/-coopJoin).
    /// </summary>
    public sealed class CoopLauncherTests
    {
        private const ushort TestPort = 17777;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            NetSession.Leave();
            NetSession.Launcher?.Leave();
            NetSession.LastDisconnectReason = null;
            for (int i = 0; i < 10 && NetworkManager.Singleton != null && NetworkManager.Singleton.ShutdownInProgress; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator Host_SpawnsWorldAndOwnPresence_LeaveCloses() => UniTask.ToCoroutine(async () =>
        {
            Assert.IsNotNull(NetSession.Launcher, "Demo.Net이 시작할 때 등록한다");
            var result = await NetSession.Launcher.HostAsync("CoopTest", TestPort, CancellationToken.None);
            Assert.IsTrue(result.Ok, result.Error);
            Assert.AreEqual(SessionMode.Host, NetSession.Mode);
            Assert.IsFalse(Time.timeScale == 0f);

            Assert.IsNotNull(NetWorld.Current);
            Assert.AreEqual("CoopTest", NetWorld.Current.SceneName);

            var manager = NetworkManager.Singleton;
            Assert.IsTrue(manager.IsHost);
            var presences = Object.FindObjectsByType<NetPlayer>(FindObjectsSortMode.None);
            Assert.AreEqual(1, presences.Length, "호스트 자신의 존재");
            Assert.IsTrue(presences[0].IsOwner);

            bool reported = false;
            void OnDisconnected(string _) => reported = true;
            NetSession.Disconnected += OnDisconnected;
            try
            {
                NetSession.Leave();
                await UniTask.DelayFrame(5);
                Assert.AreEqual(SessionMode.Single, NetSession.Mode);
                Assert.IsFalse(manager.IsListening);
                Assert.IsNull(NetWorld.Current, "방을 닫으면 세계도 사라진다");
                Assert.IsFalse(reported, "스스로 닫으면 끊김 알림이 오지 않는다");
            }
            finally
            {
                NetSession.Disconnected -= OnDisconnected;
            }
        });

        [UnityTest]
        public IEnumerator Host_CanReopenAfterLeave() => UniTask.ToCoroutine(async () =>
        {
            for (int round = 0; round < 2; round++)
            {
                var result = await NetSession.Launcher.HostAsync("CoopTest", TestPort, CancellationToken.None);
                Assert.IsTrue(result.Ok, $"{round}회: {result.Error}");
                NetSession.Leave();
                await UniTask.DelayFrame(5);
            }
            Assert.AreEqual(1, Object.FindObjectsByType<NetworkManager>(FindObjectsSortMode.None).Length, "NetworkManager는 하나를 다시 쓴다");
        });

        [UnityTest]
        public IEnumerator Join_NobodyListening_FailsWithReason() => UniTask.ToCoroutine(async () =>
        {
            float started = Time.realtimeSinceStartup;
            var result = await NetSession.Launcher.JoinAsync("127.0.0.1", TestPort + 1, CancellationToken.None);
            Assert.IsFalse(result.Ok);
            Assert.IsNotEmpty(result.Error);
            Assert.AreEqual(SessionMode.Single, NetSession.Mode);
            Assert.That(Time.realtimeSinceStartup - started, Is.LessThan(NgoCoopLauncher.JoinTimeoutSeconds + 3f));
        });

        [UnityTest]
        public IEnumerator Join_Cancelled_StopsQuickly() => UniTask.ToCoroutine(async () =>
        {
            using var cts = new CancellationTokenSource();
            var join = NetSession.Launcher.JoinAsync("127.0.0.1", TestPort + 2, cts.Token);
            await UniTask.DelayFrame(3);
            cts.Cancel();
            var result = await join;
            Assert.IsFalse(result.Ok);
            Assert.AreEqual(SessionMode.Single, NetSession.Mode);
            await UniTask.DelayFrame(3);
            Assert.IsFalse(NetworkManager.Singleton.IsListening);
        });
    }
}
