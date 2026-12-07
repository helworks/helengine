namespace helengine.recording.linux;

/// <summary>Outcome of encoder selection, reported verbatim in the result.</summary>
sealed class RecordingEncoderSelection {
    /// <summary>Creates a selection outcome.</summary>
    internal RecordingEncoderSelection(string encoderName, string adapterName, string fallbackReason) { EncoderName = encoderName; AdapterName = adapterName; FallbackReason = fallbackReason; }
    /// <summary>hevc_nvenc or libx265.</summary>
    internal string EncoderName { get; }
    /// <summary>NVIDIA adapter name for hevc_nvenc, otherwise null.</summary>
    internal string AdapterName { get; }
    /// <summary>Bounded diagnostic explaining an Automatic fallback to libx265, otherwise null.</summary>
    internal string FallbackReason { get; }
}
