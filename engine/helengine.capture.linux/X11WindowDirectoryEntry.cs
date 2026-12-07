namespace helengine.capture.linux;

/// <summary>One pending window in the bounded breadth-first listing, with its distance from the root.</summary>
readonly struct X11WindowDirectoryEntry {
    /// <summary>Creates a pending listing entry.</summary>
    internal X11WindowDirectoryEntry(nuint window,int depth) { Window=window;Depth=depth; }
    /// <summary>Window to inspect.</summary>
    internal nuint Window {get;}
    /// <summary>Number of parent links between this window and the root.</summary>
    internal int Depth {get;}
}
