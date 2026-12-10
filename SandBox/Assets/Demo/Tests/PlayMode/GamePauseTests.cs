using NUnit.Framework;
using UnityEngine;

namespace Demo.Tests
{
    public sealed class GamePauseTests
    {
        private readonly object ui = new();
        private readonly object cutscene = new();
        private float timeScaleBefore;

        [SetUp]
        public void SetUp()
        {
            timeScaleBefore = Time.timeScale;
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            GamePause.Resume(ui);
            GamePause.Resume(cutscene);
            Time.timeScale = timeScaleBefore;
        }

        [Test]
        public void ResumeByOneOwner_KeepsPausedWhileAnotherOwnerHolds()
        {
            int changes = 0;
            void Count(bool _) => changes++;
            GamePause.Changed += Count;
            try
            {
                GamePause.Pause(cutscene);
                GamePause.Pause(ui);
                GamePause.Resume(ui);

                Assert.IsTrue(GamePause.IsPaused, "UI 메뉴를 닫아도 컷신의 정지는 남는다");
                Assert.AreEqual(0f, Time.timeScale);

                GamePause.Resume(cutscene);
                Assert.IsFalse(GamePause.IsPaused);
                Assert.AreEqual(1f, Time.timeScale);
                Assert.AreEqual(2, changes, "첫 정지와 마지막 재개만 알린다");
            }
            finally
            {
                GamePause.Changed -= Count;
            }
        }

        [Test]
        public void TimeScaleChangedByOthersWhilePaused_IsNotOverwritten()
        {
            Time.timeScale = 0.5f;
            GamePause.Pause(ui);
            Time.timeScale = 0.2f; // 멈춘 동안 다른 시스템이 바꿈

            GamePause.Resume(ui);

            Assert.AreEqual(0.2f, Time.timeScale, 1e-5f);
        }

        [Test]
        public void AlreadyStopped_IsLeftStoppedOnResume()
        {
            Time.timeScale = 0f; // 다른 시스템이 이미 멈춰 둠
            GamePause.Pause(ui);
            GamePause.Resume(ui);

            Assert.AreEqual(0f, Time.timeScale, "내가 멈춘 게 아니면 풀지 않는다");
        }
    }
}
