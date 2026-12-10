using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Demo
{
    /// <summary>
    /// 메뉴를 키보드·패드로 고를 수 있게 EventSystem(Input System UI 모듈)을 보장한다.
    /// UI Toolkit 화면도 EventSystem이 있으면 그 모듈로 이동(스틱·십자키·화살표)·결정(A·Enter)을 받는다.
    /// 씬에 이미 있으면 그대로 쓴다. 메뉴의 Awake에서 부른다.
    /// </summary>
    public static class UiEventSystem
    {
        public static EventSystem Ensure()
        {
            var existing = Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
            if (existing != null) return existing;

            var go = new GameObject("EventSystem");
            var eventSystem = go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>(); // 기본 UI 액션(Navigate·Submit·Cancel·Point·Click)을 쓴다
            return eventSystem;
        }
    }
}
