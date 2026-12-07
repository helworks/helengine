using System.Diagnostics;
namespace helengine.recording.linux.tests;

/// <summary>Drives the real FFmpeg child with synthetic frames: finalized output, child reaping and explicit failures.</summary>
public sealed class FfmpegRecordingEncoderTests {
    /// <summary>Settings for a small software encode into the given work file.</summary>
    static RecordingEncoderSettings Settings(string workPath, int width, int height) => new() { FfmpegPath = "/usr/bin/ffmpeg", FfprobePath = "/usr/bin/ffprobe", EncoderName = "libx265", SourceWidth = width, SourceHeight = height, Bitrate = 4_000_000, MaxBitrate = 6_000_000, WorkPath = workPath };
    /// <summary>Thirty submitted frames finalize into a verified 60/1 hvc1 HEVC MP4 with thirty frames and even padded size.</summary>
    [LinuxFfmpegFact] public async Task CompletesVerifiedHevcFile() {
        using var scratch = new RecordingTestScratch(); string work = scratch.File("work.mp4");
        using (var encoder = new FfmpegRecordingEncoder(Settings(work, 63, 47))) {
            for (int index = 0; index < 30; index++) { var frame = new byte[63 * 47 * 4]; Array.Fill(frame, (byte)(index * 8)); await encoder.SubmitAsync(frame, index); }
            await encoder.CompleteAsync();
        }
        var info = await RecordedVideoProbe.ProbeAsync(work);
        Assert.Equal("hevc", info.Codec); Assert.Equal("hvc1", info.Tag); Assert.Equal("60/1", info.AverageFrameRate); Assert.Equal(30, info.Frames);
        Assert.Equal(64, info.Width); Assert.Equal(48, info.Height); Assert.False(info.HasAudio);
    }
    /// <summary>Disposing without completion kills and reaps the owned child.</summary>
    [LinuxFfmpegFact] public async Task DisposeReapsChild() {
        using var scratch = new RecordingTestScratch();
        var encoder = new FfmpegRecordingEncoder(Settings(scratch.File("work.mp4"), 64, 48));
        int pid = encoder.ChildProcessId;
        await encoder.SubmitAsync(new byte[64 * 48 * 4], 0);
        encoder.Dispose();
        Assert.ThrowsAny<ArgumentException>(() => Process.GetProcessById(pid));
    }
    /// <summary>An FFmpeg failure (unwritable output) surfaces as an IOException carrying FFmpeg's diagnostic, never as silent success.</summary>
    [LinuxFfmpegFact] public async Task ChildFailureIsExplicit() {
        using var scratch = new RecordingTestScratch();
        using var encoder = new FfmpegRecordingEncoder(Settings(scratch.File("missing/work.mp4"), 64, 48));
        var error = await Assert.ThrowsAnyAsync<IOException>(async () => {
            for (int index = 0; index < 600; index++) { await encoder.SubmitAsync(new byte[64 * 48 * 4], index); }
            await encoder.CompleteAsync();
        });
        Assert.Contains("missing", error.Message);
    }
    /// <summary>Rejects wrong frame sizes and non-consecutive indices before writing.</summary>
    [LinuxFfmpegFact] public async Task RejectsMalformedFrames() {
        using var scratch = new RecordingTestScratch();
        using var encoder = new FfmpegRecordingEncoder(Settings(scratch.File("work.mp4"), 64, 48));
        await Assert.ThrowsAsync<InvalidDataException>(() => encoder.SubmitAsync(new byte[10], 0));
        await Assert.ThrowsAsync<InvalidOperationException>(() => encoder.SubmitAsync(new byte[64 * 48 * 4], 1));
    }
}
