using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AvatarDress.Tests
{
    public sealed class DressIconLoaderTests
    {
        private TestWorld world;
        private FakeAssetProvider provider;
        private DressIconLoader loader;
        private DressItemDefinition shirt, hoodie, pants, noIcon;
        private readonly List<(DressItemDefinition item, Sprite sprite)> loaded = new();

        [SetUp]
        public void SetUp()
        {
            world = new TestWorld();
            provider = new FakeAssetProvider();
            var top = world.Slot("Top");
            var bottom = world.Slot("Bottom");
            shirt = world.Item("shirt", top);
            hoodie = world.Item("hoodie", top);
            pants = world.Item("pants", bottom);
            noIcon = world.Item("noicon", top);
            loader = new DressIconLoader(provider, item => item == noIcon ? null : item.ItemId + ".icon");
            loaded.Clear();
            loader.Loaded += (item, sprite) => loaded.Add((item, sprite));
        }

        [TearDown]
        public void TearDown()
        {
            loader.Dispose();
            world.DestroyAll();
        }

        private Sprite NewSprite()
        {
            var tex = world.Track(new Texture2D(2, 2));
            return world.Track(Sprite.Create(tex, new Rect(0, 0, 2, 2), Vector2.zero));
        }

        private FakeAssetProvider.Request RequestFor(string key) => provider.Requests.Find(r => (string)r.Key == key);

        [Test]
        public void Show_LoadsEachIconOnce_AndNotifies()
        {
            loader.Show(new[] { shirt, hoodie });
            Assert.AreEqual(2, provider.Requests.Count);
            Assert.AreEqual(2, loader.PendingCount);

            var sprite = NewSprite();
            RequestFor("shirt.icon").Complete(sprite);

            Assert.IsTrue(loader.TryGet(shirt, out var got));
            Assert.AreSame(sprite, got);
            Assert.IsFalse(loader.TryGet(hoodie, out _));
            Assert.AreEqual(1, loaded.Count);
            Assert.AreSame(shirt, loaded[0].item);

            loader.Show(new[] { shirt, hoodie });
            Assert.AreEqual(2, provider.Requests.Count, "같은 목록을 다시 보여 줘도 다시 로드하지 않는다");
        }

        [Test]
        public void Show_LowerPriorityThanEquip()
        {
            loader.Show(new[] { shirt });
            Assert.Less(provider.Requests[0].Priority, 0);
        }

        [Test]
        public void SwitchTab_ReleasesIconsNotInNewList_KeepsShared()
        {
            loader.Show(new[] { shirt, hoodie });
            RequestFor("shirt.icon").Complete(NewSprite());
            RequestFor("hoodie.icon").Complete(NewSprite());

            loader.Show(new[] { hoodie, pants });

            Assert.AreEqual(1, RequestFor("shirt.icon").ReleaseCount, "새 탭에 없는 아이콘은 반납");
            Assert.AreEqual(0, RequestFor("hoodie.icon").ReleaseCount, "겹치는 아이콘은 유지");
            Assert.AreEqual(3, provider.Requests.Count, "새로 필요한 것만 로드");
            Assert.IsFalse(loader.TryGet(shirt, out _));
            Assert.IsTrue(loader.TryGet(hoodie, out _));
        }

        [Test]
        public void SwitchTab_WhileLoading_CancelsAndLeaksNothing()
        {
            loader.Show(new[] { shirt });
            var request = provider.Requests[0];

            loader.Show(new[] { pants });

            Assert.IsTrue(request.IsCancellationRequested);
            request.Complete(NewSprite()); // 취소 뒤 늦게 끝나도
            Assert.AreEqual(request.ReleaseCount, request.HandleCount, "핸들이 남지 않는다");
            Assert.IsFalse(loader.TryGet(shirt, out _));
            Assert.AreEqual(0, loaded.Count);
        }

        [Test]
        public void Clear_And_Dispose_ReleaseEverything()
        {
            loader.Show(new[] { shirt, hoodie });
            RequestFor("shirt.icon").Complete(NewSprite());

            loader.Clear();
            Assert.AreEqual(1, RequestFor("shirt.icon").ReleaseCount);
            Assert.IsTrue(RequestFor("hoodie.icon").IsCancellationRequested);
            Assert.AreEqual(0, loader.HeldCount);
            Assert.AreEqual(0, loader.PendingCount);

            loader.Show(new[] { pants });
            RequestFor("pants.icon").Complete(NewSprite());
            loader.Dispose();
            Assert.AreEqual(1, RequestFor("pants.icon").ReleaseCount);

            loader.Show(new[] { shirt });
            Assert.AreEqual(3, provider.Requests.Count, "Dispose 이후 Show 는 무시");
        }

        [Test]
        public void ItemWithoutIcon_IsSkipped()
        {
            loader.Show(new[] { noIcon, shirt });
            Assert.AreEqual(1, provider.Requests.Count);
            Assert.IsFalse(loader.TryGet(noIcon, out _));
        }

        [Test]
        public void LoadFailure_LogsWarning_AndShowsNoIcon()
        {
            loader.Show(new[] { shirt });
            LogAssert.Expect(LogType.Warning, new Regex("썸네일 로드 실패"));
            provider.Requests[0].Fail();

            Assert.IsFalse(loader.TryGet(shirt, out _));
            Assert.AreEqual(0, loader.PendingCount);

            loader.Show(new[] { shirt });
            Assert.AreEqual(1, provider.Requests.Count, "실패한 아이콘은 같은 탭에 머무는 동안 다시 시도하지 않는다");
        }
    }
}
