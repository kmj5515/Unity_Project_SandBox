using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AvatarDress.Tests
{
    public sealed class DressControllerTests
    {
        private TestWorld world;
        private FakeAssetProvider provider;
        private DressController controller;
        private AvatarRig rig;

        private SlotDefinition top, bottom, onePiece, bodyUpper, bodyLower, bodyArm;
        private GameObject baseUpper, baseLower, baseArm;

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            provider = new FakeAssetProvider();

            top = world.Slot("Top");
            bottom = world.Slot("Bottom");
            onePiece = world.Slot("OnePiece");
            bodyUpper = world.Slot("Body_Upper");
            bodyLower = world.Slot("Body_Lower");
            bodyArm = world.Slot("Body_Arm");

            var rules = world.Rules(
                new SlotRuleSet.SlotRule
                {
                    Slot = onePiece,
                    Displaces = new List<SlotDefinition> { top, bottom },
                    HidesBaseParts = new List<SlotDefinition> { bodyUpper, bodyLower },
                },
                new SlotRuleSet.SlotRule { Slot = top, HidesBaseParts = new List<SlotDefinition> { bodyUpper } },
                new SlotRuleSet.SlotRule { Slot = bottom, HidesBaseParts = new List<SlotDefinition> { bodyLower } });

            var avatar = world.Track(new GameObject("Avatar"));
            var skeleton = world.Skeleton("Root", "Hips/Spine");
            skeleton.SetParent(avatar.transform, false);
            baseUpper = new GameObject("BaseUpper");
            baseUpper.transform.SetParent(avatar.transform, false);
            baseLower = new GameObject("BaseLower");
            baseLower.transform.SetParent(avatar.transform, false);
            baseArm = new GameObject("BaseArm");
            baseArm.transform.SetParent(avatar.transform, false);

            rig = avatar.AddComponent<AvatarRig>();
            rig.ConfigureForTest(skeleton, new List<AvatarRig.BasePart>
            {
                new() { Slot = bodyUpper, Object = baseUpper },
                new() { Slot = bodyLower, Object = baseLower },
                new() { Slot = bodyArm, Object = baseArm },
            });

            controller = avatar.AddComponent<DressController>();
            controller.Initialize(provider, rules);
        }

        [TearDown]
        public void TearDown() => world.DestroyAll();

        private GameObject Prefab(string name) => world.Piece(name, "Hips", "Hips/Spine").gameObject;

        /// <summary>스킨 메시 + boneName 본에 붙는 자식 "Acc" 하나를 가진 프리팹.</summary>
        private GameObject PrefabWithAttachment(string name, string boneName, Vector3 localPos, Vector3 localEuler)
        {
            var piece = world.Piece(name, "Hips", "Hips/Spine");
            var acc = new GameObject("Acc");
            acc.transform.SetParent(piece.transform, false);
            acc.transform.localPosition = localPos;
            acc.transform.localEulerAngles = localEuler;
            var attachment = acc.AddComponent<DressAttachment>();
            attachment.SetBoneForTest(boneName);
            piece.SetAttachmentsForTest(attachment);
            return piece.gameObject;
        }

        [UnityTest]
        public IEnumerator Equip_Applies_AndBindsToSkeleton() => UniTask.ToCoroutine(async () =>
        {
            var shirt = world.Item("shirt", top);

            var task = controller.EquipAsync(shirt);
            provider.Requests[0].Complete(Prefab("ShirtPrefab"));

            Assert.AreEqual(EquipResult.Applied, await task);
            Assert.IsTrue(controller.TryGetEquipped(top, out var eq));
            Assert.AreSame(shirt, eq.Definition);
            Assert.AreSame(controller.Binder.FindBone("Spine"), eq.Piece.Renderers[0].bones[1]);
            Assert.IsFalse(baseUpper.activeSelf);
            Assert.IsTrue(baseLower.activeSelf);
        });

        [UnityTest]
        public IEnumerator Equip_SameItemTwice_ReturnsAlreadyEquipped() => UniTask.ToCoroutine(async () =>
        {
            var shirt = world.Item("shirt", top);
            var first = controller.EquipAsync(shirt);
            provider.Requests[0].Complete(Prefab("ShirtPrefab"));
            await first;

            Assert.AreEqual(EquipResult.AlreadyEquipped, await controller.EquipAsync(shirt));
            Assert.AreEqual(1, provider.Requests.Count);
        });

        [UnityTest]
        public IEnumerator Equip_SameSlot_ReplacesAndReleasesPrevious() => UniTask.ToCoroutine(async () =>
        {
            var a = controller.EquipAsync(world.Item("a", top));
            provider.Requests[0].Complete(Prefab("A"));
            await a;
            controller.TryGetEquipped(top, out var first);
            var firstPiece = first.Piece;

            var b = controller.EquipAsync(world.Item("b", top));
            provider.Requests[1].Complete(Prefab("B"));
            Assert.AreEqual(EquipResult.Applied, await b);

            Assert.AreEqual(1, provider.Requests[0].ReleaseCount);
            Assert.IsTrue(firstPiece == null, "이전 피스 인스턴스는 파괴되어야 한다");
        });

        [UnityTest]
        public IEnumerator OldItem_StaysEquipped_WhileNewLoads() => UniTask.ToCoroutine(async () =>
        {
            var oldItem = world.Item("old", top);
            var a = controller.EquipAsync(oldItem);
            provider.Requests[0].Complete(Prefab("Old"));
            await a;

            var b = controller.EquipAsync(world.Item("new", top));

            Assert.IsTrue(controller.TryGetEquipped(top, out var current));
            Assert.AreSame(oldItem, current.Definition);
            Assert.IsTrue(current.Piece.gameObject.activeInHierarchy);

            provider.Requests[1].Complete(Prefab("New"));
            await b;
        });

        [UnityTest]
        public IEnumerator SameSlot_RequestedAgainWhileLoading_FirstIsSuperseded() => UniTask.ToCoroutine(async () =>
        {
            var first = controller.EquipAsync(world.Item("a", top));
            var second = controller.EquipAsync(world.Item("b", top));

            Assert.IsTrue(provider.Requests[0].IsCancellationRequested);
            provider.Requests[1].Complete(Prefab("B"));

            Assert.AreEqual(EquipResult.Superseded, await first);
            Assert.AreEqual(EquipResult.Applied, await second);
            Assert.AreEqual(0, controller.PendingCount);
        });

        [UnityTest]
        public IEnumerator ConflictingSlot_RequestedWhileLoading_SupersedesPending() => UniTask.ToCoroutine(async () =>
        {
            var shirt = controller.EquipAsync(world.Item("shirt", top));
            var dress = controller.EquipAsync(world.Item("dress", onePiece));

            Assert.IsTrue(provider.Requests[0].IsCancellationRequested);
            provider.Requests[1].Complete(Prefab("Dress"));

            Assert.AreEqual(EquipResult.Superseded, await shirt);
            Assert.AreEqual(EquipResult.Applied, await dress);
            Assert.IsFalse(controller.TryGetEquipped(top, out _));
        });

        [UnityTest]
        public IEnumerator OnePiece_DisplacesTopAndBottom_AndBasePartsRecomputed() => UniTask.ToCoroutine(async () =>
        {
            var t = controller.EquipAsync(world.Item("shirt", top));
            provider.Requests[0].Complete(Prefab("Shirt"));
            await t;
            var b = controller.EquipAsync(world.Item("pants", bottom));
            provider.Requests[1].Complete(Prefab("Pants"));
            await b;

            var d = controller.EquipAsync(world.Item("dress", onePiece));
            provider.Requests[2].Complete(Prefab("Dress"));
            Assert.AreEqual(EquipResult.Applied, await d);

            Assert.IsFalse(controller.TryGetEquipped(top, out _));
            Assert.IsFalse(controller.TryGetEquipped(bottom, out _));
            Assert.AreEqual(1, provider.Requests[0].ReleaseCount);
            Assert.AreEqual(1, provider.Requests[1].ReleaseCount);
            Assert.IsFalse(baseUpper.activeSelf);
            Assert.IsFalse(baseLower.activeSelf);

            controller.Unequip(onePiece);
            Assert.IsTrue(baseUpper.activeSelf);
            Assert.IsTrue(baseLower.activeSelf);
        });

        [UnityTest]
        public IEnumerator ItemHidesBaseParts_OnlyWhileThatItemIsWorn() => UniTask.ToCoroutine(async () =>
        {
            var hoodie = world.Item("hoodie", top);
            hoodie.SetHidesBasePartsForTest(bodyArm);

            var h = controller.EquipAsync(hoodie);
            provider.Requests[0].Complete(Prefab("Hoodie"));
            await h;
            Assert.IsFalse(baseArm.activeSelf, "후디는 팔을 숨긴다");
            Assert.IsFalse(baseUpper.activeSelf, "슬롯 규칙도 함께 적용");

            var t = controller.EquipAsync(world.Item("tshirt", top));
            provider.Requests[1].Complete(Prefab("Tshirt"));
            await t;
            Assert.IsTrue(baseArm.activeSelf, "같은 상의라도 반팔 티는 팔을 안 숨긴다");
            Assert.IsFalse(baseUpper.activeSelf);

            controller.Unequip(top);
            Assert.IsTrue(baseArm.activeSelf);
            Assert.IsTrue(baseUpper.activeSelf);
        });

        [UnityTest]
        public IEnumerator Attachment_IsParentedToBone_KeepingLocalPose_AndRemovedOnUnequip() => UniTask.ToCoroutine(async () =>
        {
            var hat = world.Item("hat", top);
            var task = controller.EquipAsync(hat);
            provider.Requests[0].Complete(PrefabWithAttachment("Hat", "Spine", new Vector3(0f, 1.13f, 0.1f), new Vector3(270f, 0f, 0f)));
            Assert.AreEqual(EquipResult.Applied, await task);

            controller.TryGetEquipped(top, out var eq);
            Assert.AreEqual(1, eq.AttachedObjects.Count);
            var acc = eq.AttachedObjects[0].transform;
            Assert.AreSame(controller.Binder.FindBone("Spine"), acc.parent, "본 아래로 옮겨진다");
            Assert.That(Vector3.Distance(new Vector3(0f, 1.13f, 0.1f), acc.localPosition), Is.LessThan(1e-4f), "프리팹의 로컬 위치 유지");
            Assert.That(Quaternion.Angle(Quaternion.Euler(270f, 0f, 0f), acc.localRotation), Is.LessThan(0.01f), "프리팹의 로컬 회전 유지");

            controller.Unequip(top);
            Assert.IsTrue(acc == null || !acc.gameObject.activeSelf, "해제 시 부착물도 사라진다");
        });

        [UnityTest]
        public IEnumerator Attachment_Replaced_PreviousAttachmentRemoved() => UniTask.ToCoroutine(async () =>
        {
            var a = controller.EquipAsync(world.Item("a", top));
            provider.Requests[0].Complete(PrefabWithAttachment("A", "Spine", Vector3.zero, Vector3.zero));
            await a;
            controller.TryGetEquipped(top, out var first);
            var firstAcc = first.AttachedObjects[0];

            var b = controller.EquipAsync(world.Item("b", top));
            provider.Requests[1].Complete(Prefab("B"));
            Assert.AreEqual(EquipResult.Applied, await b);

            Assert.IsTrue(firstAcc == null || !firstAcc.activeSelf, "이전 아이템의 부착물이 본에 남지 않는다");
            controller.TryGetEquipped(top, out var second);
            Assert.AreEqual(0, second.AttachedObjects.Count);
        });

        [UnityTest]
        public IEnumerator Attachment_MissingBone_ReturnsLoadFailed_AndKeepsCurrentItem() => UniTask.ToCoroutine(async () =>
        {
            var shirt = world.Item("shirt", top);
            var s = controller.EquipAsync(shirt);
            provider.Requests[0].Complete(Prefab("Shirt"));
            await s;

            LogAssert.Expect(LogType.Error, new Regex("본 'DEF_Nowhere' 이 아바타에 없습니다"));
            var task = controller.EquipAsync(world.Item("hat", top));
            provider.Requests[1].Complete(PrefabWithAttachment("BadHat", "DEF_Nowhere", Vector3.zero, Vector3.zero));

            Assert.AreEqual(EquipResult.LoadFailed, await task);
            Assert.AreEqual(1, provider.Requests[1].ReleaseCount, "핸들 반납");
            Assert.IsTrue(controller.TryGetEquipped(top, out var current));
            Assert.AreSame(shirt, current.Definition, "기존 아이템은 그대로");
        });

        [UnityTest]
        public IEnumerator LoadFailure_ReturnsLoadFailed_AndKeepsState() => UniTask.ToCoroutine(async () =>
        {
            LogAssert.Expect(LogType.Exception, new Regex("fake load failure"));
            var task = controller.EquipAsync(world.Item("broken", top));
            provider.Requests[0].Fail();

            Assert.AreEqual(EquipResult.LoadFailed, await task);
            Assert.IsFalse(controller.TryGetEquipped(top, out _));
            Assert.AreEqual(0, controller.PendingCount);
        });

        [UnityTest]
        public IEnumerator PrefabWithoutDressPiece_ReturnsLoadFailed_AndReleasesHandle() => UniTask.ToCoroutine(async () =>
        {
            LogAssert.Expect(LogType.Error, new Regex("'NoPiece' 에 DressPiece 가 없습니다"));
            var task = controller.EquipAsync(world.Item("plain", top));
            provider.Requests[0].Complete(world.Track(new GameObject("NoPiece")));

            Assert.AreEqual(EquipResult.LoadFailed, await task);
            Assert.AreEqual(1, provider.Requests[0].ReleaseCount);
        });

        [UnityTest]
        public IEnumerator UnequipAll_WhileLoading_Cancels() => UniTask.ToCoroutine(async () =>
        {
            var task = controller.EquipAsync(world.Item("shirt", top));

            controller.UnequipAll();

            Assert.AreEqual(EquipResult.Cancelled, await task);
            Assert.AreEqual(0, controller.PendingCount);
        });

        [UnityTest]
        public IEnumerator CallerCancellation_ReturnsCancelled() => UniTask.ToCoroutine(async () =>
        {
            using var cts = new CancellationTokenSource();
            var task = controller.EquipAsync(world.Item("shirt", top), cts.Token);

            cts.Cancel();

            Assert.AreEqual(EquipResult.Cancelled, await task);
        });

        [UnityTest]
        public IEnumerator SlotChanged_RaisedForDisplacedAndNew() => UniTask.ToCoroutine(async () =>
        {
            var t = controller.EquipAsync(world.Item("shirt", top));
            provider.Requests[0].Complete(Prefab("Shirt"));
            await t;

            var events = new List<(SlotDefinition slot, bool equipped)>();
            controller.SlotChanged += (slot, item) => events.Add((slot, item != null));

            var d = controller.EquipAsync(world.Item("dress", onePiece));
            provider.Requests[1].Complete(Prefab("Dress"));
            await d;

            CollectionAssert.AreEqual(new[] { (top, false), (onePiece, true) }, events);
        });

        // ───────────────────────── 색상 ─────────────────────────

        private DressItemDefinition ColoredItem(string id, params Color[] defaults)
        {
            var item = world.Item(id, top);
            var channels = new DressColorChannel[defaults.Length];
            for (int i = 0; i < defaults.Length; i++) channels[i] = new DressColorChannel { Name = "c" + i, DefaultColor = defaults[i] };
            item.SetColorChannelsForTest(channels);
            return item;
        }

        private static Color BlockColor(Renderer r, int channel)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            return block.GetColor(DressColors.PropertyId(channel));
        }

        [UnityTest]
        public IEnumerator Equip_AppliesDefaultColors_ToSkinnedAndAttachedRenderers() => UniTask.ToCoroutine(async () =>
        {
            var prefab = PrefabWithAttachment("Cap", "Spine", Vector3.zero, Vector3.zero);
            prefab.transform.Find("Acc").gameObject.AddComponent<MeshRenderer>();
            var task = controller.EquipAsync(ColoredItem("cap", Color.red, Color.blue));
            provider.Requests[0].Complete(prefab);
            Assert.AreEqual(EquipResult.Applied, await task);

            controller.TryGetEquipped(top, out var eq);
            CollectionAssert.AreEqual(new[] { Color.red, Color.blue }, eq.Colors);
            var skinned = eq.Piece.Renderers[0];
            var attached = eq.AttachedObjects[0].GetComponent<MeshRenderer>();
            Assert.AreEqual(Color.red, BlockColor(skinned, 0));
            Assert.AreEqual(Color.blue, BlockColor(skinned, 1));
            Assert.AreEqual(Color.red, BlockColor(attached, 0), "본으로 옮겨진 부착 메시에도 들어간다");
        });

        [UnityTest]
        public IEnumerator SetColor_UpdatesRenderer_AndRejectsInvalidChannelOrEmptySlot() => UniTask.ToCoroutine(async () =>
        {
            var task = controller.EquipAsync(ColoredItem("shirt", Color.white));
            provider.Requests[0].Complete(Prefab("Shirt"));
            await task;

            Assert.IsTrue(controller.SetColor(top, 0, Color.green));
            Assert.IsTrue(controller.TryGetColor(top, 0, out var color));
            Assert.AreEqual(Color.green, color);
            controller.TryGetEquipped(top, out var eq);
            Assert.AreEqual(Color.green, BlockColor(eq.Piece.Renderers[0], 0));

            Assert.IsFalse(controller.SetColor(top, 1, Color.red), "없는 채널");
            Assert.IsFalse(controller.SetColor(top, -1, Color.red));
            Assert.IsFalse(controller.SetColor(bottom, 0, Color.red), "빈 슬롯");
            Assert.IsFalse(controller.TryGetColor(bottom, 0, out _));
        });

        [UnityTest]
        public IEnumerator ReplacingItem_StartsFromNewItemDefaults() => UniTask.ToCoroutine(async () =>
        {
            var a = controller.EquipAsync(ColoredItem("a", Color.white));
            provider.Requests[0].Complete(Prefab("A"));
            await a;
            controller.SetColor(top, 0, Color.green);

            var b = controller.EquipAsync(ColoredItem("b", Color.yellow));
            provider.Requests[1].Complete(Prefab("B"));
            await b;

            Assert.IsTrue(controller.TryGetColor(top, 0, out var color));
            Assert.AreEqual(Color.yellow, color);
        });

        [UnityTest]
        public IEnumerator ItemWithoutColorChannels_LeavesPropertyBlockUntouched() => UniTask.ToCoroutine(async () =>
        {
            var task = controller.EquipAsync(world.Item("plain", top));
            provider.Requests[0].Complete(Prefab("Plain"));
            await task;

            controller.TryGetEquipped(top, out var eq);
            Assert.AreEqual(0, eq.Colors.Count);
            Assert.IsFalse(eq.Piece.Renderers[0].HasPropertyBlock(), "SRP Batcher 호환을 위해 PropertyBlock 을 만들지 않는다");
            Assert.IsFalse(controller.SetColor(top, 0, Color.red));
        });
    }
}
