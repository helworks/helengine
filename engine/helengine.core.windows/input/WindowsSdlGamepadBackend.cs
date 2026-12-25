namespace helengine {
    /// <summary>Decorates a borrowed desktop input backend with the first connected SDL2 controller.</summary>
    public sealed class WindowsSdlGamepadBackend : IInputBackend, IInputForegroundState, IDisposable {
        /// <summary>SDL controller button codes differ from the portable button mask used by the engine.</summary>
        static readonly InputGamepadButton[] Buttons = [
            InputGamepadButton.South, InputGamepadButton.East, InputGamepadButton.West, InputGamepadButton.North,
            InputGamepadButton.Select, InputGamepadButton.Home, InputGamepadButton.Start, InputGamepadButton.LeftStick,
            InputGamepadButton.RightStick, InputGamepadButton.LeftShoulder, InputGamepadButton.RightShoulder,
            InputGamepadButton.DPadUp, InputGamepadButton.DPadDown, InputGamepadButton.DPadLeft, InputGamepadButton.DPadRight
        ];
        /// <summary>Provides the original keyboard, mouse, touch and text data.</summary>
        readonly IInputBackend Desktop;
        /// <summary>Supplies focus without requiring the adapter to know a platform window handle.</summary>
        readonly IInputForegroundState Focus;
        /// <summary>Owns one subsystem reference, independent of SDL audio and other clients.</summary>
        readonly IWindowsSdlControllerApi Api;
        /// <summary>One retained and one writable frame avoid changing the previous sample or allocating during play.</summary>
        readonly InputGamepadState[][] Frames = [new InputGamepadState[1], new InputGamepadState[1]];
        /// <summary>Index of the next writable sample.</summary>
        int Next;
        /// <summary>Active SDL handle, or zero when waiting for a supported controller.</summary>
        IntPtr Controller;
        /// <summary>Guards repeated release of the owned subsystem.</summary>
        bool Disposed;

        /// <summary>Starts controller support explicitly. The caller owns the adapter and the host supplies SDL2.</summary>
        public WindowsSdlGamepadBackend(IInputBackend desktop) : this(desktop, new WindowsSdlControllerApi()) { }

        /// <summary>Accepts a substitute SDL API so the complete lifecycle can be exercised without a physical controller.</summary>
        internal WindowsSdlGamepadBackend(IInputBackend desktop, IWindowsSdlControllerApi api) {
            Desktop = desktop ?? throw new ArgumentNullException(nameof(desktop));
            Focus = desktop as IInputForegroundState ??
                throw new ArgumentException("Controller input requires a desktop focus provider.", nameof(desktop));
            Api = api ?? throw new ArgumentNullException(nameof(api));
            Api.Initialize();
        }

        /// <summary>Reports the active window policy of the underlying desktop.</summary>
        public bool IsForegroundActive => Focus.IsForegroundActive;

        /// <summary>Applies the same background preference to keyboard, pointer and controller input.</summary>
        public bool ReceiveInputInBackground {
            get => Desktop.ReceiveInputInBackground;
            set => Desktop.ReceiveInputInBackground = value;
        }

        /// <summary>Captures one foreground frame, retaining raw axis precision and stable button identities.</summary>
        public InputFrameState CaptureFrame() {
            ObjectDisposedException.ThrowIf(Disposed, this);
            if (!ReceiveInputInBackground && !IsForegroundActive) { return new InputFrameState(); }
            InputFrameState frame = Desktop.CaptureFrame();
            if (frame.GamepadCount != 0) { return frame; }
            Api.Pump();
            if (Controller != IntPtr.Zero && !Api.Attached(Controller)) { CloseController(); }
            if (Controller == IntPtr.Zero) { Controller = Api.OpenFirst(); }
            if (Controller == IntPtr.Zero) { return frame; }

            InputGamepadState gamepad = new InputGamepadState {
                Connected = true,
                LeftStickX = Api.Axis(Controller, 0), LeftStickY = Api.Axis(Controller, 1),
                RightStickX = Api.Axis(Controller, 2), RightStickY = Api.Axis(Controller, 3),
                LeftTrigger = Api.Axis(Controller, 4), RightTrigger = Api.Axis(Controller, 5)
            };
            for (int i = 0; i < Buttons.Length; i++) {
                if (Api.Button(Controller, i)) {
                    gamepad.SetButtonDown(Buttons[i], true);
                }
            }
            frame.Gamepads = Frames[Next];
            frame.Gamepads[0] = gamepad;
            frame.GamepadCount = 1;
            Next ^= 1;
            return frame;
        }

        /// <summary>Releases the controller exactly once and drops only this adapter's subsystem reference.</summary>
        public void Dispose() {
            if (Disposed) { return; }
            Disposed = true;
            try { CloseController(); }
            finally { Api.Shutdown(); }
        }

        /// <summary>Removes a detached or closing handle before SDL can report a release failure.</summary>
        void CloseController() {
            IntPtr current = Controller;
            Controller = IntPtr.Zero;
            if (current != IntPtr.Zero) { Api.Close(current); }
        }
    }
}
