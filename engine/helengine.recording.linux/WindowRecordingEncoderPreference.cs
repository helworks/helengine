namespace helengine.recording.linux;

/// <summary>Chooses how the HEVC encoder is selected before the recording origin.</summary>
public enum WindowRecordingEncoderPreference {
    /// <summary>Use NVIDIA hevc_nvenc when an actual session opens at the output size, otherwise fall back to software libx265 and report why.</summary>
    Automatic,
    /// <summary>Require hevc_nvenc; a refused session fails the recording with EncoderFailed.</summary>
    Hardware,
    /// <summary>Always use software libx265.</summary>
    Software
}
