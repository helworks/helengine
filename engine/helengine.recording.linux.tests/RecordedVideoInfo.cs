namespace helengine.recording.linux.tests;

/// <summary>Stream facts read independently from a recorded file by FFprobe.</summary>
sealed class RecordedVideoInfo {
    /// <summary>Video codec name.</summary>
    internal string Codec { get; init; }
    /// <summary>Codec tag (hvc1 for Apple-compatible HEVC in MP4).</summary>
    internal string Tag { get; init; }
    /// <summary>Average frame rate as a rational string.</summary>
    internal string AverageFrameRate { get; init; }
    /// <summary>Real base frame rate as a rational string.</summary>
    internal string RealFrameRate { get; init; }
    /// <summary>Decoded frame count.</summary>
    internal long Frames { get; init; }
    /// <summary>Stream duration in seconds.</summary>
    internal double Duration { get; init; }
    /// <summary>Coded width.</summary>
    internal int Width { get; init; }
    /// <summary>Coded height.</summary>
    internal int Height { get; init; }
    /// <summary>Pixel format.</summary>
    internal string PixelFormat { get; init; }
    /// <summary>Whether any audio stream exists.</summary>
    internal bool HasAudio { get; init; }
}
