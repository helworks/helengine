namespace helengine.capture.linux.tests;

/// <summary>Matches XVisualInfo on the native-long ABI.</summary>
[StructLayout(LayoutKind.Sequential)]
struct OwnVisualInfo {
    /// <summary>Visual pointer passed to window and colormap creation.</summary>
    internal nint Visual;
    /// <summary>Visual identifier.</summary>
    internal nuint VisualId;
    /// <summary>Screen number, depth and visual class.</summary>
    internal int Screen,Depth,Class;
    /// <summary>Channel masks.</summary>
    internal nuint RedMask,GreenMask,BlueMask;
    /// <summary>Colormap entries per channel and significant bits.</summary>
    internal int ColormapSize,BitsPerRgb;
}
