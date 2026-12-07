using System.Diagnostics;
namespace helengine.recording.linux;

/// <summary>Owns exactly one child started with an explicit argument list (no shell), drains its output with bounded retention, and kills and reaps it on demand.</summary>
sealed class OwnedChildProcess : IDisposable {
    /// <summary>Bound on each cleanup wait so a stuck child is reported instead of hanging the caller.</summary>
    static readonly TimeSpan ReapTimeout = TimeSpan.FromSeconds(5);
    /// <summary>The started child, never a discovered process.</summary>
    readonly Process Child;
    /// <summary>Stops output drains when an inherited pipe outlives the direct child.</summary>
    readonly CancellationTokenSource DrainStop = new();
    /// <summary>Bounded stderr suffix.</summary>
    readonly BoundedProcessDiagnostics ErrorText = new();
    /// <summary>Bounded stdout suffix.</summary>
    readonly BoundedProcessDiagnostics OutputText = new();
    /// <summary>Background stderr/stdout drains.</summary>
    readonly Task Drains;
    /// <summary>Starts the executable with redirected streams; stdin is redirected only when the caller writes to it.</summary>
    internal OwnedChildProcess(string executable, IReadOnlyList<string> arguments, bool redirectInput) {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = redirectInput, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
        Child = Process.Start(start) ?? throw new IOException("Unable to start " + executable + ".");
        Drains = Task.WhenAll(ErrorText.DrainAsync(Child.StandardError, DrainStop.Token), OutputText.DrainAsync(Child.StandardOutput, DrainStop.Token));
    }
    /// <summary>Child stdin for raw frames.</summary>
    internal Stream Input => Child.StandardInput.BaseStream;
    /// <summary>Exit code after the child has exited.</summary>
    internal int ExitCode => Child.ExitCode;
    /// <summary>Whether the child has exited.</summary>
    internal bool HasExited => Child.HasExited;
    /// <summary>Operating-system process identifier, for diagnostics and lifecycle tests.</summary>
    internal int ProcessId => Child.Id;
    /// <summary>Bounded stderr suffix.</summary>
    internal string Errors => ErrorText.ToString();
    /// <summary>Bounded stdout suffix.</summary>
    internal string Output => OutputText.ToString();
    /// <summary>Closes stdin so the child sees end of input.</summary>
    internal void CloseInput() => Child.StandardInput.Close();
    /// <summary>Waits for exit and for both drains, killing the child when the liveness deadline expires.</summary>
    internal async Task WaitForExitAsync(TimeSpan deadline) {
        using var timeout = new CancellationTokenSource(deadline);
        try {
            await Child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            await Drains.WaitAsync(timeout.Token).ConfigureAwait(false);
        } catch (OperationCanceledException) when (timeout.IsCancellationRequested) {
            Kill();
            throw new TimeoutException("FFmpeg child did not finish within " + deadline.TotalSeconds + " s and was terminated: " + Errors);
        }
    }
    /// <summary>Terminates the owned process tree, tolerating its normal exit race.</summary>
    internal void Kill() { try { if (!Child.HasExited) { Child.Kill(true); } } catch (InvalidOperationException) { } }
    /// <summary>Kills a still-running child, reaps it within a bounded wait and releases handles; a child that cannot be reaped is reported.</summary>
    public void Dispose() {
        try {
            Kill();
            if (!Child.WaitForExit(ReapTimeout)) { throw new IOException("FFmpeg child " + Child.Id + " did not terminate."); }
            DrainStop.CancelAfter(ReapTimeout);
            try { Drains.Wait(ReapTimeout); } catch (AggregateException) { }
        } finally { Child.Dispose(); DrainStop.Dispose(); }
    }
}
