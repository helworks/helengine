using System.Text;
namespace helengine.capture.linux;

/// <summary>Lists application client windows (those declaring _NET_WM_PID) on an explicitly named display; it reads properties and geometry only, never pixels.</summary>
public static class X11WindowDirectory {
    /// <summary>Upper bound on visited windows so a pathological tree cannot stall discovery.</summary>
    const int MaximumVisitedWindows=8192;
    /// <summary>Window-manager frames nest clients a few levels below the root; deeper trees are not searched.</summary>
    const int MaximumDepth=4;
    /// <summary>Predefined X11 atom for the legacy WM_NAME property.</summary>
    const nuint WmNameAtom=39;
    /// <summary>Predefined X11 CARDINAL property type.</summary>
    const nuint CardinalAtom=6;
    /// <summary>Lists client windows on the named display in stacking order of discovery; windows destroyed while listing are skipped.</summary>
    public static IReadOnlyList<LinuxWindowInfo> ListClientWindows(string displayName) {
        if(string.IsNullOrWhiteSpace(displayName)) { throw new ArgumentException("An explicit X11 display name is required.",nameof(displayName)); }
        if(!OperatingSystem.IsLinux() || IntPtr.Size!=8) { throw new PlatformNotSupportedException("X11 window listing requires a 64-bit Linux process."); }
        var windows=new List<LinuxWindowInfo>();
        lock(X11ErrorTrap.Gate) {
            nint display=X11Native.XOpenDisplay(displayName);
            if(display==0) { throw new InvalidOperationException($"Cannot open X11 display '{displayName}'; verify DISPLAY and XAUTHORITY for the target session."); }
            try {
                nuint root=X11Native.XDefaultRootWindow(display);
                nuint pidAtom=X11Native.XInternAtom(display,"_NET_WM_PID",1);
                if(pidAtom==0) { return windows; }
                nuint netNameAtom=X11Native.XInternAtom(display,"_NET_WM_NAME",1);
                var pending=new Queue<X11WindowDirectoryEntry>();pending.Enqueue(new X11WindowDirectoryEntry(root,0));
                int visited=0;
                while(pending.Count>0 && visited<MaximumVisitedWindows) {
                    var entry=pending.Dequeue();visited++;
                    using var trap=new X11ErrorTrap(display);
                    if(entry.Window!=root) {
                        int processId=ReadPid(display,trap,entry.Window,pidAtom);
                        if(processId<0) { continue; }
                        if(processId>0) {
                            var info=Describe(display,trap,root,entry.Window,processId,netNameAtom);
                            if(info!=null) { windows.Add(info); }
                            continue;
                        }
                    }
                    if(entry.Depth>=MaximumDepth) { continue; }
                    int status=X11Native.XQueryTree(display,entry.Window,out _,out _,out nint children,out uint count);
                    if(trap.TakeErrorCode()!=0 || status==0) { if(children!=0) { X11Native.XFree(children); } continue; }
                    try {
                        for(int i=0;i<count;i++) { pending.Enqueue(new X11WindowDirectoryEntry((nuint)(ulong)Marshal.ReadInt64(children,i*8),entry.Depth+1)); }
                    } finally { if(children!=0) { X11Native.XFree(children); } }
                }
            } finally { X11Native.XCloseDisplay(display); }
        }
        return windows;
    }
    /// <summary>Returns the declared PID, zero when absent, or -1 when the window vanished during listing.</summary>
    static int ReadPid(nint display,X11ErrorTrap trap,nuint window,nuint pidAtom) {
        nint property=0;
        try {
            int status=X11Native.XGetWindowProperty(display,window,pidAtom,0,1,0,CardinalAtom,out nuint type,out int format,out nuint count,out _,out property);
            if(trap.TakeErrorCode()!=0) { return -1; }
            if(status!=0 || type!=CardinalAtom || format!=32 || count!=1 || property==0) { return 0; }
            long value=Marshal.ReadInt64(property);
            return value>0 && value<=int.MaxValue ? (int)value : 0;
        } finally { if(property!=0) { X11Native.XFree(property); } }
    }
    /// <summary>Reads geometry, viewability and title of one PID-carrying InputOutput window, or null when it vanished or is input-only.</summary>
    static LinuxWindowInfo Describe(nint display,X11ErrorTrap trap,nuint root,nuint window,int processId,nuint netNameAtom) {
        int found=X11Native.XGetWindowAttributes(display,window,out var attributes);
        if(trap.TakeErrorCode()!=0 || found==0 || attributes.Class!=1) { return null; }
        X11Native.XTranslateCoordinates(display,window,root,0,0,out int x,out int y,out _);
        if(trap.TakeErrorCode()!=0) { return null; }
        string title=ReadText(display,trap,window,netNameAtom);
        if(string.IsNullOrEmpty(title)) { title=ReadText(display,trap,window,WmNameAtom); }
        return new LinuxWindowInfo((ulong)window,processId,title,x,y,attributes.Width,attributes.Height,attributes.MapState==2);
    }
    /// <summary>Reads a bounded 8-bit text property as UTF-8, returning empty when absent.</summary>
    static string ReadText(nint display,X11ErrorTrap trap,nuint window,nuint atom) {
        if(atom==0) { return ""; }
        nint property=0;
        try {
            int status=X11Native.XGetWindowProperty(display,window,atom,0,1024,0,0,out _,out int format,out nuint count,out _,out property);
            if(trap.TakeErrorCode()!=0 || status!=0 || format!=8 || property==0 || count==0) { return ""; }
            var bytes=new byte[(int)count];Marshal.Copy(property,bytes,0,bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        } finally { if(property!=0) { X11Native.XFree(property); } }
    }
}
