namespace helengine.capture.linux.tests;

/// <summary>Captures a test-owned DirectColor window on an opted-in isolated display and checks colormap-mapped pixels.</summary>
public sealed class LinuxDirectColorIntegrationTests {
    /// <summary>Raw channel indices are shown through the window's ramps, and a ramp change is visible on the next capture.</summary>
    [LinuxCaptureFact] public void MapsDirectColorPixelsThroughTheLiveColormap() {
        using var target=new OwnDirectColorWindow();
        target.StoreRamps(i=>255-i,i=>i/2,i=>i);
        target.Paint(10,200,77);
        using var capture=new LinuxWindowCapture(target.Id,Environment.ProcessId);
        using(var first=capture.Capture(MediaTime.Zero,new(1,60))) { AssertSolid(first,[245,100,77,255]); }
        target.StoreRamps(i=>i,i=>i,i=>255-i);
        using(var second=capture.Capture(new(1,60),new(1,60))) { AssertSolid(second,[10,200,178,255]); }
        Assert.Equal(LinuxWindowState.Viewable,capture.QueryState());
    }
    /// <summary>Checks every client pixel of the 64x48 fixture.</summary>
    static void AssertSolid(MediaVideoFrame frame,byte[] rgba) {
        var pixels=frame.Surface.ReadRgba().Span;
        Assert.Equal(64*48*4,pixels.Length);
        for(int i=0;i<pixels.Length;i++) { Assert.Equal(rgba[i%4],pixels[i]); }
    }
}
