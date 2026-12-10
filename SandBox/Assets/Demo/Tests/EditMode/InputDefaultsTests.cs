using System.Linq;
using NUnit.Framework;
using UnityEngine.InputSystem;

namespace Demo.Tests
{
    public class InputDefaultsTests
    {
        [Test]
        public void KeyboardOnlyAction_GetsGamepadBinding()
        {
            using var action = new InputAction("t", InputActionType.Button, "<Keyboard>/escape");
            InputDefaults.EnsureGamepadBinding(action, "<Gamepad>/start");
            Assert.That(action.bindings.Select(b => b.path), Is.EqualTo(new[] { "<Keyboard>/escape", "<Gamepad>/start" }));
        }

        [Test]
        public void ActionWithAnyGamepadBinding_IsLeftAlone()
        {
            using var action = new InputAction("t", InputActionType.Button, "<Keyboard>/escape");
            action.AddBinding("<Gamepad>/select");
            InputDefaults.EnsureGamepadBinding(action, "<Gamepad>/start");
            Assert.That(action.bindings.Select(b => b.path), Is.EqualTo(new[] { "<Keyboard>/escape", "<Gamepad>/select" }));
        }

        [Test]
        public void CalledTwice_AddsOnce()
        {
            using var action = new InputAction("t", InputActionType.Button, "<Keyboard>/c");
            InputDefaults.EnsureGamepadBinding(action, "<Gamepad>/buttonNorth");
            InputDefaults.EnsureGamepadBinding(action, "<Gamepad>/buttonNorth");
            Assert.That(action.bindings.Count, Is.EqualTo(2));
        }
    }
}
