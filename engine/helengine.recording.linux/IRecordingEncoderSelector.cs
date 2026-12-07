namespace helengine.recording.linux;

/// <summary>Chooses the HEVC implementation by actually opening an encoder session at the output size.</summary>
interface IRecordingEncoderSelector {
    /// <summary>Returns the encoder to use, or throws when the preference cannot be satisfied.</summary>
    Task<RecordingEncoderSelection> SelectAsync(WindowRecordingOptions options, int sourceWidth, int sourceHeight, CancellationToken token);
}
