namespace helengine.core.tests.input {
    /// <summary>Exercises keyboard and mouse through the same action and context state as gamepads.</summary>
    public sealed class DesktopActionBindingTests {
        /// <summary>Releasing a key and switching focus produces no repeated presses or stale held state.</summary>
        [Fact]
        public void KeyboardActionRespectsFocusScaleAndEdges() {
            InputContextId context = new InputContextId(7);
            InputActionId action = new InputActionId(20);
            InputSystem input = new InputSystem();
            input.RegisterBinding(new InputBinding(context, action, new InputControlId(
                InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.E), -0.5f));
            input.PushContext(context);
            input.SetKeyboardState(new KeyboardState(Keys.E));
            input.EarlyUpdate();
            Assert.True(input.WasActionPressed(action));
            Assert.Equal(-0.5f, input.GetActionValue(action));
            input.Update();
            input.EarlyUpdate();
            Assert.True(input.IsActionDown(action));
            Assert.False(input.WasActionPressed(action));
            input.Update();
            input.SetKeyboardActive(false);
            input.EarlyUpdate();
            Assert.False(input.IsActionDown(action));
            Assert.True(input.WasActionReleased(action));
            input.Update();
            input.SetKeyboardState(new KeyboardState());
            input.SetKeyboardActive(true);
            input.EarlyUpdate();
            Assert.False(input.WasActionPressed(action));
            Assert.False(input.WasActionReleased(action));
        }

        /// <summary>Mouse buttons use the engine pointer numbering and movement retains its sign and scale.</summary>
        [Fact]
        public void MouseAndKeyboardDriveOneActionWithoutDoublePressing() {
            InputContextId context = new InputContextId(8);
            InputActionId action = new InputActionId(3);
            InputActionId delta = new InputActionId(4);
            InputSystem input = new InputSystem();
            input.RegisterBinding(new InputBinding(context, action,
                new InputControlId(InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.Space), 1f));
            input.RegisterBinding(new InputBinding(context, action, new InputControlId(
                InputDeviceKind.Mouse, InputControlKind.Button, 0, (int)InputPointerButton.Secondary), 1f));
            input.RegisterBinding(new InputBinding(context, delta,
                new InputControlId(InputDeviceKind.Mouse, InputControlKind.PointerDelta, 0, 0), -2f));
            input.PushContext(context);
            ActionFrameBackend backend = new ActionFrameBackend();
            input.SetBackend(backend);
            backend.Next = new InputFrameState { Keyboard = new KeyboardState(Keys.Space) };
            input.EarlyUpdate();
            Assert.True(input.WasActionPressed(action));
            input.Update();
            backend.Next = new InputFrameState {
                Mouse = new MouseState(12, 5, 0, ButtonState.Released, ButtonState.Released, ButtonState.Pressed,
                    ButtonState.Released, ButtonState.Released)
            };
            input.EarlyUpdate();
            Assert.True(input.IsActionDown(action));
            Assert.False(input.WasActionPressed(action));
            Assert.False(input.WasActionReleased(action));
            Assert.Equal(-24f, input.GetActionValue(delta));
            input.Update();
            backend.Next = new InputFrameState();
            input.EarlyUpdate();
            Assert.True(input.WasActionReleased(action));
        }
    }
}
