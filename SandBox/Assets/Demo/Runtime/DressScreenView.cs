using AvatarDress.UI;
using UIStack;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 옷 꾸미기 화면(<see cref="DressCustomizeScreen"/>)을 UI 스택의 GameMenu 레이어 화면으로 만든다.
    /// AvatarDress.UI는 UI 스택을 모르는 채로 두고, 같은 오브젝트에 이 컴포넌트를 붙여 잇는다.
    ///
    /// - 꾸미기 화면이 어느 경로로 열리든(C 키, 구석 '옷 갈아입기' 버튼) 스택에도 연다. 닫힐 때도 같다.
    /// - 뒤로가기(Esc)는 스택이 포커스를 가진 이 화면에만 준다 → <see cref="DressCustomizeScreen.RequestReturn"/>
    ///   (확인창이 떠 있으면 확인창만 닫고, 아니면 돌아가기). 처리했으므로 일시정지 메뉴는 열리지 않는다.
    /// - 입력 모드 Menu(캐릭터 이동·카메라 막음), 일시정지 안 함(게임은 계속 흐름).
    /// - 상태는 문서 전체가 아니라 'screen' 요소에만 반영한다. 같은 문서의 '옷 갈아입기' 버튼은 닫혀 있을 때 보여야 한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DressCustomizeScreen))]
    public sealed class DressScreenView : ToolkitActivatableView
    {
        private DressCustomizeScreen screen;

        protected override string DefaultLayerName => "GameMenu";
        protected override string RootElementName => "screen";

        private void Awake()
        {
            screen = GetComponent<DressCustomizeScreen>();
            SetInputConfig(UIInputConfig.Menu);
            SetPausesGame(false);
            screen.Opened += OnScreenOpened;
            screen.Closed += OnScreenClosed;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (screen == null) return;
            screen.Opened -= OnScreenOpened;
            screen.Closed -= OnScreenClosed;
        }

        private void OnScreenOpened()
        {
            if (!IsOpen) Open();
        }

        private void OnScreenClosed()
        {
            if (IsOpen) Close();
        }

        // 스택 쪽에서 닫힌 경우(전부 닫기 등)에는 꾸미기 화면도 닫는다.
        protected override void OnClosed()
        {
            if (screen != null && screen.IsOpen) screen.Close();
        }

        protected override bool HandleBack()
        {
            screen.RequestReturn();
            return true;
        }
    }
}
