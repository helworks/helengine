namespace helengine.core.tests.input {
    /// <summary>Supplies a new raw frame during capture so the input system can retain its own previous state.</summary>
    sealed class ActionFrameBackend : IInputBackend {
        /// <summary>Receives the host policy without reading live devices.</summary>
        public bool ReceiveInputInBackground { get; set; }
        /// <summary>Data to supply to the next frame capture.</summary>
        public InputFrameState Next { get; set; }
        /// <summary>Returns the frame chosen by the test without mutating the input system's caches.</summary>
        public InputFrameState CaptureFrame() {
            return Next;
        }
    }
}
