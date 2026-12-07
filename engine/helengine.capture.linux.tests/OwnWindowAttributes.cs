namespace helengine.capture.linux.tests;

/// <summary>Matches XSetWindowAttributes on the native-long ABI; only background, border and colormap are set by the fixture.</summary>
[StructLayout(LayoutKind.Sequential)]
struct OwnWindowAttributes {
    /// <summary>Background pixmap (unused).</summary>
    internal nuint BackgroundPixmap;
    /// <summary>Background pixel value.</summary>
    internal nuint BackgroundPixel;
    /// <summary>Border pixmap (unused).</summary>
    internal nuint BorderPixmap;
    /// <summary>Border pixel value, required when the visual differs from the parent's.</summary>
    internal nuint BorderPixel;
    /// <summary>Gravity and backing-store policy (unused).</summary>
    internal int BitGravity,WinGravity,BackingStore;
    /// <summary>Backing planes and pixel (unused).</summary>
    internal nuint BackingPlanes,BackingPixel;
    /// <summary>Save-under flag (unused).</summary>
    internal int SaveUnder;
    /// <summary>Event masks (unused).</summary>
    internal nint EventMask,DoNotPropagateMask;
    /// <summary>Override-redirect flag (unused).</summary>
    internal int OverrideRedirect;
    /// <summary>Colormap for the window's visual.</summary>
    internal nuint Colormap;
    /// <summary>Cursor (unused).</summary>
    internal nuint Cursor;
}
