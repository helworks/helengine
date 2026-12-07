namespace helengine.capture.linux.tests;

/// <summary>Declares the Xlib calls needed to create a test-owned window on a DirectColor visual with its own writable colormap.</summary>
static class OwnDirectColorWindowNative {
    /// <summary>Finds a visual of the given depth and class on a screen; returns zero when none exists.</summary>
    [DllImport("libX11.so.6")] internal static extern int XMatchVisualInfo(nint display,int screen,int depth,int visualClass,out OwnVisualInfo info);
    /// <summary>Creates a colormap for a visual; AllocAll makes every entry writable by this client.</summary>
    [DllImport("libX11.so.6")] internal static extern nuint XCreateColormap(nint display,nuint window,nint visual,int alloc);
    /// <summary>Writes colormap entries.</summary>
    [DllImport("libX11.so.6")] internal static extern int XStoreColors(nint display,nuint colormap,[In] X11Color[] colors,int count);
    /// <summary>Releases the fixture colormap.</summary>
    [DllImport("libX11.so.6")] internal static extern int XFreeColormap(nint display,nuint colormap);
    /// <summary>Creates a window with an explicit depth, visual and attributes.</summary>
    [DllImport("libX11.so.6")] internal static extern nuint XCreateWindow(nint display,nuint parent,int x,int y,uint width,uint height,uint borderWidth,int depth,uint windowClass,nint visual,nuint valueMask,ref OwnWindowAttributes attributes);
}
