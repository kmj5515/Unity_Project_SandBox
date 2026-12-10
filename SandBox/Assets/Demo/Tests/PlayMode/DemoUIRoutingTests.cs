using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UIStack;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Demo.Tests
{
    /// <summary>
    /// 데모의 UI 스택 연결: Esc(뒤로가기) → 일시정지 메뉴 → GamePause, 꾸미기 같은 GameMenu 화면이 Esc를 가져가는 경우.
    /// 실제 일시정지 메뉴 UXML과 패널 설정을 쓴다.
    /// </summary>
    public class DemoUIRoutingTests
    {
        readonly List<Object> created = new List<Object>();
        UIRouter router;
        PauseMenu pauseMenu;
        float timeScaleBefore;

        /// <summary>뒤로가기를 늘 자기가 처리하는 GameMenu 화면(꾸미기 화면 대역).</summary>
        sealed class HandlesBack : ToolkitActivatableView
        {
            public int BackCount;
            protected override string DefaultLayerName => "GameMenu";

            protected override bool HandleBack()
            {
                BackCount++;
                return true;
            }
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            timeScaleBefore = Time.timeScale;

            var menuGo = new GameObject("PauseMenu");
            created.Add(menuGo);
            menuGo.SetActive(false);
            var doc = menuGo.AddComponent<UIDocument>();
#if UNITY_EDITOR
            doc.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/Demo/UI/PauseMenuPanelSettings.asset");
            doc.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/Demo/UI/PauseMenu.uxml");
#endif
            pauseMenu = menuGo.AddComponent<PauseMenu>();

            var ui = new GameObject("UI");
            created.Add(ui);
            router = ui.AddComponent<UIRouter>();
            ui.AddComponent<DemoUIRouting>();

            menuGo.SetActive(true);
            yield return null; // UIDocument가 트리를 만들 시간
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in created)
                if (obj) Object.DestroyImmediate(obj);
            created.Clear();
            if (router != null) GamePause.Resume(router.GetComponent<DemoUIRouting>());
            Time.timeScale = timeScaleBefore;
        }

        [UnityTest]
        public IEnumerator Esc_WithNothingOpen_OpensPauseMenu_AndPausesGame()
        {
            router.Back();
            yield return null;

            Assert.IsTrue(pauseMenu.IsOpen);
            Assert.IsTrue(pauseMenu.IsVisible);
            Assert.IsTrue(GamePause.IsPaused);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsFalse(router.GameplayInputAllowed, "메뉴가 열려 있으면 이동·카메라가 멈춘다");
        }

        [UnityTest]
        public IEnumerator EscAgain_ClosesPauseMenu_AndResumes()
        {
            router.Back();
            yield return null;

            router.Back();
            yield return null;

            Assert.IsFalse(pauseMenu.IsOpen);
            Assert.IsFalse(GamePause.IsPaused);
            Assert.AreEqual(timeScaleBefore, Time.timeScale);
            Assert.IsTrue(router.GameplayInputAllowed);
        }

        [UnityTest]
        public IEnumerator Esc_WhileGameMenuScreenOpen_GoesToThatScreen_NotPauseMenu()
        {
            var go = new GameObject("Dress");
            created.Add(go);
            go.AddComponent<UIDocument>().panelSettings = pauseMenu.Document.panelSettings;
            var dress = go.AddComponent<HandlesBack>();
            yield return null;
            Assert.IsTrue(dress.Open());

            router.Back();
            yield return null;

            Assert.AreEqual(1, dress.BackCount);
            Assert.IsFalse(pauseMenu.IsOpen, "같은 Esc로 일시정지 메뉴가 열리면 안 된다(예전 DressHasEscape가 막던 버그)");
            Assert.IsFalse(GamePause.IsPaused);
        }
    }
}
