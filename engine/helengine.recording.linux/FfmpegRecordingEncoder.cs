using System.Globalization;
namespace helengine.recording.linux;

/// <summary>Pipes raw RGBA frames into one owned FFmpeg child that writes the MP4 work file, then verifies the finalized stream with FFprobe.</summary>
sealed class FfmpegRecordingEncoder : IRecordingEncoder {
    /// <summary>Liveness guard for one frame write; a child that stops reading this long is killed and the recording fails explicitly.</summary>
    static readonly TimeSpan WriteDeadline = TimeSpan.FromSeconds(10);
    /// <summary>Liveness guard for FFprobe verification.</summary>
    static readonly TimeSpan VerifyDeadline = TimeSpan.FromSeconds(60);
    /// <summary>Codec, geometry and work file of this session.</summary>
    readonly RecordingEncoderSettings Settings;
    /// <summary>Owned encoding child.</summary>
    readonly OwnedChildProcess Child;
    /// <summary>Exact byte count of one raw source frame.</summary>
    readonly int FrameBytes;
    /// <summary>Index expected by the next submission.</summary>
    long NextIndex;
    /// <summary>Set once a write or finalization failed; further use is rejected.</summary>
    bool Failed;
    /// <summary>Set once the work file has been finalized and verified.</summary>
    bool Completed;
    /// <summary>Starts the encoder child immediately so codec setup happens before the recording origin.</summary>
    internal FfmpegRecordingEncoder(RecordingEncoderSettings settings) {
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        FrameBytes = checked(settings.SourceWidth * settings.SourceHeight * 4);
        Child = new OwnedChildProcess(settings.FfmpegPath, FfmpegRecordingArguments.BuildEncode(settings), true);
    }
    /// <summary>Operating-system identifier of the encoding child, for lifecycle verification.</summary>
    internal int ChildProcessId => Child.ProcessId;
    /// <summary>Writes one frame through the OS pipe; a stalled or exited child turns into an IOException carrying FFmpeg's diagnostics.</summary>
    public async Task SubmitAsync(ReadOnlyMemory<byte> rgba, long index) {
        if (Failed || Completed) { throw new InvalidOperationException("The encoder is no longer accepting frames."); }
        if (index != NextIndex) { throw new InvalidOperationException("Frames must be submitted once in consecutive order."); }
        if (rgba.Length != FrameBytes) { throw new InvalidDataException("Expected exactly width*height*4 packed RGBA bytes."); }
        using var deadline = new CancellationTokenSource(WriteDeadline);
        using var registration = deadline.Token.Register(Child.Kill);
        try { await Child.Input.WriteAsync(rgba, deadline.Token).ConfigureAwait(false); }
        catch (Exception error) {
            Failed = true; Child.Kill();
            string reason = deadline.IsCancellationRequested ? "FFmpeg did not accept a frame within " + WriteDeadline.TotalSeconds + " s" : "FFmpeg stopped accepting frames";
            throw new IOException(reason + ": " + Child.Errors, error);
        }
        NextIndex++;
    }
    /// <summary>Closes stdin, waits for the trailer/faststart rewrite, requires exit code zero, then checks the HEVC packet count equals the submitted frames.</summary>
    public async Task CompleteAsync() {
        if (Failed || Completed) { throw new InvalidOperationException("The encoder cannot be completed in its current state."); }
        try {
            await Child.Input.FlushAsync().ConfigureAwait(false); Child.CloseInput();
            TimeSpan finalize = TimeSpan.FromSeconds(60) + TimeSpan.FromSeconds(NextIndex / 60.0 * 0.1);
            await Child.WaitForExitAsync(finalize).ConfigureAwait(false);
            if (Child.ExitCode != 0) { throw new IOException("FFmpeg exited with code " + Child.ExitCode.ToString(CultureInfo.InvariantCulture) + ": " + Child.Errors); }
            await VerifyAsync().ConfigureAwait(false);
            Completed = true;
        } catch { Failed = true; throw; }
    }
    /// <summary>Runs a demux-only FFprobe count so a truncated or mislabeled file is never published as valid.</summary>
    async Task VerifyAsync() {
        using var probe = new OwnedChildProcess(Settings.FfprobePath, FfmpegRecordingArguments.BuildVerify(Settings.WorkPath), false);
        await probe.WaitForExitAsync(VerifyDeadline).ConfigureAwait(false);
        if (probe.ExitCode != 0) { throw new InvalidDataException("FFprobe could not read the finalized recording: " + probe.Errors); }
        string codec = null; long packets = -1;
        foreach (string line in probe.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            if (line.StartsWith("codec_name=", StringComparison.Ordinal)) { codec = line["codec_name=".Length..]; }
            else if (line.StartsWith("nb_read_packets=", StringComparison.Ordinal)) { packets = long.Parse(line["nb_read_packets=".Length..], NumberStyles.None, CultureInfo.InvariantCulture); }
        }
        if (codec != "hevc" || packets != NextIndex) { throw new InvalidDataException("Finalized recording has codec '" + codec + "' and " + packets + " packets; expected hevc and " + NextIndex + "."); }
    }
    /// <summary>Kills and reaps the child if it is still running; the work file itself belongs to the publisher.</summary>
    public void Dispose() => Child.Dispose();
}
