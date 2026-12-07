namespace helengine.recording.linux.tests;

/// <summary>Opens real encoder sessions through the installed FFmpeg.</summary>
public sealed class FfmpegEncoderSelectorTests {
    /// <summary>Options with the requested encoder preference.</summary>
    static WindowRecordingOptions Options(WindowRecordingEncoderPreference preference) => new() { WindowId = 1, ProcessId = 1, DisplayName = ":97", OutputPath = "/tmp/x.mp4", Encoder = preference };
    /// <summary>Software preference always selects libx265 with no adapter and no fallback reason.</summary>
    [LinuxFfmpegFact] public async Task SoftwareSelectsLibx265() {
        var selection = await new FfmpegEncoderSelector().SelectAsync(Options(WindowRecordingEncoderPreference.Software), 1280, 720, default);
        Assert.Equal("libx265", selection.EncoderName); Assert.Null(selection.AdapterName); Assert.Null(selection.FallbackReason);
    }
    /// <summary>Automatic selection either opens NVENC (reporting the adapter) or falls back to libx265 with FFmpeg's reason; it never fails silently.</summary>
    [LinuxFfmpegFact] public async Task AutomaticReportsNvencOrFallbackReason() {
        var selection = await new FfmpegEncoderSelector().SelectAsync(Options(WindowRecordingEncoderPreference.Automatic), 1280, 720, default);
        if (selection.EncoderName == "hevc_nvenc") { Assert.False(string.IsNullOrEmpty(selection.AdapterName)); Assert.Null(selection.FallbackReason); }
        else { Assert.Equal("libx265", selection.EncoderName); Assert.False(string.IsNullOrEmpty(selection.FallbackReason)); }
    }
    /// <summary>A refused session (here an executable that always exits 1) fails Hardware-only selection explicitly instead of falling back.</summary>
    [LinuxFfmpegFact] public async Task HardwareRefusalIsExplicit() {
        var options = new WindowRecordingOptions { WindowId = 1, ProcessId = 1, DisplayName = ":97", OutputPath = "/tmp/x.mp4", Encoder = WindowRecordingEncoderPreference.Hardware, FfmpegPath = "/usr/bin/false" };
        var error = await Assert.ThrowsAsync<IOException>(() => new FfmpegEncoderSelector().SelectAsync(options, 320, 240, default));
        Assert.Contains("hevc_nvenc", error.Message);
    }
}
