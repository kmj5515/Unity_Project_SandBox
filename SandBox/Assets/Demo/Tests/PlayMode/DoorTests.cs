using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Demo.Tests
{
    /// <summary>문 드나들기: 가까운 문 찾기, 실내 판정, E(TryUseDoor)로 반대편 문 앞에 서기.</summary>
    public sealed class DoorTests
    {
        private readonly List<GameObject> created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in created)
                if (go != null) Object.Destroy(go);
            created.Clear();
        }

        private GameObject Make(string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            created.Add(go);
            return go;
        }

        private DoorPortal Door(string name, Vector3 position, Vector3 forward)
        {
            var door = Make(name, position).AddComponent<DoorPortal>();
            door.transform.rotation = Quaternion.LookRotation(forward);
            return door;
        }

        private (DoorPortal Outside, DoorPortal Inside) Pair()
        {
            var outside = Door("Outside", new Vector3(0f, 0f, 0f), Vector3.forward);
            var inside = Door("Inside", new Vector3(200f, -60f, 0f), Vector3.back);
            outside.Configure(inside, null, "들어가기", 2f);
            inside.Configure(outside, null, "나가기", 2f);
            return (outside, inside);
        }

        [Test]
        public void FindNearest_OnlyWithinRadiusAndSameFloor()
        {
            var (outside, _) = Pair();

            Assert.AreEqual(outside, DoorPortal.FindNearest(new Vector3(0f, 0f, 1.5f)));
            Assert.IsNull(DoorPortal.FindNearest(new Vector3(0f, 0f, 2.5f)), "반경 밖");
            Assert.IsNull(DoorPortal.FindNearest(new Vector3(0f, -60f, 1f)), "같은 x·z 라도 다른 층(실내)이면 아니다");
        }

        [Test]
        public void FindNearest_IgnoresDoorWithoutDestination()
        {
            Door("Dead end", Vector3.zero, Vector3.forward);
            Assert.IsNull(DoorPortal.FindNearest(new Vector3(0f, 0f, 1f)));
        }

        [Test]
        public void InteriorRoom_ContainsUsesLocalBox()
        {
            var room = Make("Room", new Vector3(10f, -60f, 0f)).AddComponent<InteriorRoom>();
            room.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            room.LocalBounds = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(12f, 4f, 2f));

            Assert.IsTrue(InteriorRoom.Contains(new Vector3(10f, -59f, 5f)), "돌려 놓은 방의 긴 쪽(월드 z)");
            Assert.IsFalse(InteriorRoom.Contains(new Vector3(15f, -59f, 0f)), "짧은 쪽(월드 x) 밖");
            Assert.IsFalse(InteriorRoom.Contains(new Vector3(10f, 0f, 0f)), "위층(마을)");
        }

        private sealed class RtpcLog : Audio.IAudioService
        {
            public readonly List<string> Calls = new();
            public Audio.AudioPlayback PostEvent(string eventName, GameObject emitter) => default;
            public void Stop(Audio.AudioPlayback playback, int fadeOutMs = 0) { }
            public void StopAll(GameObject emitter) { }
            public void SetSwitch(string group, string value, GameObject emitter) { }
            public void SetState(string group, string value) { }
            public void SetRtpc(string name, float value, GameObject emitter = null) => Calls.Add($"{name}={value:0}");
            public void SetAuxSend(string bus, float level, GameObject emitter) { }
        }

        [UnityTest]
        public IEnumerator ShelterAudio_SendsIndoorRtpcOnlyOnChange()
        {
            var room = Make("Room", new Vector3(0f, -60f, 0f)).AddComponent<InteriorRoom>();
            room.LocalBounds = new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(10f, 4f, 8f));
            var player = Make("Player", new Vector3(0f, 0f, 0f));
            var shelter = player.AddComponent<ShelterAudio>();
            var audio = new RtpcLog();

            shelter.Initialize(audio, null);
            CollectionAssert.AreEqual(new[] { "Player_Indoor=0" }, audio.Calls, "시작하면 바로 지금 값을 보낸다");
            yield return null;
            Assert.AreEqual(1, audio.Calls.Count, "같은 값은 다시 보내지 않는다");

            player.transform.position = new Vector3(1f, -59f, 0f);
            yield return null;
            Assert.IsTrue(shelter.IsIndoor);
            Assert.AreEqual("Player_Indoor=1", audio.Calls[^1]);

            shelter.enabled = false; // 사라질 때 바깥으로 돌려 둔다
            Assert.AreEqual("Player_Indoor=0", audio.Calls[^1]);
            Assert.AreEqual(3, audio.Calls.Count);
        }

        [UnityTest]
        public IEnumerator UseDoor_MovesPlayerInFrontOfOtherDoor()
        {
            var (_, inside) = Pair();
            var player = Make("Player", new Vector3(0f, 0f, 1.2f));
            player.AddComponent<CharacterController>();
            player.AddComponent<PlayerMover>();
            var interactor = player.AddComponent<DoorInteractor>();

            yield return null; // Update 에서 문을 찾는다
            Assert.IsTrue(DoorInteractor.ClaimsInteractKey, "문 앞에서는 E를 문이 가져간다");
            Assert.IsTrue(interactor.TryUseDoor());
            Assert.IsFalse(interactor.TryUseDoor(), "전환 중에는 다시 쓰지 않는다");

            for (float t = 0f; SceneTransition.IsBusy && t < 5f; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsFalse(SceneTransition.IsBusy, "전환이 끝난다");

            var p = player.transform.position;
            var goal = inside.ArrivalPosition;
            Assert.That(new Vector2(p.x - goal.x, p.z - goal.z).magnitude, Is.LessThan(0.05f));
            Assert.That(Vector3.Angle(player.transform.forward, inside.transform.forward), Is.LessThan(1f), "실내 쪽을 바라본다");
        }
    }
}
