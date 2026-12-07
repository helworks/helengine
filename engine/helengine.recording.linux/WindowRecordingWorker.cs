namespace helengine.recording.linux;

/// <summary>Owns one recording lifecycle: preparation, the 60 FPS slot loop, finalization, publication and cleanup.</summary>
sealed class WindowRecordingWorker {
    /// <summary>Longest wait for a first readable frame (window unmapped at start) before reporting NoFrames.</summary>
    static readonly TimeSpan FirstFrameTimeout = TimeSpan.FromSeconds(10);
    /// <summary>Output lag above which the recording stops with EncoderTooSlow, as on Windows.</summary>
    static readonly TimeSpan LagLimit = TimeSpan.FromMilliseconds(250);
    /// <summary>Immutable caller configuration.</summary>
    readonly WindowRecordingOptions Options;
    /// <summary>Opens the explicit window.</summary>
    readonly Func<WindowRecordingOptions, IRecordingSource> SourceFactory;
    /// <summary>Chooses hevc_nvenc or libx265.</summary>
    readonly IRecordingEncoderSelector Selector;
    /// <summary>Starts the encoder child for the chosen settings.</summary>
    readonly Func<RecordingEncoderSettings, IRecordingEncoder> EncoderFactory;
    /// <summary>Monotonic host timing and waits.</summary>
    readonly IRecordingClock Clock;
    /// <summary>Exclusive work file and output ownership.</summary>
    readonly RecordingOutputPublisher Publisher;
    /// <summary>Absolute caller destination, never treated as an owned work file.</summary>
    readonly string OutputPath;
    /// <summary>Result accumulating observed counters and primary/secondary diagnostics.</summary>
    readonly WindowRecordingResult Result;
    /// <summary>Open window capture.</summary>
    IRecordingSource Source;
    /// <summary>Running encoder child.</summary>
    IRecordingEncoder Encoder;
    /// <summary>Rational output timeline, absent until preparation completed.</summary>
    CfrTimeline Timeline;
    /// <summary>Monotonic counter at the recording origin.</summary>
    long Origin;
    /// <summary>Session-created work file.</summary>
    string WorkPath;
    /// <summary>Content most recently presented (or, before slot 0, the preparation capture).</summary>
    byte[] LastContent;
    /// <summary>Whether LastContent has already been submitted to the encoder.</summary>
    bool LastPresented;
    /// <summary>Sum of readback durations in counter ticks, for the average.</summary>
    long TotalCaptureCounter;
    /// <summary>Failure attribution for the current external operation.</summary>
    WindowRecordingStopReason Stage = WindowRecordingStopReason.CaptureFailed;
    /// <summary>Creates an isolated state owner for each recording call.</summary>
    internal WindowRecordingWorker(WindowRecordingOptions options, Func<WindowRecordingOptions, IRecordingSource> sourceFactory, IRecordingEncoderSelector selector, Func<RecordingEncoderSettings, IRecordingEncoder> encoderFactory, IRecordingClock clock, RecordingOutputPublisher publisher) {
        Options = options; SourceFactory = sourceFactory; Selector = selector; EncoderFactory = encoderFactory; Clock = clock; Publisher = publisher;
        OutputPath = Path.GetFullPath(options.OutputPath);
        Result = new() { RequestedDuration = options.Duration, Bitrate = options.Bitrate, MaxBitrate = options.MaxBitrate, DisplayName = options.DisplayName, WindowId = options.WindowId, ProcessId = options.ProcessId };
    }
    /// <summary>Runs the session and always closes every resource before returning its report.</summary>
    internal async Task<WindowRecordingResult> RunAsync(CancellationToken stopToken) {
        try {
            Stage = WindowRecordingStopReason.PublicationFailed;
            if (Publisher.Exists(OutputPath)) { throw new IOException("The output destination already exists: " + OutputPath); }
            string outputParent = Path.GetDirectoryName(OutputPath);
            if (!Publisher.DirectoryExists(outputParent)) { throw new DirectoryNotFoundException("The output parent directory must already exist: " + outputParent); }
            stopToken.ThrowIfCancellationRequested();
            Stage = WindowRecordingStopReason.CaptureFailed;
            Source = SourceFactory(Options);
            Result.SourceWidth = Source.Width; Result.SourceHeight = Source.Height; Result.OutputWidth = (Source.Width + 1) & ~1; Result.OutputHeight = (Source.Height + 1) & ~1;
            LastContent = await FirstFrameAsync(stopToken).ConfigureAwait(false);
            if (LastContent != null) {
                Stage = WindowRecordingStopReason.EncoderFailed;
                var selection = await Selector.SelectAsync(Options, Source.Width, Source.Height, stopToken).ConfigureAwait(false);
                Result.Encoder = selection.EncoderName; Result.AdapterName = selection.AdapterName; Result.EncoderFallbackReason = selection.FallbackReason;
                Stage = WindowRecordingStopReason.PublicationFailed; WorkPath = Publisher.CreateWorkFile(OutputPath);
                Stage = WindowRecordingStopReason.EncoderFailed;
                Encoder = EncoderFactory(new RecordingEncoderSettings { FfmpegPath = Options.FfmpegPath, FfprobePath = Options.FfprobePath, EncoderName = selection.EncoderName, SourceWidth = Source.Width, SourceHeight = Source.Height, Bitrate = Options.Bitrate, MaxBitrate = Options.MaxBitrate, WorkPath = WorkPath });
                stopToken.ThrowIfCancellationRequested();
                Origin = Clock.GetCounter(); Timeline = new(Origin, Clock.CounterFrequency, Options.Duration);
                await RecordSlotsAsync(stopToken).ConfigureAwait(false);
            }
        } catch (OperationCanceledException) when (stopToken.IsCancellationRequested) { SetStop(WindowRecordingStopReason.StopRequested); }
        catch (Exception error) { SetFailure(Stage, error.Message, error.HResult); }
        if (Timeline != null) {
            Result.RecordingDuration = Timeline.ToTimeSpan(Clock.GetCounter() - Origin);
            if (Result.CapturedFrames > 0) { Result.AverageCaptureTime = Timeline.ToTimeSpan(TotalCaptureCounter / Result.CapturedFrames); }
        }
        if (Result.EncodedFrames > 0 && Result.StopReason is WindowRecordingStopReason.DurationReached or WindowRecordingStopReason.StopRequested or WindowRecordingStopReason.WindowClosed or WindowRecordingStopReason.Resized or WindowRecordingStopReason.EncoderTooSlow) {
            try {
                Stage = WindowRecordingStopReason.EncoderFailed; await Encoder.CompleteAsync().ConfigureAwait(false);
                Stage = WindowRecordingStopReason.PublicationFailed; Publisher.Publish(WorkPath, OutputPath); Result.HasOutput = true; Result.OutputPath = OutputPath; WorkPath = null;
            } catch (Exception error) { SetFailure(Stage, error.Message, error.HResult); }
        }
        Release(Encoder, "encoder"); Release(Source, "capture");
        if (WorkPath != null) { try { Publisher.DeleteWorkFile(WorkPath); } catch (Exception error) { CleanupFailure("work file", error); } }
        return Result;
    }
    /// <summary>Reads the window once before the origin to validate it; waits up to ten seconds while it is unmapped and returns null (NoFrames) if it never becomes readable.</summary>
    async Task<byte[]> FirstFrameAsync(CancellationToken stopToken) {
        long deadline = checked(Clock.GetCounter() + (long)(FirstFrameTimeout.TotalSeconds * Clock.CounterFrequency));
        for (;;) {
            stopToken.ThrowIfCancellationRequested();
            try { return Source.Capture(0); }
            catch (Exception error) when (error is not OperationCanceledException) {
                var state = Source.QueryState();
                if (state == LinuxWindowState.Destroyed) { SetFailure(WindowRecordingStopReason.NoFrames, "The source window closed before any output frame."); return null; }
                if (state != LinuxWindowState.Unmapped) { throw; }
            }
            long now = Clock.GetCounter();
            if (now >= deadline) { SetFailure(WindowRecordingStopReason.NoFrames, "The source window did not become viewable within ten seconds."); return null; }
            await Clock.WaitUntilAsync(Math.Min(deadline, checked(now + Clock.CounterFrequency / 60)), stopToken).ConfigureAwait(false);
        }
    }
    /// <summary>Emits exactly one frame per 60 FPS slot: a fresh capture when on time, otherwise the previous content, counting every repetition by cause.</summary>
    async Task RecordSlotsAsync(CancellationToken stopToken) {
        for (long index = 0; ; index++) {
            stopToken.ThrowIfCancellationRequested(); Stage = WindowRecordingStopReason.CaptureFailed;
            await Clock.WaitUntilAsync(Timeline.GetDeadlineCounter(index), stopToken).ConfigureAwait(false);
            if (Timeline.FrameLimit.HasValue && index >= Timeline.FrameLimit.Value) { SetStop(WindowRecordingStopReason.DurationReached); return; }
            if (CheckLag(index)) { return; }
            byte[] content;
            if (LastPresented && Clock.GetCounter() >= Timeline.GetDeadlineCounter(index + 1)) {
                // Already past the next slot: keep the timeline instead of drifting, and say so.
                content = LastContent; Result.LateFrames++;
            } else {
                long before = Clock.GetCounter();
                byte[] captured;
                try { captured = Source.Capture(index); }
                catch (Exception error) when (error is not OperationCanceledException) {
                    var state = Source.QueryState();
                    if (state == LinuxWindowState.Destroyed) { SetStop(WindowRecordingStopReason.WindowClosed); return; }
                    if (state == LinuxWindowState.Resized) { SetFailure(WindowRecordingStopReason.Resized, "Window dimensions or visual changed during recording."); return; }
                    if (state == LinuxWindowState.IdentityChanged) { SetFailure(WindowRecordingStopReason.CaptureFailed, "The window's _NET_WM_PID no longer matches process " + Options.ProcessId + "."); return; }
                    if (state != LinuxWindowState.Unmapped) { throw; }
                    captured = null;
                }
                if (captured == null) {
                    content = LastContent; if (LastPresented) { Result.UnavailableFrames++; }
                } else {
                    long elapsed = Clock.GetCounter() - before; TotalCaptureCounter += elapsed; Result.CapturedFrames++;
                    var captureTime = Timeline.ToTimeSpan(elapsed); if (captureTime > Result.MaxCaptureTime) { Result.MaxCaptureTime = captureTime; }
                    if (!LastPresented) { Result.PreparationDiscardedFrames++; }
                    else if (captured.AsSpan().SequenceEqual(LastContent)) { Result.UnchangedFrames++; }
                    content = captured;
                }
            }
            Stage = WindowRecordingStopReason.EncoderFailed;
            await Encoder.SubmitAsync(content, index).ConfigureAwait(false);
            LastContent = content; LastPresented = true; Result.EncodedFrames++;
            Result.RepeatedFrames = Result.UnchangedFrames + Result.LateFrames + Result.UnavailableFrames;
            if (CheckLag(index)) { return; }
        }
    }
    /// <summary>Measures real output lag before and after submission, independently of static content.</summary>
    bool CheckLag(long index) {
        var lag = Timeline.GetLag(Clock.GetCounter(), index); if (lag > Result.MaxLag) { Result.MaxLag = lag; }
        if (lag <= LagLimit) { return false; }
        SetFailure(WindowRecordingStopReason.EncoderTooSlow, "Output lag exceeded 250 ms."); return true;
    }
    /// <summary>Normalizes stops before any accepted output frame into an explicit NoFrames failure.</summary>
    void SetStop(WindowRecordingStopReason reason) {
        if (Result.EncodedFrames == 0) { SetFailure(WindowRecordingStopReason.NoFrames, "Recording stopped before any output frame was accepted."); }
        else { Result.StopReason = reason; }
    }
    /// <summary>Stores a primary operation diagnostic without converting a failure into success.</summary>
    void SetFailure(WindowRecordingStopReason reason, string message, int code = -1) { Result.StopReason = reason; Result.ErrorCode = code; Result.ErrorMessage = message; }
    /// <summary>Releases one owned component and records any secondary failure.</summary>
    void Release(IDisposable component, string name) { try { component?.Dispose(); } catch (Exception error) { CleanupFailure(name, error); } }
    /// <summary>Keeps original errors while exposing teardown problems instead of silently hiding them.</summary>
    void CleanupFailure(string name, Exception error) {
        Result.CleanupErrors.Add(name + ": " + error.Message);
        if (Result.ErrorCode == 0 && Result.ErrorMessage == null) { SetFailure(WindowRecordingStopReason.CaptureFailed, name + ": " + error.Message, error.HResult); }
    }
}
