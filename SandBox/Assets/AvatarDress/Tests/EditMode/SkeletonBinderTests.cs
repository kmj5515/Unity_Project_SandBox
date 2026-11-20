using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace AvatarDress.Tests
{
    public sealed class SkeletonBinderTests
    {
        private TestWorld world;
        private Transform skeleton;
        private SkeletonBinder binder;

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            skeleton = world.Skeleton("Root", "Hips/Spine/Chest", "Hips/LeftUpLeg");
            binder = new SkeletonBinder(skeleton);
        }

        [TearDown]
        public void TearDown() => world.DestroyAll();

        private static SkinnedMeshRenderer RendererOf(DressPiece piece) => piece.Renderers[0];

        [Test]
        public void Bind_ExistingBones_RemappedByName()
        {
            var smr = RendererOf(world.Piece("Shirt", "Hips", "Hips/Spine/Chest"));

            binder.Bind(smr);

            Assert.AreSame(binder.FindBone("Hips"), smr.bones[0]);
            Assert.AreSame(binder.FindBone("Chest"), smr.bones[1]);
            Assert.AreSame(binder.FindBone("Hips"), smr.rootBone);
            Assert.AreEqual(0, binder.AddedBoneCount);
        }

        [Test]
        public void Bind_MissingBone_CreatedUnderNearestExistingAncestor_WithLocalPose()
        {
            var piece = world.Piece("TailItem", "Hips", "Hips/Tail");
            var sourceTail = RendererOf(piece).bones[1];
            sourceTail.localPosition = new Vector3(0f, 0.1f, -0.2f);
            sourceTail.localRotation = Quaternion.Euler(10f, 0f, 0f);

            binder.Bind(RendererOf(piece));

            var tail = binder.FindBone("Tail");
            Assert.IsNotNull(tail);
            Assert.AreSame(binder.FindBone("Hips"), tail.parent);
            Assert.AreSame(tail, RendererOf(piece).bones[1]);
            Assert.That(Vector3.Distance(new Vector3(0f, 0.1f, -0.2f), tail.localPosition), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(Quaternion.Euler(10f, 0f, 0f), tail.localRotation), Is.LessThan(1e-3f));
            Assert.AreEqual(1, binder.AddedBoneCount);
        }

        [Test]
        public void Unbind_RemovesAddedBones()
        {
            var token = binder.Bind(RendererOf(world.Piece("TailItem", "Hips", "Hips/Tail")));

            binder.Unbind(token);

            Assert.IsNull(binder.FindBone("Tail"));
            Assert.AreEqual(0, binder.AddedBoneCount);
            Assert.IsNotNull(binder.FindBone("Hips"), "기존 스켈레톤 본은 절대 제거되면 안 된다");
        }

        [Test]
        public void SharedAddedBone_KeptUntilLastUnbind()
        {
            var a = binder.Bind(RendererOf(world.Piece("A", "Hips", "Hips/Tail")));
            var b = binder.Bind(RendererOf(world.Piece("B", "Hips", "Hips/Tail")));
            Assert.AreEqual(1, binder.AddedBoneCount, "같은 이름의 추가 본은 공유된다");

            binder.Unbind(a);
            Assert.IsNotNull(binder.FindBone("Tail"));

            binder.Unbind(b);
            Assert.IsNull(binder.FindBone("Tail"));
        }

        [Test]
        public void NestedAddedBones_ReleasedPerReference()
        {
            // A 는 Tail/Tail2 둘 다, B 는 Tail 만 사용
            var a = binder.Bind(RendererOf(world.Piece("A", "Hips", "Hips/Tail/Tail2")));
            Assert.AreEqual(2, binder.AddedBoneCount, "Tail2 의 누락된 조상 Tail 도 함께 생성된다");

            var b = binder.Bind(RendererOf(world.Piece("B", "Hips", "Hips/Tail")));
            Assert.AreEqual(2, binder.AddedBoneCount);

            binder.Unbind(a);
            Assert.IsNull(binder.FindBone("Tail2"));
            Assert.IsNotNull(binder.FindBone("Tail"));
            Assert.AreEqual(1, binder.AddedBoneCount);

            binder.Unbind(b);
            Assert.AreEqual(0, binder.AddedBoneCount);
        }

        [Test]
        public void Unbind_Twice_IsNoOp()
        {
            var a = binder.Bind(RendererOf(world.Piece("A", "Hips", "Hips/Tail")));
            var b = binder.Bind(RendererOf(world.Piece("B", "Hips", "Hips/Tail")));

            binder.Unbind(a);
            binder.Unbind(a);

            Assert.IsTrue(a.IsReleased);
            Assert.IsNotNull(binder.FindBone("Tail"), "중복 Unbind 가 B 의 참조까지 깎으면 안 된다");
            binder.Unbind(b);
        }

        [Test]
        public void Hook_CalledOncePerNewChain()
        {
            var hook = new RecordingHook();
            binder = new SkeletonBinder(skeleton, hook);

            binder.Bind(RendererOf(world.Piece("A", "Hips", "Hips/Tail/Tail2")));
            binder.Bind(RendererOf(world.Piece("B", "Hips", "Hips/Tail")));

            Assert.AreEqual(1, hook.Added.Count);
            Assert.AreEqual("Tail", hook.Added[0].name);
        }

        private sealed class RecordingHook : IAddedBoneHook
        {
            public readonly List<Transform> Added = new();
            public void OnBoneSubtreeAdded(Transform subtreeRoot) => Added.Add(subtreeRoot);
        }
    }
}
