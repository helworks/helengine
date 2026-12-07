namespace helengine.recording.linux;

/// <summary>Records an explicit X11 window as HEVC at constant 60 FPS on a background worker (XComposite CPU readback piped into FFmpeg).</summary>
public sealed class WindowRecorder {
    /// <summary>Opens the explicit window.</summary>
    readonly Func<WindowRecordingOptions, IRecordingSource> SourceFactory;
    /// <summary>Selects hevc_nvenc or libx265 by opening a real session.</summary>
    readonly IRecordingEncoderSelector Selector;
    /// <summary>Starts the FFmpeg encoder child.</summary>
    readonly Func<RecordingEncoderSettings, IRecordingEncoder> EncoderFactory;
    /// <summary>Stateless monotonic clock shared by independent workers.</summary>
    readonly IRecordingClock Clock;
    /// <summary>Publishes only finalized work files.</summary>
    readonly RecordingOutputPublisher Publisher;
    /// <summary>Creates the native X11/FFmpeg recording pipeline.</summary>
    public WindowRecorder() : this(options => new WindowCaptureSource(options), new FfmpegEncoderSelector(), settings => new FfmpegRecordingEncoder(settings), new RecordingClock(), new RecordingOutputPublisher(new RecordingFileSystem())) { }
    /// <summary>Supplies external boundaries for deterministic lifecycle and storage tests.</summary>
    internal WindowRecorder(Func<WindowRecordingOptions, IRecordingSource> sourceFactory, IRecordingEncoderSelector selector, Func<RecordingEncoderSettings, IRecordingEncoder> encoderFactory, IRecordingClock clock, RecordingOutputPublisher publisher) {
        SourceFactory = sourceFactory; Selector = selector; EncoderFactory = encoderFactory; Clock = clock; Publisher = publisher;
    }
    /// <summary>Validates arguments synchronously, then records on a background task; cancellation requests a graceful stop that still finalizes and publishes the file.</summary>
    public Task<WindowRecordingResult> RecordAsync(WindowRecordingOptions options, CancellationToken stopToken = default) {
        ArgumentNullException.ThrowIfNull(options); options.Validate();
        var worker = new WindowRecordingWorker(options, SourceFactory, Selector, EncoderFactory, Clock, Publisher);
        return Task.Run(() => worker.RunAsync(stopToken), CancellationToken.None);
    }
}
