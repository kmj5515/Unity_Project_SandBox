using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Weather;

namespace Demo.Tests
{
    public sealed class SaveDataTests
    {
        [Test]
        public void Json_RoundTrip_KeepsFields()
        {
            var data = new SaveData
            {
                PlaySeconds = 125f,
                Scene = "VillageDemo",
                HasPlayer = true,
                PlayerPosition = new Vector3(1f, 2f, 3f),
                PlayerYaw = 90f,
                HasWeather = true,
                Weather = new WeatherSnapshot { Season = "Winter", Weather = "Snow", TimeOfDay = 18.5f, SnowCover = 0.7f },
                OutfitJson = "{\"a\":1}",
            };
            data.StampNow();

            Assert.IsTrue(SaveData.TryParse(data.ToJson(), out var back, out var error), error);
            Assert.AreEqual(125f, back.PlaySeconds);
            Assert.AreEqual("VillageDemo", back.Scene);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), back.PlayerPosition);
            Assert.AreEqual("Snow", back.Weather.Weather);
            Assert.AreEqual(18.5f, back.Weather.TimeOfDay);
            Assert.AreEqual("{\"a\":1}", back.OutfitJson);
            Assert.That((DateTime.Now - back.SavedAt).TotalMinutes, Is.LessThan(1));
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not json")]
        [TestCase("{\"Version\":0}")]
        [TestCase("{\"Version\":999}")]
        public void TryParse_RejectsBadInput(string json)
        {
            Assert.IsFalse(SaveData.TryParse(json, out var data, out var error));
            Assert.IsNull(data);
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void SavedAt_UnknownIsMinValue()
        {
            Assert.AreEqual(DateTime.MinValue, new SaveData { SavedAtUtc = "?" }.SavedAt);
        }
    }

    public sealed class SaveStoreTests
    {
        private string dir;
        private SaveStore store;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "SandBoxSaveTests_" + Guid.NewGuid().ToString("N"));
            store = new SaveStore(dir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        private static SaveData At(DateTime utc, float play = 0f) =>
            new() { SavedAtUtc = utc.ToString("o"), PlaySeconds = play };

        [Test]
        public void SaveLoad_RoundTrip_AndOverwrite()
        {
            Assert.IsFalse(store.Exists("slot1"));
            Assert.IsTrue(store.TrySave("slot1", At(DateTime.UtcNow, 10f)));
            Assert.IsTrue(store.TrySave("slot1", At(DateTime.UtcNow, 20f)));
            Assert.IsTrue(store.TryLoad("slot1", out var data));
            Assert.AreEqual(20f, data.PlaySeconds);
            Assert.IsFalse(File.Exists(store.PathOf("slot1") + ".tmp"));
        }

        [Test]
        public void Load_Missing_IsFalseWithoutWarning()
        {
            Assert.IsFalse(store.TryLoad("auto", out var data));
            Assert.IsNull(data);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Load_Corrupt_WarnsAndFails()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(store.PathOf("slot2"), "garbage");
            LogAssert.Expect(LogType.Warning, new Regex("슬롯 2"));
            Assert.IsFalse(store.TryLoad("slot2", out _));
        }

        [Test]
        public void UnknownSlot_Throws()
        {
            Assert.Throws<ArgumentException>(() => store.PathOf("slot9"));
        }

        [Test]
        public void Delete_RemovesFile()
        {
            store.TrySave("slot3", At(DateTime.UtcNow));
            Assert.IsTrue(store.Delete("slot3"));
            Assert.IsFalse(store.Exists("slot3"));
            Assert.IsFalse(store.Delete("slot3"));
        }

        [Test]
        public void LatestSlot_PicksNewestValid()
        {
            Assert.IsNull(store.LatestSlot());
            var now = DateTime.UtcNow;
            store.TrySave("auto", At(now.AddHours(-2)));
            store.TrySave("slot1", At(now.AddHours(-1)));
            store.TrySave("slot3", At(now.AddHours(-3)));
            Assert.AreEqual("slot1", store.LatestSlot());

            File.WriteAllText(store.PathOf("slot1"), "broken");
            LogAssert.ignoreFailingMessages = true;
            Assert.AreEqual("auto", store.LatestSlot());
            LogAssert.ignoreFailingMessages = false;
        }
    }

    public sealed class SaveFormatTests
    {
        [TestCase(0f, "1분 미만")]
        [TestCase(59f, "1분 미만")]
        [TestCase(60f, "1분")]
        [TestCase(3599f, "59분")]
        [TestCase(3600f, "1시간 00분")]
        [TestCase(3600f * 12 + 65f, "12시간 01분")]
        public void PlayTime(float seconds, string expected) => Assert.AreEqual(expected, SaveFormat.PlayTime(seconds));

        [Test]
        public void SlotNames()
        {
            Assert.AreEqual("자동 저장", SaveFormat.SlotName("auto"));
            Assert.AreEqual("슬롯 2", SaveFormat.SlotName("slot2"));
        }

        [Test]
        public void Summary_EmptyAndFilled()
        {
            Assert.AreEqual("비어 있음", SaveFormat.Summary(null));
            var data = new SaveData
            {
                PlaySeconds = 120f,
                HasWeather = true,
                Weather = new WeatherSnapshot { Season = "Winter", Weather = "Snow" },
            };
            data.StampNow();
            string summary = SaveFormat.Summary(data);
            StringAssert.Contains("2분", summary);
            StringAssert.Contains("겨울", summary);
            StringAssert.Contains("눈", summary);
        }
    }

    public sealed class GameSessionTests
    {
        [Test]
        public void StartFrom_HandsOverOnce_AndSetsPlayTime()
        {
            var data = new SaveData { PlaySeconds = 42f };
            GameSession.StartFrom(data);
            Assert.AreEqual(42f, GameSession.PlaySeconds);
            Assert.AreSame(data, GameSession.TakePending());
            Assert.IsNull(GameSession.TakePending());
        }

        [Test]
        public void StartNew_ClearsPendingAndTime()
        {
            GameSession.StartFrom(new SaveData { PlaySeconds = 42f });
            GameSession.StartNew();
            Assert.AreEqual(0f, GameSession.PlaySeconds);
            Assert.IsNull(GameSession.TakePending());
        }
    }

    public sealed class SaveSlotListViewTests
    {
        private static SaveSlotListView.Row Filled(string slot) => new(slot, new SaveData { SavedAtUtc = DateTime.UtcNow.ToString("o") });
        private static SaveSlotListView.Row Empty(string slot) => new(slot, null);

        [Test]
        public void Save_EmptySlotChosenAtOnce_FilledNeedsSecondPress()
        {
            var view = new SaveSlotListView(new VisualElement(), SaveSlotListView.Mode.Save);
            string chosen = null;
            view.Chosen += s => chosen = s;
            view.Show(new[] { Filled("slot1"), Empty("slot2") });

            view.Press("slot2");
            Assert.AreEqual("slot2", chosen);

            chosen = null;
            view.Press("slot1");
            Assert.IsNull(chosen);
            Assert.AreEqual("slot1", view.ArmedSlot);
            view.Press("slot1");
            Assert.AreEqual("slot1", chosen);
            Assert.IsNull(view.ArmedSlot);
        }

        [Test]
        public void Save_PressingOtherSlotDisarms()
        {
            var view = new SaveSlotListView(new VisualElement(), SaveSlotListView.Mode.Save);
            string chosen = null;
            view.Chosen += s => chosen = s;
            view.Show(new[] { Filled("slot1"), Filled("slot2") });

            view.Press("slot1");
            view.Press("slot2");
            Assert.AreEqual("slot2", view.ArmedSlot);
            view.Press("slot1");
            Assert.IsNull(chosen);
        }

        [Test]
        public void Load_EmptyIgnored_DeleteNeedsSecondPress()
        {
            var root = new VisualElement();
            var view = new SaveSlotListView(root, SaveSlotListView.Mode.Load);
            string chosen = null, deleted = null;
            view.Chosen += s => chosen = s;
            view.DeleteConfirmed += s => deleted = s;
            view.Show(new[] { Filled("auto"), Empty("slot1") });

            Assert.IsNotNull(root.Q<Button>("delete-auto"));
            Assert.IsNull(root.Q<Button>("delete-slot1"));
            Assert.IsFalse(root.Q<Button>("slot-slot1").enabledSelf);

            view.Press("slot1");
            Assert.IsNull(chosen);

            view.PressDelete("auto");
            Assert.IsNull(deleted);
            Assert.AreEqual("정말 삭제?", root.Q<Button>("delete-auto").text);
            view.PressDelete("auto");
            Assert.AreEqual("auto", deleted);

            view.Press("auto");
            Assert.AreEqual("auto", chosen);
        }

        [Test]
        public void Show_ReplacesRows()
        {
            var root = new VisualElement();
            var view = new SaveSlotListView(root, SaveSlotListView.Mode.Load);
            view.Show(SaveStore.AllSlots.Select(Empty));
            Assert.AreEqual(4, root.childCount);
            view.Show(new[] { Filled("slot1") });
            Assert.AreEqual(1, root.childCount);
            Assert.AreEqual(1, view.Rows.Count);
        }
    }
}
