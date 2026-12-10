using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PerfHud
{
    /// <summary>
    /// HUD에 탭으로 끼워 넣는 게임 전용 화면(예: 에셋 로더·오디오·UI 스택 상태).
    /// 패키지는 게임 시스템을 모른다. 프로젝트가 구현해서 <see cref="PerfHudPanels.Register"/>로 등록한다.
    /// </summary>
    public interface IPerfHudPanel
    {
        /// <summary>탭 이름.</summary>
        string Title { get; }

        /// <summary>탭이 처음 필요해질 때 한 번 불린다. root 아래에 화면을 만든다. HUD가 다시 만들어지면 다시 불린다.</summary>
        void Build(VisualElement root);

        /// <summary>
        /// HUD 갱신 주기마다 불린다. 탭이 안 보여도(visible=false) 불린다.
        /// 숨겨져 있는 동안에도 관찰을 이어 가야 하는 패널(타임라인 등)을 위해서다. 그리기는 visible일 때만 하면 된다.
        /// </summary>
        void Refresh(float now, bool visible);
    }

    /// <summary>패널 등록소. 순서대로 탭이 된다.</summary>
    public static class PerfHudPanels
    {
        private static readonly List<IPerfHudPanel> panels = new();

        public static IReadOnlyList<IPerfHudPanel> All => panels;

        public static event Action Changed;

        public static void Register(IPerfHudPanel panel)
        {
            if (panel == null || panels.Contains(panel)) return;
            panels.Add(panel);
            Changed?.Invoke();
        }

        public static void Unregister(IPerfHudPanel panel)
        {
            if (panels.Remove(panel)) Changed?.Invoke();
        }

        // 도메인 리로드를 끈 에디터에서 이전 플레이의 패널이 남지 않게.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            panels.Clear();
            Changed = null;
        }
    }
}
