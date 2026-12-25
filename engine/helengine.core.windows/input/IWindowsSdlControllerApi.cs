namespace helengine {
    /// <summary>Defines the SDL calls required by one foreground controller, replaceable in device-free tests.</summary>
    interface IWindowsSdlControllerApi {
        /// <summary>Acquires the game controller subsystem.</summary>
        void Initialize();
        /// <summary>Releases the subsystem acquired by this instance.</summary>
        void Shutdown();
        /// <summary>Refreshes connection and controller state on the window thread.</summary>
        void Pump();
        /// <summary>Opens the first supported device or returns zero when no controller is available.</summary>
        IntPtr OpenFirst();
        /// <summary>Tests whether the current handle still has a physical device.</summary>
        bool Attached(IntPtr controller);
        /// <summary>Closes a borrowed subsystem's individual controller handle.</summary>
        void Close(IntPtr controller);
        /// <summary>Reads a button by SDL index.</summary>
        bool Button(IntPtr controller, int index);
        /// <summary>Reads the signed, unfiltered value of an SDL axis.</summary>
        short Axis(IntPtr controller, int index);
    }
}
