namespace helengine.capture.linux;

/// <summary>Describes one X11 client window declared by an application through _NET_WM_PID; it carries no pixels.</summary>
public sealed class LinuxWindowInfo {
    /// <summary>Creates an immutable description of a listed client window.</summary>
    public LinuxWindowInfo(ulong windowId,int processId,string title,int x,int y,int width,int height,bool isViewable) {
        WindowId=windowId;ProcessId=processId;Title=title ?? "";X=x;Y=y;Width=width;Height=height;IsViewable=isViewable;
    }
    /// <summary>X11 client window identifier to pass to <see cref="LinuxWindowCapture"/>.</summary>
    public ulong WindowId {get;}
    /// <summary>Application-declared _NET_WM_PID; not a security attestation.</summary>
    public int ProcessId {get;}
    /// <summary>_NET_WM_NAME (UTF-8) or WM_NAME, empty when the window has no title.</summary>
    public string Title {get;}
    /// <summary>Client-area left edge in root-window coordinates.</summary>
    public int X {get;}
    /// <summary>Client-area top edge in root-window coordinates.</summary>
    public int Y {get;}
    /// <summary>Client-area width in pixels.</summary>
    public int Width {get;}
    /// <summary>Client-area height in pixels.</summary>
    public int Height {get;}
    /// <summary>Whether the window and all its ancestors are mapped, so its pixels can be captured.</summary>
    public bool IsViewable {get;}
}
