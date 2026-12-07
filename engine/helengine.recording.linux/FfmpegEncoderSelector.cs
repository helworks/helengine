namespace helengine.recording.linux;

/// <summary>Selects hevc_nvenc only after an actual one-frame session opens at the output size; otherwise falls back to libx265 when allowed.</summary>
sealed class FfmpegEncoderSelector : IRecordingEncoderSelector {
    /// <summary>Liveness guard for one preflight child.</summary>
    static readonly TimeSpan ProbeDeadline = TimeSpan.FromSeconds(20);
    /// <summary>Directory where the NVIDIA kernel driver publishes per-GPU information files.</summary>
    const string NvidiaGpuRoot = "/proc/driver/nvidia/gpus";
    /// <summary>Probes the preferred encoder(s) and returns the first one that really initializes.</summary>
    public async Task<RecordingEncoderSelection> SelectAsync(WindowRecordingOptions options, int sourceWidth, int sourceHeight, CancellationToken token) {
        string fallbackReason = null;
        if (options.Encoder != WindowRecordingEncoderPreference.Software) {
            string failure = await ProbeAsync(options, FfmpegRecordingArguments.NvidiaEncoder, sourceWidth, sourceHeight, token).ConfigureAwait(false);
            if (failure == null) { return new RecordingEncoderSelection(FfmpegRecordingArguments.NvidiaEncoder, ReadNvidiaAdapterName(), null); }
            if (options.Encoder == WindowRecordingEncoderPreference.Hardware) { throw new IOException("hevc_nvenc could not open a session: " + failure); }
            fallbackReason = "hevc_nvenc could not open a session: " + failure;
        }
        string softwareFailure = await ProbeAsync(options, FfmpegRecordingArguments.SoftwareEncoder, sourceWidth, sourceHeight, token).ConfigureAwait(false);
        if (softwareFailure != null) { throw new IOException("libx265 could not be initialized: " + softwareFailure + (fallbackReason == null ? "" : "; " + fallbackReason)); }
        return new RecordingEncoderSelection(FfmpegRecordingArguments.SoftwareEncoder, null, fallbackReason);
    }
    /// <summary>Encodes one black frame to a null muxer; returns null on success or FFmpeg's bounded diagnostic on failure.</summary>
    static async Task<string> ProbeAsync(WindowRecordingOptions options, string encoder, int width, int height, CancellationToken token) {
        token.ThrowIfCancellationRequested();
        var settings = new RecordingEncoderSettings { FfmpegPath = options.FfmpegPath, FfprobePath = options.FfprobePath, EncoderName = encoder, SourceWidth = width, SourceHeight = height, Bitrate = options.Bitrate, MaxBitrate = options.MaxBitrate };
        using var child = new OwnedChildProcess(options.FfmpegPath, FfmpegRecordingArguments.BuildProbe(settings), true);
        using var registration = token.Register(child.Kill);
        // A child that fails during setup may close its pipe before reading the whole frame; its exit code and stderr then explain why.
        try { await child.Input.WriteAsync(new byte[checked(width * height * 4)], token).ConfigureAwait(false); child.CloseInput(); }
        catch (IOException) { }
        await child.WaitForExitAsync(ProbeDeadline).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (child.ExitCode == 0) { return null; }
        string errors = child.Errors;
        return string.IsNullOrEmpty(errors) ? "exit code " + child.ExitCode : errors;
    }
    /// <summary>Reads the first GPU model from the NVIDIA driver's procfs, or a generic name when the driver does not publish it.</summary>
    static string ReadNvidiaAdapterName() {
        if (!Directory.Exists(NvidiaGpuRoot)) { return "NVIDIA GPU"; }
        foreach (string gpu in Directory.GetDirectories(NvidiaGpuRoot).Order(StringComparer.Ordinal)) {
            string information = Path.Combine(gpu, "information");
            if (!File.Exists(information)) { continue; }
            foreach (string line in File.ReadLines(information)) {
                if (line.StartsWith("Model:", StringComparison.Ordinal)) { return line["Model:".Length..].Trim(); }
            }
        }
        return "NVIDIA GPU";
    }
}
