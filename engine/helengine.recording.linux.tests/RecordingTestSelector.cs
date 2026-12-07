namespace helengine.recording.linux.tests;

/// <summary>Returns a fixed encoder selection or throws, recording the dimensions it was asked about.</summary>
sealed class RecordingTestSelector : IRecordingEncoderSelector {
    /// <summary>Selection to return.</summary>
    internal RecordingEncoderSelection Selection = new("hevc_nvenc", "Test GPU", null);
    /// <summary>Whether selection fails.</summary>
    internal bool Fail;
    /// <summary>Number of selection calls.</summary>
    internal int Calls;
    /// <summary>Returns the scripted outcome.</summary>
    public Task<RecordingEncoderSelection> SelectAsync(WindowRecordingOptions options, int sourceWidth, int sourceHeight, CancellationToken token) {
        Calls++;
        if (Fail) { throw new IOException("No encoder could be initialized."); }
        return Task.FromResult(Selection);
    }
}
