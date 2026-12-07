namespace helengine.capture.linux;

/// <summary>Reads the current DirectColor ramps of a window colormap with one XQueryColors round trip.</summary>
static class X11ColormapReader {
    /// <summary>
    /// Queries entries 0..MapEntries-1 of each channel by asking for pixels whose red, green and blue fields all carry the
    /// same index, then scales the 16-bit intensities to 8 bits. Fails explicitly when the window has no colormap or the
    /// visual's ramps are shorter than its masks can index.
    /// </summary>
    internal static X11ChannelTables Read(nint display,X11ErrorTrap trap,nuint colormap,X11Visual visual) {
        if(colormap==0) { throw new InvalidOperationException("The selected DirectColor window has no colormap to decode its pixels."); }
        ulong red=(ulong)visual.RedMask,green=(ulong)visual.GreenMask,blue=(ulong)visual.BlueMask;
        int entries=visual.MapEntries;
        ulong largest=Math.Max(red>>System.Numerics.BitOperations.TrailingZeroCount(red),Math.Max(green>>System.Numerics.BitOperations.TrailingZeroCount(green),blue>>System.Numerics.BitOperations.TrailingZeroCount(blue)));
        if(entries<=0 || entries>65536 || (ulong)entries<=largest) { throw new InvalidDataException($"DirectColor visual exposes {entries} colormap entries, fewer than its channel masks require."); }
        var colors=new X11Color[entries];
        for(int index=0;index<entries;index++) {
            ulong value=(ulong)index;
            colors[index].Pixel=(nuint)(((value<<System.Numerics.BitOperations.TrailingZeroCount(red))&red)|((value<<System.Numerics.BitOperations.TrailingZeroCount(green))&green)|((value<<System.Numerics.BitOperations.TrailingZeroCount(blue))&blue));
        }
        X11Native.XQueryColors(display,colormap,colors,entries);trap.Check();
        var tables=new X11ChannelTables(new byte[entries],new byte[entries],new byte[entries]);
        for(int index=0;index<entries;index++) {
            tables.Red[index]=Scale(colors[index].Red);tables.Green[index]=Scale(colors[index].Green);tables.Blue[index]=Scale(colors[index].Blue);
        }
        return tables;
    }
    /// <summary>Rounds a 16-bit X intensity to the nearest 8-bit value.</summary>
    static byte Scale(ushort value)=>(byte)((value*255+32767)/65535);
}
