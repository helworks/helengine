namespace helengine.recording.linux;

/// <summary>Reads one explicit window synchronously and classifies it when a read fails.</summary>
interface IRecordingSource : IDisposable {
    /// <summary>Fixed source width in pixels.</summary>
    int Width { get; }
    /// <summary>Fixed source height in pixels.</summary>
    int Height { get; }
    /// <summary>Returns a new, independently owned, tightly packed RGBA array for the given output slot, or throws when the window cannot be read.</summary>
    byte[] Capture(long slotIndex);
    /// <summary>Classifies the window after a failed read without reading pixels.</summary>
    LinuxWindowState QueryState();
}
