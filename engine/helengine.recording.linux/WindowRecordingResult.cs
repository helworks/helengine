namespace helengine.recording.linux;

/// <summary>Reports actual recording behavior, including failures which produced a valid shortened clip. Field meanings match the Windows recorder where they exist.</summary>
public sealed class WindowRecordingResult {
    /// <summary>Whether this session completed and owns the reported destination.</summary>
    public bool HasOutput { get; internal set; }
    /// <summary>Completed destination, null when no valid output was published.</summary>
    public string OutputPath { get; internal set; }
    /// <summary>Normal stop or precise failure category.</summary>
    public WindowRecordingStopReason StopReason { get; internal set; } = WindowRecordingStopReason.NoFrames;
    /// <summary>True only for normal termination with a completed output file.</summary>
    public bool Succeeded => HasOutput && StopReason is WindowRecordingStopReason.DurationReached or WindowRecordingStopReason.StopRequested or WindowRecordingStopReason.WindowClosed;
    /// <summary>Child exit code or exception HResult for the primary failure, otherwise zero.</summary>
    public int ErrorCode { get; internal set; }
    /// <summary>Primary failure, never replaced by a teardown error.</summary>
    public string ErrorMessage { get; internal set; }
    /// <summary>Secondary teardown errors, bounded by the number of owned components.</summary>
    public List<string> CleanupErrors { get; } = new();
    /// <summary>Duration requested by the caller, excluding preparation.</summary>
    public TimeSpan? RequestedDuration { get; internal set; }
    /// <summary>Measured time between recording origin and stop, excluding drain/publication.</summary>
    public TimeSpan RecordingDuration { get; internal set; }
    /// <summary>Exact encoded slot count represented to 100 ns precision.</summary>
    public TimeSpan EncodedDuration => TimeSpan.FromTicks(checked((long)((Int128)EncodedFrames * TimeSpan.TicksPerSecond / 60)));
    /// <summary>Explicit X11 display the window was read from.</summary>
    public string DisplayName { get; internal set; }
    /// <summary>Recorded X11 window identifier.</summary>
    public ulong WindowId { get; internal set; }
    /// <summary>Process identifier the window was required to declare.</summary>
    public int ProcessId { get; internal set; }
    /// <summary>Original content width.</summary>
    public int SourceWidth { get; internal set; }
    /// <summary>Original content height.</summary>
    public int SourceHeight { get; internal set; }
    /// <summary>Even encoded width including at most one black padding column.</summary>
    public int OutputWidth { get; internal set; }
    /// <summary>Even encoded height including at most one black padding row.</summary>
    public int OutputHeight { get; internal set; }
    /// <summary>Encoded video codec.</summary>
    public string Codec => "hevc";
    /// <summary>Encoder that actually produced the stream: hevc_nvenc or libx265; null when none was selected.</summary>
    public string Encoder { get; internal set; }
    /// <summary>NVIDIA adapter name when hevc_nvenc encoded the stream, otherwise null.</summary>
    public string AdapterName { get; internal set; }
    /// <summary>Why NVENC was not used under Automatic selection (bounded FFmpeg diagnostic), otherwise null.</summary>
    public string EncoderFallbackReason { get; internal set; }
    /// <summary>Constant output frame-rate numerator.</summary>
    public int FpsNumerator => 60;
    /// <summary>Constant output frame-rate denominator.</summary>
    public int FpsDenominator => 1;
    /// <summary>Configured target bit rate.</summary>
    public long Bitrate { get; internal set; }
    /// <summary>Configured maximum bit rate.</summary>
    public long MaxBitrate { get; internal set; }
    /// <summary>Output images accepted by the encoder.</summary>
    public long EncodedFrames { get; internal set; }
    /// <summary>Output slots reusing the previous output content: UnchangedFrames + LateFrames + UnavailableFrames.</summary>
    public long RepeatedFrames { get; internal set; }
    /// <summary>Always zero on Linux: exactly one capture is taken per output slot, so no observation is ever superseded before display.</summary>
    public long ResampledSourceDiscards { get; internal set; }
    /// <summary>Preparation observations replaced by a fresh capture at the recording origin (the opening capture used to validate the window).</summary>
    public long PreparationDiscardedFrames { get; internal set; }
    /// <summary>Successful window readbacks during the slot loop.</summary>
    public long CapturedFrames { get; internal set; }
    /// <summary>Slots whose fresh capture was byte-identical to the previously presented content (static source).</summary>
    public long UnchangedFrames { get; internal set; }
    /// <summary>Slots that reused the previous content without capturing because the loop was already past the next slot's deadline.</summary>
    public long LateFrames { get; internal set; }
    /// <summary>Slots that reused the previous content because the window was unmapped (minimized/hidden) at that moment.</summary>
    public long UnavailableFrames { get; internal set; }
    /// <summary>Longest single window readback, including XComposite transfer and RGBA conversion.</summary>
    public TimeSpan MaxCaptureTime { get; internal set; }
    /// <summary>Mean window readback time over CapturedFrames.</summary>
    public TimeSpan AverageCaptureTime { get; internal set; }
    /// <summary>Maximum measured output lateness, distinct from repeated static content.</summary>
    public TimeSpan MaxLag { get; internal set; }
}
