namespace helengine.recording.linux.tests;

/// <summary>Verifies pacing, repeat accounting, stop semantics and publication with deterministic fakes.</summary>
public sealed class WindowRecorderTests {
    /// <summary>A static window still yields exactly ceil(D*60) frames; every slot after the first is an unchanged repeat.</summary>
    [Fact] public async Task StaticContentIsRepeatedAndCounted() {
        var harness = new RecordingTestHarness(); harness.Source.Content = call => 7;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(TimeSpan.FromSeconds(1)));
        Assert.Equal(WindowRecordingStopReason.DurationReached, result.StopReason); Assert.True(result.Succeeded);
        Assert.Equal(60, result.EncodedFrames); Assert.Equal(59, result.UnchangedFrames); Assert.Equal(59, result.RepeatedFrames);
        Assert.Equal(0, result.LateFrames); Assert.Equal(1, result.PreparationDiscardedFrames); Assert.Equal(60, result.CapturedFrames);
        Assert.Equal(TimeSpan.FromSeconds(1), result.EncodedDuration); Assert.Equal(TimeSpan.FromSeconds(1), result.RecordingDuration);
        Assert.Equal("/videos/out.mp4", result.OutputPath); Assert.Equal(["/videos/out.mp4"], harness.Files.Files);
        Assert.True(harness.Encoder.Completed); Assert.True(harness.Encoder.Disposed); Assert.True(harness.Source.Disposed);
    }
    /// <summary>A source that changes every slot produces no repeats and frames appear in capture order.</summary>
    [Fact] public async Task ChangingContentHasNoRepeats() {
        var harness = new RecordingTestHarness();
        var result = await harness.RecordAsync(RecordingTestHarness.Options(TimeSpan.FromSeconds(0.5)));
        Assert.Equal(30, result.EncodedFrames); Assert.Equal(0, result.RepeatedFrames);
        Assert.Equal(Enumerable.Range(1, 30).Select(value => (byte)value), harness.Encoder.Frames);
    }
    /// <summary>Captures slower than a slot keep the 60 FPS timeline by repeating late slots, which are counted separately from static content.</summary>
    [Fact] public async Task SlowCapturesRepeatLateSlots() {
        var harness = new RecordingTestHarness(); harness.Source.Cost = call => call == 0 ? 0 : 1500;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(TimeSpan.FromSeconds(1)));
        Assert.True(result.Succeeded); Assert.Equal(60, result.EncodedFrames);
        Assert.True(result.LateFrames >= 15, "late slots: " + result.LateFrames);
        Assert.Equal(result.EncodedFrames, result.CapturedFrames + result.LateFrames); Assert.Equal(result.LateFrames, result.RepeatedFrames);
        Assert.True(result.MaxLag < TimeSpan.FromMilliseconds(250)); Assert.Equal(TimeSpan.FromMilliseconds(25), result.MaxCaptureTime);
    }
    /// <summary>Output lag beyond 250 ms stops with EncoderTooSlow but still publishes the accepted prefix.</summary>
    [Fact] public async Task ExcessiveLagStopsButPublishesPrefix() {
        var harness = new RecordingTestHarness(); harness.Source.Cost = call => call == 11 ? 20_000 : 100;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.EncoderTooSlow, result.StopReason); Assert.True(result.HasOutput); Assert.False(result.Succeeded);
        Assert.Equal(11, result.EncodedFrames); Assert.True(result.MaxLag > TimeSpan.FromMilliseconds(250));
    }
    /// <summary>A destroyed window ends the recording normally and publishes what was encoded.</summary>
    [Fact] public async Task DestroyedWindowStopsAsWindowClosed() {
        var harness = new RecordingTestHarness(); harness.Source.Content = call => call == 30 ? null : (byte)call;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.WindowClosed, result.StopReason); Assert.True(result.Succeeded); Assert.Equal(29, result.EncodedFrames);
        Assert.Equal(["/videos/out.mp4"], harness.Files.Files);
    }
    /// <summary>A resize ends with Resized: the prefix is published but the recording is not a success.</summary>
    [Fact] public async Task ResizeStopsWithPublishedPrefix() {
        var harness = new RecordingTestHarness(); harness.Source.FailureState = LinuxWindowState.Resized; harness.Source.Content = call => call == 20 ? null : (byte)call;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.Resized, result.StopReason); Assert.True(result.HasOutput); Assert.False(result.Succeeded); Assert.Equal(19, result.EncodedFrames);
    }
    /// <summary>An unmapped (minimized) window keeps the timeline by repeating the last frame, like a minimized window on Windows, and resumes when mapped again.</summary>
    [Fact] public async Task UnmappedWindowRepeatsUntilMappedAgain() {
        var harness = new RecordingTestHarness(); harness.Source.FailureState = LinuxWindowState.Unmapped; harness.Source.Content = call => call is >= 10 and < 40 ? null : (byte)call;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(TimeSpan.FromSeconds(1)));
        Assert.Equal(WindowRecordingStopReason.DurationReached, result.StopReason); Assert.Equal(60, result.EncodedFrames);
        Assert.Equal(30, result.UnavailableFrames); Assert.Equal(30, result.RepeatedFrames);
        Assert.All(harness.Encoder.Frames.Skip(9).Take(30), value => Assert.Equal(9, value)); Assert.Equal(40, harness.Encoder.Frames[39]);
    }
    /// <summary>A changed _NET_WM_PID is a capture failure and nothing is published.</summary>
    [Fact] public async Task IdentityChangeFailsWithoutOutput() {
        var harness = new RecordingTestHarness(); harness.Source.FailureState = LinuxWindowState.IdentityChanged; harness.Source.Content = call => call == 5 ? null : (byte)call;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.CaptureFailed, result.StopReason); Assert.False(result.HasOutput); Assert.Empty(harness.Files.Files);
    }
    /// <summary>Cancellation is a graceful stop: the frame being captured is still encoded, then the file is finalized and published.</summary>
    [Fact] public async Task CancellationStopsGracefully() {
        using var stop = new CancellationTokenSource();
        var harness = new RecordingTestHarness(); harness.Source.AfterCapture = call => { if (call == 45) { stop.Cancel(); } };
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null), stop.Token);
        Assert.Equal(WindowRecordingStopReason.StopRequested, result.StopReason); Assert.True(result.Succeeded); Assert.Equal(45, result.EncodedFrames); Assert.True(harness.Encoder.Completed);
    }
    /// <summary>An occupied destination fails before the window is opened.</summary>
    [Fact] public async Task ExistingOutputFailsBeforeCapture() {
        var harness = new RecordingTestHarness(); harness.Files.Files.Add("/videos/out.mp4");
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.PublicationFailed, result.StopReason); Assert.Equal(0, harness.SourceOpens); Assert.False(result.HasOutput);
    }
    /// <summary>A window destroyed before its first frame reports NoFrames without starting an encoder.</summary>
    [Fact] public async Task ClosedBeforeFirstFrameReportsNoFrames() {
        var harness = new RecordingTestHarness(); harness.Source.Content = call => null;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.NoFrames, result.StopReason); Assert.Equal(0, harness.Selector.Calls); Assert.Equal(0, harness.EncoderStarts); Assert.Empty(harness.Files.Files);
    }
    /// <summary>A window that stays unmapped for ten seconds before any frame reports NoFrames.</summary>
    [Fact] public async Task UnmappedAtStartTimesOut() {
        var harness = new RecordingTestHarness(); harness.Source.FailureState = LinuxWindowState.Unmapped; harness.Source.Content = call => null;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.NoFrames, result.StopReason); Assert.Contains("ten seconds", result.ErrorMessage); Assert.Equal(0, harness.EncoderStarts);
    }
    /// <summary>An encoder write failure is EncoderFailed; the work file is removed and nothing is published.</summary>
    [Fact] public async Task EncoderFailureDeletesWorkFile() {
        var harness = new RecordingTestHarness(); harness.Encoder.FailAt = 10;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.EncoderFailed, result.StopReason); Assert.False(result.HasOutput); Assert.Empty(harness.Files.Files); Assert.True(harness.Encoder.Disposed);
    }
    /// <summary>A finalization failure never publishes a file.</summary>
    [Fact] public async Task FinalizationFailureDoesNotPublish() {
        var harness = new RecordingTestHarness(); harness.Encoder.FailCompletion = true;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(TimeSpan.FromSeconds(0.25)));
        Assert.Equal(WindowRecordingStopReason.EncoderFailed, result.StopReason); Assert.False(result.HasOutput); Assert.Empty(harness.Files.Files);
    }
    /// <summary>A destination created by someone else during recording is never replaced.</summary>
    [Fact] public async Task RacedDestinationIsNotOverwritten() {
        var harness = new RecordingTestHarness(); harness.Source.AfterCapture = call => { if (call == 3) { harness.Files.Files.Add("/videos/out.mp4"); } };
        var result = await harness.RecordAsync(RecordingTestHarness.Options(TimeSpan.FromSeconds(0.25)));
        Assert.Equal(WindowRecordingStopReason.PublicationFailed, result.StopReason); Assert.False(result.HasOutput); Assert.Equal(["/videos/out.mp4"], harness.Files.Files);
    }
    /// <summary>The selected encoder and any fallback reason are reported; odd sizes are padded to even output sizes.</summary>
    [Fact] public async Task ReportsEncoderAndEvenOutputSize() {
        var harness = new RecordingTestHarness(641, 361); harness.Selector.Selection = new RecordingEncoderSelection("libx265", null, "hevc_nvenc could not open a session: busy");
        var result = await harness.RecordAsync(RecordingTestHarness.Options(TimeSpan.FromSeconds(0.1)));
        Assert.Equal("libx265", result.Encoder); Assert.Null(result.AdapterName); Assert.Equal("hevc_nvenc could not open a session: busy", result.EncoderFallbackReason);
        Assert.Equal(641, result.SourceWidth); Assert.Equal(361, result.SourceHeight); Assert.Equal(642, result.OutputWidth); Assert.Equal(362, result.OutputHeight);
        Assert.Equal("libx265", harness.Encoder.Settings.EncoderName); Assert.Equal(642, harness.Encoder.Settings.OutputWidth); Assert.Equal(362, harness.Encoder.Settings.OutputHeight);
        Assert.StartsWith("/videos/.out.", harness.Encoder.Settings.WorkPath); Assert.EndsWith(".partial.mp4", harness.Encoder.Settings.WorkPath);
    }
    /// <summary>No encoder available is EncoderFailed before the recording origin.</summary>
    [Fact] public async Task EncoderSelectionFailureIsReported() {
        var harness = new RecordingTestHarness(); harness.Selector.Fail = true;
        var result = await harness.RecordAsync(RecordingTestHarness.Options(null));
        Assert.Equal(WindowRecordingStopReason.EncoderFailed, result.StopReason); Assert.Equal(0, harness.EncoderStarts); Assert.Empty(harness.Files.Files);
    }
    /// <summary>Malformed options are rejected synchronously before any work starts.</summary>
    [Fact] public void InvalidOptionsThrowSynchronously() {
        var harness = new RecordingTestHarness();
        Assert.Throws<ArgumentException>(() => { _ = harness.RecordAsync(new WindowRecordingOptions { WindowId = 0, ProcessId = 1, DisplayName = ":97", OutputPath = "/videos/a.mp4" }); });
        Assert.Throws<ArgumentException>(() => { _ = harness.RecordAsync(new WindowRecordingOptions { WindowId = 1, ProcessId = 1, DisplayName = "", OutputPath = "/videos/a.mp4" }); });
        Assert.Throws<ArgumentException>(() => { _ = harness.RecordAsync(new WindowRecordingOptions { WindowId = 1, ProcessId = 1, DisplayName = ":97", OutputPath = "/videos/a.mkv" }); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = harness.RecordAsync(new WindowRecordingOptions { WindowId = 1, ProcessId = 1, DisplayName = ":97", OutputPath = "/videos/a.mp4", Duration = TimeSpan.Zero }); });
        Assert.Equal(0, harness.SourceOpens);
    }
}
