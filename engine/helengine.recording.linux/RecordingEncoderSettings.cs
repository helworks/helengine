namespace helengine.recording.linux;

/// <summary>Everything one FFmpeg encoding child needs: executables, codec, geometry, bit rates and work file.</summary>
sealed class RecordingEncoderSettings {
    /// <summary>Trusted absolute FFmpeg executable.</summary>
    internal string FfmpegPath { get; init; }
    /// <summary>Trusted absolute FFprobe executable used for verification.</summary>
    internal string FfprobePath { get; init; }
    /// <summary>hevc_nvenc or libx265.</summary>
    internal string EncoderName { get; init; }
    /// <summary>Raw input width.</summary>
    internal int SourceWidth { get; init; }
    /// <summary>Raw input height.</summary>
    internal int SourceHeight { get; init; }
    /// <summary>Even encoded width.</summary>
    internal int OutputWidth => (SourceWidth + 1) & ~1;
    /// <summary>Even encoded height.</summary>
    internal int OutputHeight => (SourceHeight + 1) & ~1;
    /// <summary>VBR target in bits per second.</summary>
    internal long Bitrate { get; init; }
    /// <summary>VBR ceiling in bits per second.</summary>
    internal long MaxBitrate { get; init; }
    /// <summary>Session-owned work file the muxer writes.</summary>
    internal string WorkPath { get; init; }
}
