namespace helengine.recording.linux.tests;

/// <summary>
/// Test-owned X11 window that continuously redraws a pattern encoding a frame number: the top quarter holds 16 black/white
/// blocks (bit 15 on the left) and the rest is a color derived from the number. A dedicated thread owns the connection; the
/// test can freeze drawing, unmap/map or destroy the window through thread-safe requests.
/// </summary>
sealed class AnimatedTestWindow : IDisposable {
    /// <summary>Number of bit blocks across the top band.</summary>
    internal const int Bits = 16;
    /// <summary>Fixture-owned connection, used only by the animation thread after construction.</summary>
    readonly nint Display;
    /// <summary>Graphics context for fills.</summary>
    readonly nint Gc;
    /// <summary>Animation thread.</summary>
    readonly Thread Animator;
    /// <summary>Client width.</summary>
    readonly int Width;
    /// <summary>Client height.</summary>
    readonly int Height;
    /// <summary>Set to end the animation thread.</summary>
    volatile bool Stopping;
    /// <summary>While set, nothing is drawn and the window content stays byte-identical.</summary>
    volatile bool Frozen;
    /// <summary>Requested mapping state, applied by the animation thread.</summary>
    volatile bool WantMapped = true;
    /// <summary>Set to destroy the window from the animation thread.</summary>
    volatile bool WantDestroyed;
    /// <summary>Whether the window is currently mapped (animation thread only).</summary>
    bool Mapped = true;
    /// <summary>Whether the window was destroyed (animation thread only).</summary>
    bool Destroyed;
    /// <summary>Creates, maps and starts animating a window at (0,0) of the given size with this process's PID.</summary>
    internal AnimatedTestWindow(int width, int height) {
        Width = width; Height = height;
        Display = AnimatedWindowNative.XOpenDisplay(Environment.GetEnvironmentVariable("DISPLAY"));
        Assert.NotEqual(0, Display);
        Id = (ulong)AnimatedWindowNative.XCreateSimpleWindow(Display, AnimatedWindowNative.XDefaultRootWindow(Display), 0, 0, (uint)width, (uint)height, 0, 0, 0);
        Assert.NotEqual(0ul, Id);
        nuint pidAtom = AnimatedWindowNative.XInternAtom(Display, "_NET_WM_PID", 0);
        nint storage = Marshal.AllocHGlobal(8);
        try { Marshal.WriteInt64(storage, Environment.ProcessId); AnimatedWindowNative.XChangeProperty(Display, (nuint)Id, pidAtom, 6, 32, 0, storage, 1); }
        finally { Marshal.FreeHGlobal(storage); }
        AnimatedWindowNative.XStoreName(Display, (nuint)Id, "helengine recording fixture");
        Gc = AnimatedWindowNative.XCreateGC(Display, (nuint)Id, 0, 0);
        AnimatedWindowNative.XMapWindow(Display, (nuint)Id); Draw(0); AnimatedWindowNative.XSync(Display, 0);
        Animator = new Thread(Run) { IsBackground = true, Name = "recording-fixture-animator" }; Animator.Start();
    }
    /// <summary>Fixture window identifier.</summary>
    internal ulong Id { get; }
    /// <summary>Last frame number drawn.</summary>
    internal long FrameNumber { get; private set; }
    /// <summary>Stops or resumes drawing.</summary>
    internal void Freeze(bool frozen) => Frozen = frozen;
    /// <summary>Requests unmapping or mapping the window.</summary>
    internal void SetMapped(bool mapped) => WantMapped = mapped;
    /// <summary>Requests destruction of the window.</summary>
    internal void Destroy() => WantDestroyed = true;
    /// <summary>Decodes the frame number from a gray image of the window scaled to the given size.</summary>
    internal static int DecodeFrameNumber(byte[] gray, int width, int height) {
        int value = 0, row = height / 8;
        for (int bit = 0; bit < Bits; bit++) {
            int x = (bit * width + width / 2) / Bits;
            if (gray[row * width + x] >= 128) { value |= 1 << (Bits - 1 - bit); }
        }
        return value;
    }
    /// <summary>Animation loop: applies requests and draws a new frame number roughly every two milliseconds unless frozen.</summary>
    void Run() {
        while (!Stopping) {
            if (WantDestroyed && !Destroyed) { AnimatedWindowNative.XDestroyWindow(Display, (nuint)Id); Destroyed = true; AnimatedWindowNative.XSync(Display, 0); }
            if (!Destroyed && WantMapped != Mapped) {
                if (WantMapped) { AnimatedWindowNative.XMapWindow(Display, (nuint)Id); } else { AnimatedWindowNative.XUnmapWindow(Display, (nuint)Id); }
                Mapped = WantMapped; AnimatedWindowNative.XSync(Display, 0);
            }
            if (!Destroyed && !Frozen) { FrameNumber++; Draw(FrameNumber); AnimatedWindowNative.XSync(Display, 0); }
            Thread.Sleep(2);
        }
    }
    /// <summary>Draws the background color for the number, then its 16 bit blocks.</summary>
    void Draw(long number) {
        nuint color = (nuint)((((ulong)number * 37) & 0x7f) << 16 | (((ulong)number * 101) & 0x7f) << 8 | (((ulong)number * 53) & 0x7f));
        AnimatedWindowNative.XSetForeground(Display, Gc, color);
        AnimatedWindowNative.XFillRectangle(Display, (nuint)Id, Gc, 0, Height / 4, (uint)Width, (uint)(Height - Height / 4));
        for (int bit = 0; bit < Bits; bit++) {
            int left = bit * Width / Bits, right = (bit + 1) * Width / Bits;
            AnimatedWindowNative.XSetForeground(Display, Gc, ((number >> (Bits - 1 - bit)) & 1) != 0 ? (nuint)0xffffff : 0);
            AnimatedWindowNative.XFillRectangle(Display, (nuint)Id, Gc, left, 0, (uint)(right - left), (uint)(Height / 4));
        }
    }
    /// <summary>Stops the thread, then destroys the window (if still present) and closes the connection.</summary>
    public void Dispose() {
        Stopping = true; Animator.Join();
        if (!Destroyed) { AnimatedWindowNative.XDestroyWindow(Display, (nuint)Id); }
        AnimatedWindowNative.XFreeGC(Display, Gc); AnimatedWindowNative.XSync(Display, 0); AnimatedWindowNative.XCloseDisplay(Display);
    }
}
