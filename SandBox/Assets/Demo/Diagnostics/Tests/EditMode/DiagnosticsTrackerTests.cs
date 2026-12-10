using System.Collections.Generic;
using AssetLoader;
using Audio;
using NUnit.Framework;
using UnityEngine;

namespace Demo.Diagnostics.Tests
{
    public sealed class DiagnosticsTrackerTests
    {
        private DiagnosticsTracker tracker;
        private DiagnosticsLog Log => tracker.Log;

        [SetUp]
        public void SetUp() => tracker = new DiagnosticsTracker(new DiagnosticsLog(50));

        private static AssetEntryInfo Asset(string key, AssetEntryState state, int refs, float releaseIn = -1f) =>
            new(key, typeof(Texture2D), state, refs, releaseIn);

        private void Assets(params AssetEntryInfo[] entries) => tracker.ObserveAssets(new List<AssetEntryInfo>(entries), 30f, 0f);
        private void Banks(params BankEntryInfo[] entries) => tracker.ObserveBanks(new List<BankEntryInfo>(entries), 10f, 0f);

        private List<string> Messages()
        {
            var list = new List<string>();
            for (int i = Log.Count - 1; i >= 0; i--) list.Add(Log[i].Message); // 오래된 순
            return list;
        }

        [Test]
        public void FirstObservation_IsBaselineOnly()
        {
            Assets(Asset("Hat", AssetEntryState.Loaded, 1));
            Banks(new BankEntryInfo("Forest", 1, true, -1f));
            tracker.ObserveZones("Forest", null, 0f);
            tracker.ObserveUI(new List<UIViewSnapshot>(), "Game/Visible", false, 0f);

            Assert.AreEqual(0, Log.Count);
        }

        [Test]
        public void Asset_LoadLifecycle_IsLoggedInOrder()
        {
            Assets();
            Assets(Asset("Hat", AssetEntryState.Queued, 0));
            Assets(Asset("Hat", AssetEntryState.Loading, 0));
            Assets(Asset("Hat", AssetEntryState.Loaded, 1));
            Assets(Asset("Hat", AssetEntryState.Loaded, 0, 30f));
            Assets();

            CollectionAssert.AreEqual(new[]
            {
                "대기열에 들어감: Hat (Texture2D)",
                "로드 시작: Hat (Texture2D)",
                "로드 완료: Hat (Texture2D)",
                "참조 0, 30초 뒤 해제 예정: Hat (Texture2D)",
                "유예가 끝나 해제: Hat (Texture2D)",
            }, Messages());
        }

        [Test]
        public void Asset_ReusedDuringGrace_IsCalledOut()
        {
            Assets(Asset("Hat", AssetEntryState.Loaded, 0, 12f));
            Assets(Asset("Hat", AssetEntryState.Loaded, 1));

            CollectionAssert.AreEqual(new[] { "해제 대기 중 다시 쓰임, 다시 로드하지 않음: Hat (Texture2D)" }, Messages());
        }

        [Test]
        public void Asset_RemovedWhileReferenced_IsReportedAsCancelOrFailure()
        {
            Assets(Asset("Hat", AssetEntryState.Loading, 0));
            Assets();

            CollectionAssert.AreEqual(new[] { "해제(취소 또는 실패): Hat (Texture2D)" }, Messages());
        }

        [Test]
        public void Bank_Lifecycle_AndReuse()
        {
            Banks();
            Banks(new BankEntryInfo("Forest", 1, false, -1f));
            Banks(new BankEntryInfo("Forest", 1, true, -1f));
            Banks(new BankEntryInfo("Forest", 0, true, 10f));
            Banks(new BankEntryInfo("Forest", 1, true, -1f));
            Banks(new BankEntryInfo("Forest", 0, true, 10f));
            Banks();

            CollectionAssert.AreEqual(new[]
            {
                "뱅크 로드 요청: Forest",
                "뱅크 올라옴: Forest",
                "뱅크 참조 0, 10초 뒤 언로드 예정: Forest",
                "언로드 대기 중 다시 쓰임, 다시 올리지 않음: Forest",
                "뱅크 참조 0, 10초 뒤 언로드 예정: Forest",
                "뱅크 언로드: Forest",
            }, Messages());
        }

        [Test]
        public void Zones_LogOnlyChanges()
        {
            tracker.ObserveZones(null, null, 0f);
            tracker.ObserveZones("Forest", null, 0f);
            tracker.ObserveZones("Forest", null, 0f);
            tracker.ObserveZones("Village", "Cave", 0f);

            CollectionAssert.AreEqual(new[]
            {
                "앰비언스 존: 없음 → Forest",
                "앰비언스 존: Forest → Village",
                "리버브 존: 없음 → Cave",
            }, Messages());
        }

        [Test]
        public void UI_OpenCloseFocusModeAndPause()
        {
            var hud = new UIViewSnapshot(1, "Game", "Hud", true);
            var pause = new UIViewSnapshot(2, "Menu", "PauseMenu", true);
            var hudUnder = new UIViewSnapshot(1, "Game", "Hud", false);

            tracker.ObserveUI(new List<UIViewSnapshot> { hud }, "Game/Visible", false, 0f);
            tracker.ObserveUI(new List<UIViewSnapshot> { hudUnder, pause }, "Menu/Visible", true, 0f);
            tracker.ObserveUI(new List<UIViewSnapshot> { hud }, "Game/Visible", false, 0f);

            CollectionAssert.AreEqual(new[]
            {
                "열림: Menu/PauseMenu",
                "입력 포커스 → PauseMenu",
                "입력 모드: Game/Visible → Menu/Visible",
                "게임 일시정지",
                "닫힘: Menu/PauseMenu",
                "입력 포커스 → Hud",
                "입력 모드: Menu/Visible → Game/Visible",
                "게임 재개",
            }, Messages());
        }

        [Test]
        public void Log_KeepsNewestWithinCapacity()
        {
            var log = new DiagnosticsLog(3);
            for (int i = 0; i < 5; i++) log.Add(i, DiagnosticsSource.UI, i.ToString());

            Assert.AreEqual(3, log.Count);
            Assert.AreEqual("4", log[0].Message);
            Assert.AreEqual("2", log[2].Message);
            Assert.AreEqual(5, log.Version);
        }
    }
}
