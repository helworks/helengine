using System.Diagnostics;
using System.Text.Json;
using Xunit.Abstractions;
namespace helengine.recording.linux.tests;

/// <summary>Records test-owned animated windows on an opted-in private X server and validates the files independently with FFprobe/FFmpeg.</summary>
public sealed class WindowRecordingIntegrationTests {
    /// <summary>Gray decode size used to read the frame-number blocks.</summary>
    const int GrayWidth = 160, GrayHeight = 90;
    /// <summary>xUnit output for measured numbers.</summary>
    readonly ITestOutputHelper Output;
    /// <summary>Receives the test output sink.</summary>
    public WindowRecordingIntegrationTests(ITestOutputHelper output) { Output = output; }
    /// <summary>Explicit test display.</summary>
    static string Display => Environment.GetEnvironmentVariable("DISPLAY");
    /// <summary>
    /// Records 8 s of a 1280x720 window that animates, freezes for 2 s and animates again. The file must be HEVC CFR60 with
    /// exactly 480 frames; decoded frame numbers must change while animating, stay identical through the freeze, change again
    /// afterwards, and the recorder's repeat accounting must agree with what the decoded video shows.
    /// </summary>
    [LinuxRecordingFact] public Task RecordsAnimationFreezeAndResume() => RecordAnimationAsync(WindowRecordingEncoderPreference.Automatic, 1280, 720);
    /// <summary>The same scenario forced onto software libx265 at 960x540 (x265 cannot sustain 1280x720 at 60 FPS on the measured host), proving the fallback keeps the timeline.</summary>
    [LinuxRecordingFact] public async Task RecordsAnimationFreezeAndResumeWithLibx265() => Assert.Equal("libx265", (await RecordAnimationAsync(WindowRecordingEncoderPreference.Software, 960, 540)).Encoder);
    /// <summary>Runs the animation/freeze/animation scenario with the given encoder preference and size, validating file, decoded frames and accounting.</summary>
    async Task<WindowRecordingResult> RecordAnimationAsync(WindowRecordingEncoderPreference preference, int width, int height) {
        using var scratch = new RecordingTestScratch(); string output = scratch.File("animation.mp4");
        using var window = new AnimatedTestWindow(width, height);
        var recording = new WindowRecorder().RecordAsync(new WindowRecordingOptions { WindowId = window.Id, ProcessId = Environment.ProcessId, DisplayName = Display, OutputPath = output, Duration = TimeSpan.FromSeconds(8), Encoder = preference });
        await Task.Delay(4000); window.Freeze(true); await Task.Delay(2000); window.Freeze(false);
        var result = await recording;
        Report("animation-" + preference, result);
        Assert.True(result.Succeeded, result.ErrorMessage); Assert.Equal(WindowRecordingStopReason.DurationReached, result.StopReason);
        Assert.Equal(480, result.EncodedFrames); Assert.Equal(result.UnchangedFrames + result.LateFrames + result.UnavailableFrames, result.RepeatedFrames);
        Assert.True(File.Exists(output)); Assert.Empty(Directory.GetFiles(scratch.Directory, ".*"));
        var info = await RecordedVideoProbe.ProbeAsync(output);
        Output.WriteLine($"ffprobe: codec={info.Codec} tag={info.Tag} avg={info.AverageFrameRate} r={info.RealFrameRate} frames={info.Frames} duration={info.Duration} size={info.Width}x{info.Height} pix={info.PixelFormat} audio={info.HasAudio}");
        Assert.Equal("hevc", info.Codec); Assert.Equal("hvc1", info.Tag); Assert.Equal("60/1", info.AverageFrameRate); Assert.Equal("60/1", info.RealFrameRate);
        Assert.Equal(480, info.Frames); Assert.InRange(info.Duration, 7.99, 8.01); Assert.Equal(width, info.Width); Assert.Equal(height, info.Height); Assert.Equal("yuv420p", info.PixelFormat); Assert.False(info.HasAudio);
        var numbers = (await RecordedVideoProbe.GrayFramesAsync(output, GrayWidth, GrayHeight)).Select(gray => AnimatedTestWindow.DecodeFrameNumber(gray, GrayWidth, GrayHeight)).ToList();
        var hashes = await RecordedVideoProbe.FrameHashesAsync(output);
        Assert.Equal(480, numbers.Count); Assert.Equal(480, hashes.Count);
        int runStart = 0, runLength = 1;
        for (int start = 0; start < numbers.Count;) {
            int end = start + 1; while (end < numbers.Count && numbers[end] == numbers[start]) { end++; }
            if (end - start > runLength) { runStart = start; runLength = end - start; }
            start = end;
        }
        int changesBefore = Enumerable.Range(1, runStart - 1).Count(index => numbers[index] != numbers[index - 1]);
        int changesAfter = Enumerable.Range(runStart + runLength + 1, numbers.Count - runStart - runLength - 1).Count(index => numbers[index] != numbers[index - 1]);
        int identicalInFreeze = Enumerable.Range(runStart + 1, runLength - 1).Count(index => hashes[index] == hashes[index - 1]);
        var differingInFreeze = Enumerable.Range(runStart + 1, runLength - 1).Where(index => hashes[index] != hashes[index - 1]).ToList();
        Output.WriteLine("decoded frames inside the freeze that differ from their predecessor: [" + string.Join(",", differingInFreeze) + "]");
        int adjacentSame = Enumerable.Range(1, numbers.Count - 1).Count(index => numbers[index] == numbers[index - 1]);
        int adjacentIdentical = Enumerable.Range(1, hashes.Count - 1).Count(index => hashes[index] == hashes[index - 1]);
        Output.WriteLine($"decoded: freezeRun start={runStart} length={runLength} ({runLength / 60.0:F3}s); changes before={changesBefore}/{runStart - 1} after={changesAfter}/{numbers.Count - runStart - runLength - 1}; pixel-identical adjacent frames inside freeze={identicalInFreeze}/{runLength - 1}; adjacent same number overall={adjacentSame}; adjacent pixel-identical overall={adjacentIdentical}");
        Assert.InRange(runLength, 110, 130); Assert.True(runStart >= 60 && runStart + runLength <= 420, "freeze must sit inside the animation");
        Assert.True(changesBefore >= (runStart - 1) * 0.5, "decoded frames must change while animating before the freeze");
        Assert.True(changesAfter >= (numbers.Count - runStart - runLength - 1) * 0.5, "decoded frames must change again after the freeze");
        // Lossy HEVC: identical input stays pixel-identical after decode except where the encoder starts a new GOP (IDR every
        // 120 frames, plus the first P frame refining it) or is still refining the first frames after the last change.
        Assert.All(differingInFreeze, index => Assert.True(index % 120 <= 1 || index <= runStart + 2, "unexpected decoded change at frame " + index));
        Assert.True(result.UnchangedFrames + result.LateFrames >= runLength - 2, "freeze slots must be reported as repeats");
        Assert.InRange(result.RepeatedFrames, adjacentSame - 24, adjacentSame + 24);
        return result;
    }
    /// <summary>Software libx265 records an odd-sized window padded to the next even size with the exact frame count.</summary>
    [LinuxRecordingFact] public async Task SoftwareEncoderPadsOddWindow() {
        using var scratch = new RecordingTestScratch(); string output = scratch.File("odd.mp4");
        using var window = new AnimatedTestWindow(641, 361);
        var result = await new WindowRecorder().RecordAsync(new WindowRecordingOptions { WindowId = window.Id, ProcessId = Environment.ProcessId, DisplayName = Display, OutputPath = output, Duration = TimeSpan.FromSeconds(2), Encoder = WindowRecordingEncoderPreference.Software });
        Report("odd-software", result);
        Assert.True(result.Succeeded, result.ErrorMessage); Assert.Equal("libx265", result.Encoder); Assert.Null(result.AdapterName);
        Assert.Equal(641, result.SourceWidth); Assert.Equal(361, result.SourceHeight); Assert.Equal(642, result.OutputWidth); Assert.Equal(362, result.OutputHeight);
        var info = await RecordedVideoProbe.ProbeAsync(output);
        Assert.Equal("hevc", info.Codec); Assert.Equal(120, info.Frames); Assert.Equal(642, info.Width); Assert.Equal(362, info.Height); Assert.Equal("60/1", info.AverageFrameRate);
    }
    /// <summary>Unmapping repeats the last frame and destroying the window ends the recording normally with the prefix published.</summary>
    [LinuxRecordingFact] public async Task UnmapRepeatsAndDestroyPublishes() {
        using var scratch = new RecordingTestScratch(); string output = scratch.File("closed.mp4");
        using var window = new AnimatedTestWindow(320, 240);
        var recording = new WindowRecorder().RecordAsync(new WindowRecordingOptions { WindowId = window.Id, ProcessId = Environment.ProcessId, DisplayName = Display, OutputPath = output });
        await Task.Delay(1500); window.SetMapped(false); await Task.Delay(700); window.SetMapped(true); await Task.Delay(700); window.Destroy();
        var result = await recording;
        Report("unmap-destroy", result);
        Assert.Equal(WindowRecordingStopReason.WindowClosed, result.StopReason); Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.InRange(result.UnavailableFrames, 20, 50); Assert.True(result.EncodedFrames > 60);
        var info = await RecordedVideoProbe.ProbeAsync(output);
        Assert.Equal(result.EncodedFrames, info.Frames); Assert.Equal("hevc", info.Codec);
    }
    /// <summary>Stopping through cancellation finalizes a playable file.</summary>
    [LinuxRecordingFact] public async Task CancellationFinalizesFile() {
        using var scratch = new RecordingTestScratch(); string output = scratch.File("stopped.mp4");
        using var window = new AnimatedTestWindow(320, 240);
        using var stop = new CancellationTokenSource();
        var recording = new WindowRecorder().RecordAsync(new WindowRecordingOptions { WindowId = window.Id, ProcessId = Environment.ProcessId, DisplayName = Display, OutputPath = output }, stop.Token);
        await Task.Delay(2000); stop.Cancel();
        var result = await recording;
        Report("cancel", result);
        Assert.Equal(WindowRecordingStopReason.StopRequested, result.StopReason); Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(result.EncodedFrames, (await RecordedVideoProbe.ProbeAsync(output)).Frames);
    }
    /// <summary>Measures raw back-to-back XComposite readback throughput of a 1280x720 window (reported, not asserted beyond sanity).</summary>
    [LinuxRecordingFact] public void MeasuresCaptureThroughput() {
        using var window = new AnimatedTestWindow(1280, 720);
        using var capture = new LinuxWindowCapture(window.Id, Environment.ProcessId, Display);
        for (int warm = 0; warm < 10; warm++) { using var frame = capture.Capture(helengine.media.MediaTime.Zero, new(1, 60)); }
        var times = new List<double>(); var total = Stopwatch.StartNew();
        for (int index = 0; index < 300; index++) {
            var one = Stopwatch.StartNew(); using var frame = capture.Capture(helengine.media.MediaTime.Zero, new(1, 60)); times.Add(one.Elapsed.TotalMilliseconds);
        }
        total.Stop(); times.Sort();
        Output.WriteLine($"capture 1280x720 x300: {300 / total.Elapsed.TotalSeconds:F1} captures/s, mean={times.Average():F2} ms, p50={times[150]:F2} ms, p95={times[284]:F2} ms, max={times[^1]:F2} ms");
        Assert.True(times[150] < 1000);
    }
    /// <summary>Writes the full result as JSON to the test output.</summary>
    void Report(string name, WindowRecordingResult result) => Output.WriteLine(name + ": " + JsonSerializer.Serialize(result));
}
