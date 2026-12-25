namespace helengine {
    /// <summary>One named action with editable physical bindings in the engine's input system.</summary>
    public sealed class InputActionDefinition {
        /// <summary>Controls in priority order when two bindings have the same absolute value.</summary>
        readonly List<InputBinding> Bindings = new List<InputBinding>();

        /// <summary>Builds the action after the map has checked the name, context and identifier.</summary>
        internal InputActionDefinition(string name, InputContextId context, InputActionId id) {
            Name = name;
            Context = context;
            Id = id;
        }

        /// <summary>Gets the exact, case-sensitive project name.</summary>
        public string Name { get; }
        /// <summary>Gets the context in which the bindings have meaning.</summary>
        public InputContextId Context { get; }
        /// <summary>Gets the numeric ID passed to the input system.</summary>
        public InputActionId Id { get; }
        /// <summary>Gets the number of assigned controls.</summary>
        public int BindingCount => Bindings.Count;

        /// <summary>Reads an immutable physical binding in authoring order.</summary>
        public InputBinding GetBinding(int index) {
            return Bindings[index];
        }

        /// <summary>Appends a distinct control, with optional axis reversal or scaling.</summary>
        public void Bind(InputControlId control, float scale = 1f) {
            Bindings.Add(CreateBinding(control, scale, -1));
        }

        /// <summary>Replaces one control after validating the entire edit.</summary>
        public void Rebind(int index, InputControlId control, float scale = 1f) {
            Bindings[index] = CreateBinding(control, scale, index);
        }

        /// <summary>Clears a control while retaining the action and all other assignments.</summary>
        public void Unbind(int index) {
            Bindings.RemoveAt(index);
        }

        /// <summary>Rejects unsupported controls and ambiguous duplicate assignments before editing the table.</summary>
        InputBinding CreateBinding(InputControlId control, float scale, int replace) {
            if (!float.IsFinite(scale) || scale == 0f) {
                throw new ArgumentOutOfRangeException(nameof(scale), "The binding scale must be finite and nonzero.");
            }
            if (!IsSupported(control)) {
                throw new ArgumentException($"Unsupported {control.DeviceKind} {control.ControlKind} control {control.ControlIndex}.", nameof(control));
            }
            for (int i = 0; i < Bindings.Count; i++) {
                if (i != replace && Bindings[i].Control == control) {
                    throw new ArgumentException($"Duplicate control for '{Name}'.", nameof(control));
                }
            }
            return new InputBinding(Context, Id, control, scale);
        }

        /// <summary>Matches raw button masks, gamepad axis order and pointer axes handled by the input system.</summary>
        static bool IsSupported(InputControlId control) {
            int index = control.ControlIndex;
            if (control.DeviceIndex < 0 || index < 0) { return false; }
            if (control.DeviceKind == InputDeviceKind.Gamepad) {
                return control.ControlKind == InputControlKind.Button && index < 64 ||
                    control.ControlKind == InputControlKind.Axis && index < 6;
            }
            if (control.DeviceIndex != 0) { return false; }
#if DESKTOP_PLATFORM
            if (control.DeviceKind == InputDeviceKind.Keyboard) {
                return control.ControlKind == InputControlKind.Button && index > 0 && index < 256;
            }
            if (control.DeviceKind != InputDeviceKind.Pointer && control.DeviceKind != InputDeviceKind.Mouse) { return false; }
#else
            if (control.DeviceKind != InputDeviceKind.Pointer) { return false; }
#endif
            return control.ControlKind == InputControlKind.Button && index <= (int)InputPointerButton.Forward ||
                control.ControlKind == InputControlKind.PointerDelta && index < 2 ||
                control.ControlKind == InputControlKind.ScrollWheel && index == 0;
        }
    }
}
