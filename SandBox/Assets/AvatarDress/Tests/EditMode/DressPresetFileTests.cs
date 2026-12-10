using System;
using System.IO;
using System.Text.RegularExpressions;
using AvatarDress.Demo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AvatarDress.Tests
{
    public sealed class DressPresetFileTests
    {
        private string dir;
        private string path;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "DressPresetFileTests_" + Guid.NewGuid().ToString("N"));
            path = Path.Combine(dir, "preset.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }

        private static DressPreset Preset(string itemId)
        {
            var preset = new DressPreset();
            preset.items.Add(new DressPreset.Item { itemId = itemId });
            return preset;
        }

        [Test]
        public void Save_ThenLoad_RoundTrips_AndCreatesMissingFolder()
        {
            Assert.IsTrue(DressPresetFile.TrySave(path, Preset("chibi.top.hoodie")));

            Assert.IsTrue(DressPresetFile.TryLoad(path, out var loaded));
            Assert.AreEqual("chibi.top.hoodie", loaded.items[0].itemId);
        }

        [Test]
        public void Save_OverExistingFile_ReplacesIt_AndLeavesNoTempFile()
        {
            DressPresetFile.TrySave(path, Preset("old"));

            Assert.IsTrue(DressPresetFile.TrySave(path, Preset("new")));

            DressPresetFile.TryLoad(path, out var loaded);
            Assert.AreEqual("new", loaded.items[0].itemId);
            Assert.AreEqual(1, Directory.GetFiles(dir).Length, "임시 파일이 남으면 안 된다");
        }

        [Test]
        public void Load_MissingFile_ReturnsFalse_WithoutWarning()
        {
            Assert.IsFalse(DressPresetFile.TryLoad(path, out var preset));
            Assert.IsNull(preset);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Load_CorruptFile_ReturnsFalse_AndWarns()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, "{ not json");

            LogAssert.Expect(LogType.Warning, new Regex("깨져"));
            Assert.IsFalse(DressPresetFile.TryLoad(path, out _));
        }

        [Test]
        public void Save_WhenTargetIsLocked_ReturnsFalse_AndKeepsOldContent()
        {
            DressPresetFile.TrySave(path, Preset("old"));

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                LogAssert.Expect(LogType.Warning, new Regex("저장하지 못했습니다"));
                Assert.IsFalse(DressPresetFile.TrySave(path, Preset("new")));
            }

            DressPresetFile.TryLoad(path, out var loaded);
            Assert.AreEqual("old", loaded.items[0].itemId);
            Assert.AreEqual(1, Directory.GetFiles(dir).Length, "실패해도 임시 파일이 남으면 안 된다");
        }
    }
}
