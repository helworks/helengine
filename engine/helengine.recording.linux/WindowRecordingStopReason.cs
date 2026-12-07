namespace helengine.recording.linux;

/// <summary>Observable normal stops and explicit failures; valid shortened output can accompany failure. Mirrors the Windows recorder's categories.</summary>
public enum WindowRecordingStopReason {
    /// <summary>All requested 60 FPS output slots completed.</summary>
    DurationReached,
    /// <summary>The host requested a graceful stop.</summary>
    StopRequested,
    /// <summary>The explicit source window was destroyed after at least one accepted frame.</summary>
    WindowClosed,
    /// <summary>No output frame was accepted before stop, closure or the initial ten-second wait.</summary>
    NoFrames,
    /// <summary>The source changed dimensions or visual, so only the accepted prefix may be finalized.</summary>
    Resized,
    /// <summary>Output lag exceeded 250 ms (encoder input blocked or the host could not keep the timeline).</summary>
    EncoderTooSlow,
    /// <summary>Capture setup failed, a capture failed for a reason other than closure/resize/unmap, or the window's _NET_WM_PID changed.</summary>
    CaptureFailed,
    /// <summary>Encoder selection, startup, frame submission or finalization failed.</summary>
    EncoderFailed,
    /// <summary>The completed work file could not be published or cleaned up.</summary>
    PublicationFailed
}
