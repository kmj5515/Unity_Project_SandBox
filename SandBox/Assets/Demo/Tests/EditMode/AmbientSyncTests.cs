using Demo.Pasture;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public class AmbientSyncTests
    {
        [Test]
        public void StableKey_SameHierarchy_SameKey_SiblingsDiffer()
        {
            var root = new GameObject("[NPC] 마을 사람들");
            try
            {
                var a = new GameObject("NPC 콩이");
                var b = new GameObject("NPC 콩이");
                a.transform.SetParent(root.transform);
                b.transform.SetParent(root.transform);
                string ka = AmbientSync.StableKey(a.transform);
                string kb = AmbientSync.StableKey(b.transform);
                Assert.AreNotEqual(ka, kb, "이름이 같아도 형제 순서로 구분한다");
                Assert.Less(string.CompareOrdinal(ka, kb), 0, "먼저 있는 형제가 앞");
                Assert.AreEqual(ka, AmbientSync.StableKey(a.transform), "다시 구해도 같다");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void NpcTalker_RemoteListener_MakesBusy()
        {
            var go = new GameObject("NPC");
            var who = new GameObject("다른 사람");
            try
            {
                var npc = go.AddComponent<NpcTalker>();
                Assert.IsFalse(npc.IsBusy);
                var key = new object();
                npc.SetRemoteListener(key, who.transform);
                Assert.IsTrue(npc.IsBusy, "다른 사람이 이야기 중이면 바쁘다");
                Assert.IsFalse(npc.IsTalking, "내 대화는 아니다");
                npc.SetRemoteListener(key, null);
                Assert.IsFalse(npc.IsBusy);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(who);
            }
        }
    }
}
