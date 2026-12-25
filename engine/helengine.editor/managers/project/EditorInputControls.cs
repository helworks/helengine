using System.Globalization;

namespace helengine.editor {
    /// <summary>Human-readable physical controls used only by the editor. The HELE file stores the engine IDs.</summary>
    internal static class EditorInputControls {
        /// <summary>Exposes the same six signed axes as InputGamepadState in runtime order.</summary>
        static readonly string[] Axes = ["LeftStickX", "LeftStickY", "RightStickX", "RightStickY", "LeftTrigger", "RightTrigger"];

        /// <summary>Available device and control pairs. A device slot selects a particular gamepad.</summary>
        internal static readonly string[] Groups = [
            "Keyboard", "Gamepad button", "Gamepad axis", "Mouse button", "Mouse move",
            "Mouse wheel", "Pointer button", "Pointer move", "Pointer wheel"
        ];

        /// <summary>Short help for the control field of the current group.</summary>
        internal static string Hint(string group) {
            return group switch {
                "Keyboard" => "Keys include W, Space, LeftShift, D1, F5 and Escape.",
                "Gamepad button" => "Use South, East, West, North, Start or DPadUp.",
                "Gamepad axis" => "Use LeftStickX, RightStickY, LeftTrigger or RightTrigger.",
                "Mouse button" or "Pointer button" => "Use Primary, Secondary, Middle, Back or Forward.",
                "Mouse move" or "Pointer move" => "Use X or Y. A negative scale reverses the direction.",
                _ => "Use Wheel. A negative scale reverses the direction."
            };
        }

        /// <summary>Resolves the visible selection for an existing engine control.</summary>
        internal static string Group(InputControlId control) {
            if (control.DeviceKind == InputDeviceKind.Keyboard) { return "Keyboard"; }
            string kind = control.ControlKind switch {
                InputControlKind.Axis => "axis",
                InputControlKind.Button => "button",
                InputControlKind.PointerDelta => "move",
                InputControlKind.ScrollWheel => "wheel",
                _ => throw new ArgumentException("Unknown physical control.")
            };
            return control.DeviceKind + " " + kind;
        }

        /// <summary>Uses engine enum names, retaining unnamed platform button IDs as numbers.</summary>
        internal static string Name(InputControlId control) {
            int index = control.ControlIndex;
            return control.ControlKind switch {
                InputControlKind.Axis => Axes[index],
                InputControlKind.PointerDelta => index == 0 ? "X" : "Y",
                InputControlKind.ScrollWheel => "Wheel",
                _ when control.DeviceKind == InputDeviceKind.Keyboard => ((Keys)index).ToString(),
                _ when control.DeviceKind == InputDeviceKind.Gamepad => ((InputGamepadButton)index).ToString(),
                _ => ((InputPointerButton)index).ToString()
            };
        }

        /// <summary>Converts an editor selection to one device and slot. Rejects mistyped controls.</summary>
        internal static InputControlId Parse(string group, string name, int slot) {
            name = name.Trim();
            if (slot < 0 || slot != 0 && !group.StartsWith("Gamepad ", StringComparison.Ordinal)) {
                throw new ArgumentException("Use slot 0 for keyboard, mouse and pointer. Gamepad slots start at 0.");
            }
            InputDeviceKind device = group switch {
                "Keyboard" => InputDeviceKind.Keyboard,
                "Gamepad button" or "Gamepad axis" => InputDeviceKind.Gamepad,
                "Mouse button" or "Mouse move" or "Mouse wheel" => InputDeviceKind.Mouse,
                "Pointer button" or "Pointer move" or "Pointer wheel" => InputDeviceKind.Pointer,
                _ => throw new ArgumentException("Choose a control group.")
            };
            InputControlKind kind = group switch {
                "Gamepad axis" => InputControlKind.Axis,
                "Mouse move" or "Pointer move" => InputControlKind.PointerDelta,
                "Mouse wheel" or "Pointer wheel" => InputControlKind.ScrollWheel,
                _ => InputControlKind.Button
            };
            int index = kind switch {
                InputControlKind.Axis => Array.FindIndex(Axes, axis => axis.Equals(name, StringComparison.OrdinalIgnoreCase)),
                InputControlKind.PointerDelta => name.ToUpperInvariant() switch { "X" => 0, "Y" => 1, _ => -1 },
                InputControlKind.ScrollWheel => name.Equals("Wheel", StringComparison.OrdinalIgnoreCase) ? 0 : -1,
                _ when device == InputDeviceKind.Keyboard => Button<Keys>(name, 1, 255),
                _ when device == InputDeviceKind.Gamepad => Button<InputGamepadButton>(name, 0, 63),
                _ => Button<InputPointerButton>(name, 0, (int)InputPointerButton.Forward)
            };
            if (index < 0) { throw new ArgumentException($"Unknown control in {group}. {Hint(group)}"); }
            return new InputControlId(device, kind, slot, index);
        }

        /// <summary>Accepts a single named button or an explicit physical index within the supported range.</summary>
        static int Button<T>(string name, int min, int max) where T : struct, Enum {
            if (name.Contains(',') || !Enum.TryParse(name, true, out T value)) { return -1; }
            int number = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            return number >= min && number <= max ? number : -1;
        }
    }
}
