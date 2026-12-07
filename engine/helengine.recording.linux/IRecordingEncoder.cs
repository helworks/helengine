namespace helengine.recording.linux;

/// <summary>Live RGBA encoding boundary; disposal without completion aborts and reaps the encoder.</summary>
interface IRecordingEncoder : IDisposable {
    /// <summary>Writes one complete source-sized RGBA frame at its consecutive output index; the caller may reuse the array after return.</summary>
    Task SubmitAsync(ReadOnlyMemory<byte> rgba, long index);
    /// <summary>Signals end of input, waits for the muxer to finalize the work file and verifies its frame count, without publishing it.</summary>
    Task CompleteAsync();
}
