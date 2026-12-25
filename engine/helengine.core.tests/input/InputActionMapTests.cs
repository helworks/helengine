namespace helengine.core.tests.input {
    /// <summary>Checks that project action editing cannot silently corrupt the existing logical input table.</summary>
    public sealed class InputActionMapTests {
        /// <summary>Names and identifiers stay unambiguous, even when a project uses more than one context.</summary>
        [Fact]
        public void DuplicateAndReservedIdentitiesAreRejectedBeforeMutation() {
            InputActionMapAsset map = new InputActionMapAsset();
            InputContextId play = new InputContextId(1);
            InputActionId id = new InputActionId(1);
            map.Define("Play.Use", play, id);
            Assert.Throws<ArgumentException>(() => map.Define("Play.Use", play, new InputActionId(2)));
            Assert.Throws<ArgumentException>(() => map.Define("Play.Drop", new InputContextId(2), id));
            Assert.Throws<ArgumentException>(() => map.Define(" ", play, new InputActionId(3)));
            Assert.Throws<ArgumentException>(() => map.Define("Play.Back", play, StandardPlatformActionIds.ReturnActionId));
            Assert.Throws<ArgumentException>(() => map.Define("Play.Menu", StandardPlatformActionIds.ContextId, new InputActionId(9)));
            Assert.Throws<KeyNotFoundException>(() => map.Require("play.use"));
            Assert.Equal(1, map.Count);
        }

        /// <summary>Replacing and clearing one control preserves every other context and binding.</summary>
        [Fact]
        public void RebindingOneContextDoesNotChangeTheOther() {
            InputActionMapAsset map = new InputActionMapAsset();
            InputActionDefinition play = map.Define("Play.Use", new InputContextId(1), new InputActionId(2));
            InputActionDefinition menu = map.Define("Menu.Use", new InputContextId(2), new InputActionId(3));
            InputControlId original = new InputControlId(InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.E);
            menu.Bind(original);
            play.Bind(original);
            InputSystem system = new InputSystem();
            system.PushContext(play.Context);
            system.PushContext(menu.Context);
            map.Apply(system, play.Context);
            map.Apply(system, menu.Context);
            play.Rebind(0, new InputControlId(InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.F));
            map.Apply(system, play.Context);
            system.SetKeyboardState(new KeyboardState(Keys.E));
            system.EarlyUpdate();
            Assert.True(system.IsActionDown(menu.Id));
            Assert.False(system.IsActionDown(play.Id));
            system.Update();
            system.SetKeyboardState(new KeyboardState(Keys.F));
            system.EarlyUpdate();
            Assert.True(system.WasActionReleased(menu.Id));
            Assert.True(system.WasActionPressed(play.Id));
            system.Update();
            play.Unbind(0);
            map.Apply(system, play.Context);
            system.EarlyUpdate();
            Assert.False(system.IsActionDown(play.Id));
        }

        /// <summary>Invalid scales, physical codes and collisions cannot replace an already valid control.</summary>
        [Fact]
        public void InvalidBindingsKeepPriorValues() {
            InputActionDefinition action = new InputActionMapAsset().Define("Use", new InputContextId(1), new InputActionId(1));
            InputControlId control = new InputControlId(InputDeviceKind.Gamepad, InputControlKind.Button, 0, 1);
            action.Bind(control);
            Assert.Throws<ArgumentException>(() => action.Bind(control));
            Assert.Throws<ArgumentOutOfRangeException>(() => action.Rebind(0, control, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => action.Rebind(0, control, 0f));
            Assert.Throws<ArgumentException>(() => action.Rebind(0, new InputControlId(InputDeviceKind.Gamepad, InputControlKind.Axis, 0, 6)));
            Assert.Throws<ArgumentException>(() => action.Rebind(0, new InputControlId(InputDeviceKind.Pointer, InputControlKind.Button, -1, 0)));
            Assert.Throws<ArgumentException>(() => action.Rebind(0, new InputControlId((InputDeviceKind)120, InputControlKind.Button, 0, 1)));
            Assert.Equal(1, action.BindingCount);
            Assert.Equal(control, action.GetBinding(0).Control);
            Assert.Equal(1f, action.GetBinding(0).Scale);
        }
    }
}
