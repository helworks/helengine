namespace helengine.recording.linux.tests;

/// <summary>Checks the exact FFmpeg contract: raw RGBA stdin at 60/1, HEVC hvc1 MP4 with faststart, CFR, no audio, BT.709 limited, padding only for odd sizes.</summary>
public sealed class FfmpegRecordingArgumentsTests {
    /// <summary>Settings for a given encoder and size.</summary>
    static RecordingEncoderSettings Settings(string encoder, int width, int height) => new() { FfmpegPath = "/usr/bin/ffmpeg", FfprobePath = "/usr/bin/ffprobe", EncoderName = encoder, SourceWidth = width, SourceHeight = height, Bitrate = 40_000_000, MaxBitrate = 60_000_000, WorkPath = "/videos/.out.x.partial.mp4" };
    /// <summary>Returns the argument following a flag.</summary>
    static string After(List<string> arguments, string flag) => arguments[arguments.IndexOf(flag) + 1];
    /// <summary>NVENC encode arguments describe the raw input exactly and the required output profile.</summary>
    [Fact] public void NvencEncodeArguments() {
        var arguments = FfmpegRecordingArguments.BuildEncode(Settings("hevc_nvenc", 1280, 720));
        Assert.Equal("rawvideo", After(arguments, "-f")); Assert.Equal("rgba", After(arguments, "-pixel_format")); Assert.Equal("1280x720", After(arguments, "-video_size"));
        Assert.Equal("60/1", After(arguments, "-framerate")); Assert.Equal("pipe:0", After(arguments, "-i")); Assert.Contains("-an", arguments);
        Assert.Equal("hevc_nvenc", After(arguments, "-c:v")); Assert.Equal("p5", After(arguments, "-preset")); Assert.Equal("hvc1", After(arguments, "-tag:v"));
        Assert.Equal("cfr", After(arguments, "-fps_mode")); Assert.Equal("60/1", After(arguments, "-r")); Assert.Equal("yuv420p", After(arguments, "-pix_fmt"));
        Assert.Equal("+faststart", After(arguments, "-movflags")); Assert.Equal("40000000", After(arguments, "-b:v")); Assert.Equal("60000000", After(arguments, "-maxrate")); Assert.Equal("0", After(arguments, "-bf"));
        Assert.DoesNotContain("pad=", After(arguments, "-vf")); Assert.Equal("/videos/.out.x.partial.mp4", arguments[^1]);
    }
    /// <summary>libx265 receives its own preset and closed-GOP, no-B-frame parameters.</summary>
    [Fact] public void SoftwareEncodeArguments() {
        var arguments = FfmpegRecordingArguments.BuildEncode(Settings("libx265", 1280, 720));
        Assert.Equal("libx265", After(arguments, "-c:v")); Assert.Equal(FfmpegRecordingArguments.SoftwarePreset, After(arguments, "-preset"));
        Assert.Contains("bframes=0", After(arguments, "-x265-params")); Assert.Contains("keyint=120", After(arguments, "-x265-params"));
    }
    /// <summary>Odd sizes are padded with black at the right/bottom to the next even size, never scaled.</summary>
    [Fact] public void OddSizesArePadded() {
        var arguments = FfmpegRecordingArguments.BuildEncode(Settings("libx265", 641, 361));
        Assert.Equal("641x361", After(arguments, "-video_size")); Assert.StartsWith("pad=642:362:0:0:color=black,", After(arguments, "-vf"));
    }
    /// <summary>The probe opens the same encoder configuration but discards one frame into the null muxer.</summary>
    [Fact] public void ProbeUsesNullMuxer() {
        var arguments = FfmpegRecordingArguments.BuildProbe(Settings("hevc_nvenc", 320, 240));
        Assert.Equal("1", After(arguments, "-frames:v")); Assert.Equal("-", arguments[^1]); Assert.DoesNotContain("-movflags", arguments);
    }
    /// <summary>Unknown encoders are rejected rather than passed to FFmpeg.</summary>
    [Fact] public void RejectsUnknownEncoder() => Assert.Throws<ArgumentException>(() => FfmpegRecordingArguments.BuildEncode(Settings("libx264", 320, 240)));
}
