namespace helengine.recording.linux.tests;

/// <summary>Declares only the Xlib calls needed to create, draw and destroy the test-owned animated window.</summary>
static class AnimatedWindowNative {
    /// <summary>Opens the explicit isolated test display.</summary>
    [DllImport("libX11.so.6")] internal static extern nint XOpenDisplay(string display);
    /// <summary>Closes the fixture connection.</summary>
    [DllImport("libX11.so.6")] internal static extern int XCloseDisplay(nint display);
    /// <summary>Root window used only as the fixture's parent.</summary>
    [DllImport("libX11.so.6")] internal static extern nuint XDefaultRootWindow(nint display);
    /// <summary>Creates the test-owned window.</summary>
    [DllImport("libX11.so.6")] internal static extern nuint XCreateSimpleWindow(nint display, nuint parent, int x, int y, uint width, uint height, uint borderWidth, nuint border, nuint background);
    /// <summary>Interns the _NET_WM_PID atom.</summary>
    [DllImport("libX11.so.6")] internal static extern nuint XInternAtom(nint display, string name, int onlyIfExists);
    /// <summary>Publishes the fixture's process identifier.</summary>
    [DllImport("libX11.so.6")] internal static extern int XChangeProperty(nint display, nuint window, nuint property, nuint type, int format, int mode, nint data, int count);
    /// <summary>Sets the fixture title.</summary>
    [DllImport("libX11.so.6")] internal static extern int XStoreName(nint display, nuint window, string title);
    /// <summary>Maps the fixture.</summary>
    [DllImport("libX11.so.6")] internal static extern int XMapWindow(nint display, nuint window);
    /// <summary>Unmaps the fixture.</summary>
    [DllImport("libX11.so.6")] internal static extern int XUnmapWindow(nint display, nuint window);
    /// <summary>Destroys the fixture.</summary>
    [DllImport("libX11.so.6")] internal static extern int XDestroyWindow(nint display, nuint window);
    /// <summary>Creates a graphics context for filling rectangles.</summary>
    [DllImport("libX11.so.6")] internal static extern nint XCreateGC(nint display, nuint drawable, nuint mask, nint values);
    /// <summary>Releases the graphics context.</summary>
    [DllImport("libX11.so.6")] internal static extern int XFreeGC(nint display, nint gc);
    /// <summary>Selects the fill color.</summary>
    [DllImport("libX11.so.6")] internal static extern int XSetForeground(nint display, nint gc, nuint color);
    /// <summary>Fills one rectangle.</summary>
    [DllImport("libX11.so.6")] internal static extern int XFillRectangle(nint display, nuint drawable, nint gc, int x, int y, uint width, uint height);
    /// <summary>Waits until drawing commands are applied.</summary>
    [DllImport("libX11.so.6")] internal static extern int XSync(nint display, int discard);
}
