using Xunit;

namespace helengine.editor.tests {
    /// <summary>Checks that human-readable controls round-trip to the physical IDs used by the input system.</summary>
    public sealed class EditorInputControlsTests {
        /// <summary>Device family, axis, button and device slots must all survive selection and display.</summary>
        [Fact]
        public void SupportsNamesAndMultipleDevices() {
            RoundTrip("Keyboard", "Space", InputDeviceKind.Keyboard, InputControlKind.Button, 0, (int)Keys.Space);
            RoundTrip("Gamepad button", "West", InputDeviceKind.Gamepad, InputControlKind.Button, 2, (int)InputGamepadButton.West);
            RoundTrip("Gamepad axis", "LeftTrigger", InputDeviceKind.Gamepad, InputControlKind.Axis, 1, 4);
            RoundTrip("Mouse button", "Secondary", InputDeviceKind.Mouse, InputControlKind.Button, 0, 1);
            RoundTrip("Pointer move", "Y", InputDeviceKind.Pointer, InputControlKind.PointerDelta, 0, 1);
            RoundTrip("Mouse wheel", "Wheel", InputDeviceKind.Mouse, InputControlKind.ScrollWheel, 0, 0);
            RoundTrip("Gamepad button", "43", InputDeviceKind.Gamepad, InputControlKind.Button, 0, 43);
        }

        /// <summary>Unknown input names and negative device slots should be diagnosed during editing.</summary>
        [Fact]
        public void RejectsInvalidControls() {
            Assert.Throws<ArgumentException>(() => EditorInputControls.Parse("Keyboard", "Spece", 0));
            Assert.Throws<ArgumentException>(() => EditorInputControls.Parse("Keyboard", "None", 0));
            Assert.Throws<ArgumentException>(() => EditorInputControls.Parse("Gamepad axis", "Z", 0));
            Assert.Throws<ArgumentException>(() => EditorInputControls.Parse("Mouse wheel", "X", 0));
            Assert.Throws<ArgumentException>(() => EditorInputControls.Parse("Keyboard", "E", 1));
            Assert.Throws<ArgumentException>(() => EditorInputControls.Parse("Gamepad button", "North", -1));
        }

        /// <summary>Checks parse, display and a case insensitive second edit.</summary>
        static void RoundTrip(string group, string name, InputDeviceKind device, InputControlKind control, int slot, int index) {
            InputControlId id = new InputControlId(device, control, slot, index);
            Assert.Equal(id, EditorInputControls.Parse(group, name.ToLowerInvariant(), slot));
            Assert.Equal(group, EditorInputControls.Group(id));
            Assert.Equal(name, EditorInputControls.Name(id));
            Assert.Contains(group, EditorInputControls.Groups);
        }
    }
}
