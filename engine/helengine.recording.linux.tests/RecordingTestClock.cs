namespace helengine.recording.linux.tests;

/// <summary>Deterministic clock where one output slot is exactly 1000 ticks; waits jump forward instead of sleeping.</summary>
sealed class RecordingTestClock : IRecordingClock {
    /// <summary>Ticks per output slot at 60 FPS.</summary>
    internal const long SlotTicks = 1000;
    /// <summary>Current counter value.</summary>
    internal long Counter = 5000;
    /// <summary>60 slots of 1000 ticks per second.</summary>
    public long CounterFrequency => 60 * SlotTicks;
    /// <summary>Returns the simulated counter.</summary>
    public long GetCounter() => Counter;
    /// <summary>Advances to the deadline unless already past it, honoring cancellation like the real clock.</summary>
    public Task WaitUntilAsync(long deadline, CancellationToken stopToken) {
        stopToken.ThrowIfCancellationRequested();
        if (deadline > Counter) { Counter = deadline; }
        return Task.CompletedTask;
    }
}
