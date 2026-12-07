namespace helengine.recording.linux.tests;

/// <summary>Wires a recorder to fakes and exposes them for assertions.</summary>
sealed class RecordingTestHarness {
    /// <summary>Deterministic clock.</summary>
    internal readonly RecordingTestClock Clock = new();
    /// <summary>Scripted window.</summary>
    internal readonly RecordingTestSource Source;
    /// <summary>Scripted encoder selection.</summary>
    internal readonly RecordingTestSelector Selector = new();
    /// <summary>Recording encoder fake.</summary>
    internal readonly RecordingTestEncoder Encoder = new();
    /// <summary>In-memory filesystem.</summary>
    internal readonly RecordingTestFileSystem Files = new();
    /// <summary>Number of times the recorder opened the source.</summary>
    internal int SourceOpens;
    /// <summary>Number of times the recorder started an encoder.</summary>
    internal int EncoderStarts;
    /// <summary>Creates a harness with a 2x2 scripted source.</summary>
    internal RecordingTestHarness() : this(2, 2) { }
    /// <summary>Creates a harness with a scripted source of the given size.</summary>
    internal RecordingTestHarness(int width, int height) { Source = new RecordingTestSource(Clock) { Width = width, Height = height }; }
    /// <summary>Default options for a one-second recording to /videos/out.mp4.</summary>
    internal static WindowRecordingOptions Options(TimeSpan? duration) => new() { WindowId = 0x400001, ProcessId = 1234, DisplayName = ":97", OutputPath = "/videos/out.mp4", Duration = duration };
    /// <summary>Records with the fakes.</summary>
    internal Task<WindowRecordingResult> RecordAsync(WindowRecordingOptions options, CancellationToken token = default) {
        var recorder = new WindowRecorder(_ => { SourceOpens++; return Source; }, Selector, settings => { EncoderStarts++; Encoder.Settings = settings; return Encoder; }, Clock, new RecordingOutputPublisher(Files));
        return recorder.RecordAsync(options, token);
    }
}
