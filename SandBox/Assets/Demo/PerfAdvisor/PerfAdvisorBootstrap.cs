using PerfHud;
using UnityEngine;

namespace Demo.PerfAdvisor
{
    /// <summary>
    /// 게임이 시작될 때 성능 HUD에 Claude 상담 창구를 꽂는다.
    /// 이 어셈블리는 에디터와 개발 빌드에서만 컴파일된다(asmdef의 defineConstraints). 릴리스 빌드에는 SDK도, 이 코드도 들어가지 않는다.
    /// </summary>
    internal static class PerfAdvisorBootstrap
    {
        // PerfHudController가 SubsystemRegistration에서 AdvisorClient를 비우므로, 그 뒤에 넣는다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            PerfHudController.AdvisorClient ??= new ClaudePerfAdvisorClient();
        }
    }
}
