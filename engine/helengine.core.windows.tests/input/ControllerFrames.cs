namespace helengine.core.windows.tests.input {
    /// <summary>Simulates SDL controller connection and a focused desktop without touching real devices.</summary>
    sealed class ControllerFrames : IWindowsSdlControllerApi, IInputBackend, IInputForegroundState {
        /// <summary>Tracks every opened handle across detach and reconnect.</summary>
        public int Opens;
        /// <summary>Counts returns of an owned handle.</summary>
        public int Closes;
        /// <summary>Counts SDL subsystem reference acquisitions.</summary>
        public int Initializations;
        /// <summary>Counts SDL subsystem reference releases.</summary>
        public int Shutdowns;
        /// <summary>Counts pumps to prove that background input remains disabled by default.</summary>
        public int Pumps;
        /// <summary>Controls the simulated connection.</summary>
        public bool Connected = true;
        /// <summary>Forces the next open to fail.</summary>
        public bool FailOpen;
        /// <summary>Controls the raw button values in SDL order.</summary>
        public uint Buttons;
        /// <summary>Stores the six SDL axes without quantization.</summary>
        public readonly short[] Axes = new short[6];
        /// <summary>Controls focus for the synthetic window.</summary>
        public bool IsForegroundActive { get; set; } = true;
        /// <summary>Receives the caller's background policy.</summary>
        public bool ReceiveInputInBackground { get; set; }
        /// <summary>Supplies a keyboard and mouse sample to be preserved by the adapter.</summary>
        public InputFrameState CaptureFrame() {
            return new InputFrameState { Keyboard = new KeyboardState(Keys.E), Mouse = new MouseState(13, 7, 0, 0, 0, 0, 0, 0) };
        }
        /// <summary>Simulates an independent subsystem reference.</summary>
        public void Initialize() { Initializations++; }
        /// <summary>Counts the matching reference release.</summary>
        public void Shutdown() { Shutdowns++; }
        /// <summary>Counts a single explicit input poll.</summary>
        public void Pump() { Pumps++; }
        /// <summary>Returns the active controller handle or zero when disconnected.</summary>
        public IntPtr OpenFirst() {
            if (FailOpen) { throw new IOException("Controller failed to open."); }
            return Connected ? new IntPtr(++Opens) : IntPtr.Zero;
        }
        /// <summary>Returns the current connection flag.</summary>
        public bool Attached(IntPtr controller) { return Connected; }
        /// <summary>Releases a nonzero handle.</summary>
        public void Close(IntPtr controller) { Assert.NotEqual(IntPtr.Zero, controller); Closes++; }
        /// <summary>Reports a requested SDL button.</summary>
        public bool Button(IntPtr controller, int index) { return (Buttons & (1u << index)) != 0; }
        /// <summary>Reports the requested axis value verbatim.</summary>
        public short Axis(IntPtr controller, int index) { return Axes[index]; }
    }
}
