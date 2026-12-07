using System.Diagnostics;
namespace helengine.recording.linux;

/// <summary>Uses the host monotonic Stopwatch (CLOCK_MONOTONIC) with coarse asynchronous waits and a bounded final spin.</summary>
sealed class RecordingClock : IRecordingClock {
    /// <summary>Stopwatch frequency.</summary>
    public long CounterFrequency => Stopwatch.Frequency;
    /// <summary>Current monotonic counter, unaffected by wall-clock adjustments.</summary>
    public long GetCounter() => Stopwatch.GetTimestamp();
    /// <summary>Waits close to the deadline without rounding each frame period into a cumulative delay.</summary>
    public async Task WaitUntilAsync(long deadline, CancellationToken stopToken) {
        for (;;) {
            stopToken.ThrowIfCancellationRequested(); long remaining = deadline - GetCounter();
            if (remaining <= 0) { return; }
            double milliseconds = (double)remaining * 1000 / CounterFrequency;
            if (milliseconds > 2) { await Task.Delay(TimeSpan.FromMilliseconds(milliseconds - 1), stopToken).ConfigureAwait(false); }
            else { Thread.SpinWait(100); Thread.Yield(); }
        }
    }
}
