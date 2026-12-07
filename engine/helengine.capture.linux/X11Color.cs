namespace helengine.capture.linux;

/// <summary>Matches XColor: a pixel value and the 16-bit red, green and blue it resolves to in a colormap.</summary>
[StructLayout(LayoutKind.Sequential)]
struct X11Color {
    /// <summary>Pixel value whose colormap entry is queried.</summary>
    internal nuint Pixel;
    /// <summary>Resolved 16-bit channel intensities.</summary>
    internal ushort Red,Green,Blue;
    /// <summary>DoRed/DoGreen/DoBlue selection flags and structure padding.</summary>
    internal byte Flags,Pad;
}
