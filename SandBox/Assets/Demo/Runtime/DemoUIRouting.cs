using UIStack;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// UI 스택과 데모 게임을 잇는다. <see cref="UIRouter"/>와 같은 오브젝트에 둔다.
    ///
    /// - 처리 안 된 뒤로가기(열린 화면이 없을 때 Esc) → 일시정지 메뉴를 연다.
    /// - 스택의 일시정지 결과 → <see cref="GamePause"/>. 시간·소리는 GamePause 쪽이 멈춘다.
    ///   UIGameBridge의 timeScale 옵션을 쓰지 않는 이유: GamePause가 timeScale과 오디오 일시정지를 이미 묶어서 관리한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIRouter))]
    public sealed class DemoUIRouting : MonoBehaviour
    {
        [Tooltip("Esc로 열 메뉴. 비우면 씬에서 찾는다")]
        [SerializeField] private PauseMenu pauseMenu;

        private UIRouter router;
        private bool pausedByUi;

        private void Awake()
        {
            router = GetComponent<UIRouter>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<PauseMenu>(FindObjectsInactive.Include);
        }

        private void OnEnable()
        {
            router.UnhandledBack += OpenPauseMenu;
            router.PauseChanged += OnPauseChanged;
            OnPauseChanged(router.PausesGame);
        }

        private void OnDisable()
        {
            router.UnhandledBack -= OpenPauseMenu;
            router.PauseChanged -= OnPauseChanged;
            OnPauseChanged(false);
        }

        private void OpenPauseMenu()
        {
            if (pauseMenu != null) pauseMenu.Open();
        }

        private void OnPauseChanged(bool paused)
        {
            if (paused == pausedByUi) return;
            pausedByUi = paused;
            if (paused) GamePause.Pause(this);  // UI가 건 정지만 건다. 다른 시스템의 정지는 건드리지 않는다
            else GamePause.Resume(this);
        }
    }
}
