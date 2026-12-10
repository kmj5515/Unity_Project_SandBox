using UIStack;

namespace Demo
{
    /// <summary>
    /// 월드 쪽 입력(이동·카메라·단축키·문)을 지금 받아도 되는지 한 곳에서 정한다.
    /// 막히는 경우: 일시정지(GamePause), 화면 전환(씬 이동·문 드나들기 페이드), UI 스택이 게임 입력을 막을 때(메뉴·꾸미기 화면).
    /// 새로 입력을 받는 컴포넌트는 조건을 따로 쓰지 말고 이것을 본다.
    /// </summary>
    public static class GameplayInput
    {
        /// <param name="uiRouter">씬의 UI 라우터. 없으면(테스트·UI 없는 씬) UI 조건은 건너뛴다.</param>
        public static bool IsBlocked(UIRouter uiRouter) =>
            GamePause.IsPaused || SceneTransition.IsBusy || (uiRouter != null && !uiRouter.GameplayInputAllowed);
    }
}
