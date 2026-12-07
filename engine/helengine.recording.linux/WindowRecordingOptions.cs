namespace helengine.recording.linux;

/// <summary>Chooses one explicit X11 window, display and output path for fixed 60 FPS HEVC recording.</summary>
public sealed class WindowRecordingOptions {
    /// <summary>Existing X11 client window identifier selected by the host, never inferred by title.</summary>
    public ulong WindowId { get; init; }
    /// <summary>Process identifier the window must declare through _NET_WM_PID for the whole recording.</summary>
    public int ProcessId { get; init; }
    /// <summary>Explicit X11 display name such as ":97"; XAUTHORITY is taken from the process environment.</summary>
    public string DisplayName { get; init; }
    /// <summary>Final MP4 destination which must not already exist; its directory must exist.</summary>
    public string OutputPath { get; init; }
    /// <summary>Positive requested duration, or null to record until stop or window closure.</summary>
    public TimeSpan? Duration { get; init; }
    /// <summary>VBR target in bits per second.</summary>
    public long Bitrate { get; init; } = 40_000_000;
    /// <summary>VBR ceiling in bits per second.</summary>
    public long MaxBitrate { get; init; } = 60_000_000;
    /// <summary>Encoder selection policy; Automatic prefers NVENC and falls back to libx265.</summary>
    public WindowRecordingEncoderPreference Encoder { get; init; } = WindowRecordingEncoderPreference.Automatic;
    /// <summary>Trusted absolute FFmpeg executable; nothing is downloaded or searched for.</summary>
    public string FfmpegPath { get; init; } = "/usr/bin/ffmpeg";
    /// <summary>Trusted absolute FFprobe executable used to verify the finalized stream.</summary>
    public string FfprobePath { get; init; } = "/usr/bin/ffprobe";
    /// <summary>Rejects malformed arguments before creating any capture, process or file.</summary>
    internal void Validate() {
        if(WindowId==0 || WindowId>uint.MaxValue) { throw new ArgumentException("An explicit nonzero X11 window identifier is required.",nameof(WindowId)); }
        if(ProcessId<=0) { throw new ArgumentException("The window's expected process identifier is required.",nameof(ProcessId)); }
        if(string.IsNullOrWhiteSpace(DisplayName)) { throw new ArgumentException("An explicit X11 display name is required.",nameof(DisplayName)); }
        if(string.IsNullOrWhiteSpace(OutputPath)) { throw new ArgumentException("An MP4 destination is required.",nameof(OutputPath)); }
        _ = Path.GetFullPath(OutputPath);
        if(!string.Equals(Path.GetExtension(OutputPath),".mp4",StringComparison.OrdinalIgnoreCase)) { throw new ArgumentException("The destination must use the .mp4 extension.",nameof(OutputPath)); }
        if(Duration.HasValue && Duration<=TimeSpan.Zero) { throw new ArgumentOutOfRangeException(nameof(Duration)); }
        if(Bitrate<=0 || MaxBitrate<Bitrate) { throw new ArgumentOutOfRangeException(nameof(Bitrate),"Positive bitrates with max >= target are required."); }
        if(string.IsNullOrWhiteSpace(FfmpegPath) || !Path.IsPathFullyQualified(FfmpegPath)) { throw new ArgumentException("An absolute FFmpeg path is required.",nameof(FfmpegPath)); }
        if(string.IsNullOrWhiteSpace(FfprobePath) || !Path.IsPathFullyQualified(FfprobePath)) { throw new ArgumentException("An absolute FFprobe path is required.",nameof(FfprobePath)); }
    }
}
