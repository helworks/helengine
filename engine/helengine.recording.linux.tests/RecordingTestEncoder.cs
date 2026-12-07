namespace helengine.recording.linux.tests;

/// <summary>Records submitted frames (their first byte) and can fail on a chosen index or at completion.</summary>
sealed class RecordingTestEncoder : IRecordingEncoder {
    /// <summary>Settings the recorder passed to the factory.</summary>
    internal RecordingEncoderSettings Settings;
    /// <summary>First byte of every submitted frame, in order.</summary>
    internal readonly List<byte> Frames = new();
    /// <summary>Submission index that throws, or -1.</summary>
    internal long FailAt = -1;
    /// <summary>Whether completion throws.</summary>
    internal bool FailCompletion;
    /// <summary>Whether completion succeeded.</summary>
    internal bool Completed;
    /// <summary>Whether the recorder released the encoder.</summary>
    internal bool Disposed;
    /// <summary>Checks consecutive indices and records the frame.</summary>
    public Task SubmitAsync(ReadOnlyMemory<byte> rgba, long index) {
        if (index != Frames.Count) { throw new InvalidOperationException("Non-consecutive index."); }
        if (index == FailAt) { throw new IOException("Scripted encoder failure."); }
        Frames.Add(rgba.Span[0]); return Task.CompletedTask;
    }
    /// <summary>Completes or fails as scripted.</summary>
    public Task CompleteAsync() {
        if (FailCompletion) { throw new IOException("Scripted finalization failure."); }
        Completed = true; return Task.CompletedTask;
    }
    /// <summary>Records release.</summary>
    public void Dispose() => Disposed = true;
}
