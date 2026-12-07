using System.Runtime.InteropServices;
using helengine.media;
namespace helengine.recording.linux;

/// <summary>Adapts <see cref="LinuxWindowCapture"/> to the recorder, transferring each frame's array without copying it.</summary>
sealed class WindowCaptureSource : IRecordingSource {
    /// <summary>Owned XComposite capture of the explicit window.</summary>
    readonly LinuxWindowCapture Capturer;
    /// <summary>Opens the PID-validated window on the explicit display.</summary>
    internal WindowCaptureSource(WindowRecordingOptions options) { Capturer = new LinuxWindowCapture(options.WindowId, options.ProcessId, options.DisplayName); }
    /// <summary>Fixed client width.</summary>
    public int Width => Capturer.Width;
    /// <summary>Fixed client height.</summary>
    public int Height => Capturer.Height;
    /// <summary>Captures one frame stamped with its slot time and takes ownership of its pixel array.</summary>
    public byte[] Capture(long slotIndex) {
        using var frame = Capturer.Capture(new MediaTime(slotIndex, 60), new MediaTime(1, 60));
        ReadOnlyMemory<byte> pixels = frame.Surface.ReadRgba();
        if (MemoryMarshal.TryGetArray(pixels, out ArraySegment<byte> segment) && segment.Offset == 0 && segment.Count == segment.Array.Length) { return segment.Array; }
        return pixels.ToArray();
    }
    /// <summary>Classifies the window after a failed read.</summary>
    public LinuxWindowState QueryState() => Capturer.QueryState();
    /// <summary>Closes the dedicated X11 connection and releases the composite redirection.</summary>
    public void Dispose() => Capturer.Dispose();
}
