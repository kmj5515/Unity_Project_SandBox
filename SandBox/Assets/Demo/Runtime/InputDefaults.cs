using UnityEngine.InputSystem;

namespace Demo
{
    /// <summary>
    /// 씬에 저장된 InputAction은 필드 초기값이 아니라 저장된 바인딩을 쓴다. 그래서 키보드만 있던 시절에 만든 씬에는
    /// 패드 바인딩이 없다. 액션을 켜기 전에 불러 패드 바인딩이 하나도 없을 때만 기본 패드 버튼을 붙인다.
    /// 인스펙터에서 패드 버튼을 직접 정했다면 건드리지 않는다.
    /// </summary>
    public static class InputDefaults
    {
        public static void EnsureGamepadBinding(InputAction action, string gamepadPath)
        {
            if (action == null || string.IsNullOrEmpty(gamepadPath)) return;
            foreach (var binding in action.bindings)
                if (binding.path != null && binding.path.StartsWith("<Gamepad>")) return;
            action.AddBinding(gamepadPath);
        }
    }
}
