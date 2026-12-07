namespace helengine.recording.linux.tests;

/// <summary>Scripted window: each capture call asks <see cref="Content"/> for pixels (null means the read fails) and may cost simulated time.</summary>
sealed class RecordingTestSource : IRecordingSource {
    /// <summary>Clock advanced by each capture's simulated cost.</summary>
    readonly RecordingTestClock Clock;
    /// <summary>Creates a scripted 2x2 source on the given clock.</summary>
    internal RecordingTestSource(RecordingTestClock clock) { Clock = clock; }
    /// <summary>Returns the frame value for a zero-based capture call, or null to make that capture fail.</summary>
    internal Func<int, byte?> Content = call => (byte)call;
    /// <summary>Returns the simulated readback cost in ticks for a capture call.</summary>
    internal Func<int, long> Cost = call => 100;
    /// <summary>State reported after a failed capture.</summary>
    internal LinuxWindowState FailureState = LinuxWindowState.Destroyed;
    /// <summary>Invoked after each capture call with its number, e.g. to request a stop.</summary>
    internal Action<int> AfterCapture = call => { };
    /// <summary>Number of capture calls so far, including failed ones.</summary>
    internal int Calls;
    /// <summary>Whether the recorder released the source.</summary>
    internal bool Disposed;
    /// <summary>Source width.</summary>
    public int Width { get; init; } = 2;
    /// <summary>Source height.</summary>
    public int Height { get; init; } = 2;
    /// <summary>Returns a uniform frame filled with the scripted value or throws like a failed X11 read.</summary>
    public byte[] Capture(long slotIndex) {
        int call = Calls++;
        Clock.Counter += Cost(call);
        byte? value = Content(call);
        AfterCapture(call);
        if (!value.HasValue) { throw new InvalidOperationException("Scripted capture failure."); }
        var pixels = new byte[Width * Height * 4]; Array.Fill(pixels, value.Value); return pixels;
    }
    /// <summary>Reports the scripted failure classification.</summary>
    public LinuxWindowState QueryState() => FailureState;
    /// <summary>Records release.</summary>
    public void Dispose() => Disposed = true;
}
