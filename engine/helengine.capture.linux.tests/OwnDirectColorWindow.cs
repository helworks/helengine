namespace helengine.capture.linux.tests;

/// <summary>Owns a 64x48 window on the display's 24-bit DirectColor visual with its own writable colormap, without changing focus or input.</summary>
sealed class OwnDirectColorWindow : IDisposable {
    /// <summary>DirectColor visual class.</summary>
    const int DirectColor=5;
    /// <summary>Fixture-owned connection on the explicit isolated DISPLAY.</summary>
    readonly nint Display;
    /// <summary>Writable fixture colormap.</summary>
    readonly nuint Colormap;
    /// <summary>Creates, colors and maps the window; fails when the display offers no 24-bit DirectColor visual.</summary>
    internal OwnDirectColorWindow() {
        Display=X11Native.XOpenDisplay(Environment.GetEnvironmentVariable("DISPLAY"));
        Assert.NotEqual(0,Display);
        nuint root=OwnX11WindowNative.XDefaultRootWindow(Display);
        Assert.True(OwnDirectColorWindowNative.XMatchVisualInfo(Display,0,24,DirectColor,out var visual)!=0,"The isolated display offers no 24-bit DirectColor visual.");
        Colormap=OwnDirectColorWindowNative.XCreateColormap(Display,root,visual.Visual,1);
        var attributes=new OwnWindowAttributes{BackgroundPixel=0,BorderPixel=0,Colormap=Colormap};
        Id=(ulong)OwnDirectColorWindowNative.XCreateWindow(Display,root,10,10,64,48,0,24,1,visual.Visual,(1<<1)|(1<<3)|(1<<13),ref attributes);
        Assert.NotEqual(0ul,Id);
        nuint pidAtom=X11Native.XInternAtom(Display,"_NET_WM_PID",0);
        nint storage=Marshal.AllocHGlobal(8);
        try { Marshal.WriteInt64(storage,Environment.ProcessId);OwnX11WindowNative.XChangeProperty(Display,(nuint)Id,pidAtom,6,32,0,storage,1); }
        finally { Marshal.FreeHGlobal(storage); }
        OwnX11WindowNative.XMapWindow(Display,(nuint)Id);X11Native.XSync(Display,0);
    }
    /// <summary>Fixture window identifier.</summary>
    internal ulong Id {get;}
    /// <summary>Writes all 256 entries of each channel ramp from the given functions.</summary>
    internal void StoreRamps(Func<int,int> red,Func<int,int> green,Func<int,int> blue) {
        var colors=new X11Color[256];
        for(int i=0;i<256;i++) {
            colors[i]=new X11Color{Pixel=(nuint)((i<<16)|(i<<8)|i),Red=(ushort)(red(i)*257),Green=(ushort)(green(i)*257),Blue=(ushort)(blue(i)*257),Flags=7};
        }
        OwnDirectColorWindowNative.XStoreColors(Display,Colormap,colors,colors.Length);X11Native.XSync(Display,0);
    }
    /// <summary>Fills the window with a raw DirectColor pixel value (channel indices, not intensities).</summary>
    internal void Paint(int redIndex,int greenIndex,int blueIndex) {
        OwnX11WindowNative.XSetWindowBackground(Display,(nuint)Id,(nuint)((redIndex<<16)|(greenIndex<<8)|blueIndex));
        OwnX11WindowNative.XClearWindow(Display,(nuint)Id);X11Native.XSync(Display,0);
    }
    /// <summary>Destroys the window, frees its colormap and closes the connection.</summary>
    public void Dispose() {
        OwnX11WindowNative.XDestroyWindow(Display,(nuint)Id);OwnDirectColorWindowNative.XFreeColormap(Display,Colormap);
        X11Native.XSync(Display,0);X11Native.XCloseDisplay(Display);
    }
}
