namespace helengine.capture.linux;

/// <summary>Per-channel DirectColor ramps read from a window colormap: entry i is the displayed 8-bit value for channel index i.</summary>
sealed class X11ChannelTables {
    /// <summary>Holds the three channel ramps; each must cover its mask's largest index.</summary>
    internal X11ChannelTables(byte[] red,byte[] green,byte[] blue) {
        Red=red ?? throw new ArgumentNullException(nameof(red));Green=green ?? throw new ArgumentNullException(nameof(green));Blue=blue ?? throw new ArgumentNullException(nameof(blue));
    }
    /// <summary>Displayed red value per red index.</summary>
    internal byte[] Red {get;}
    /// <summary>Displayed green value per green index.</summary>
    internal byte[] Green {get;}
    /// <summary>Displayed blue value per blue index.</summary>
    internal byte[] Blue {get;}
}
