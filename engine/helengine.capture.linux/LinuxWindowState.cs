namespace helengine.capture.linux;

/// <summary>Describes why a selected window can or cannot currently be captured, without reading its pixels.</summary>
public enum LinuxWindowState {
    /// <summary>The window exists, is mapped, keeps its initial geometry/visual and still carries the expected process identifier.</summary>
    Viewable,
    /// <summary>The window exists but is not viewable (unmapped, iconified or an ancestor is unmapped); it has no current pixels.</summary>
    Unmapped,
    /// <summary>The window changed size or visual since capture opened; a new capture with the new geometry is required.</summary>
    Resized,
    /// <summary>The window's _NET_WM_PID no longer matches the expected process.</summary>
    IdentityChanged,
    /// <summary>The window identifier no longer exists on the display.</summary>
    Destroyed
}
