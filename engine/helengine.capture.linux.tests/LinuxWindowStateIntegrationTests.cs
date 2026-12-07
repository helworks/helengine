namespace helengine.capture.linux.tests;

/// <summary>Verifies failure classification, explicit display selection and client listing against test-owned windows on an opted-in isolated display.</summary>
public sealed class LinuxWindowStateIntegrationTests {
    /// <summary>A healthy window is viewable; unmapping, resizing, identity changes and destruction are each reported distinctly.</summary>
    [LinuxCaptureFact] public void ClassifiesWindowChangesWithoutThrowing() {
        using(var target=new OwnX11Window(0xff0000)) {
            using var capture=new LinuxWindowCapture(target.Id,Environment.ProcessId);
            Assert.Equal(LinuxWindowState.Viewable,capture.QueryState());
            target.Unmap();Assert.Equal(LinuxWindowState.Unmapped,capture.QueryState());
        }
        using(var target=new OwnX11Window(0xff0000)) {
            using var capture=new LinuxWindowCapture(target.Id,Environment.ProcessId);
            target.Resize();Assert.Equal(LinuxWindowState.Resized,capture.QueryState());
        }
        using(var target=new OwnX11Window(0xff0000)) {
            using var capture=new LinuxWindowCapture(target.Id,Environment.ProcessId);
            target.SetPid(Environment.ProcessId+1);Assert.Equal(LinuxWindowState.IdentityChanged,capture.QueryState());
        }
        using(var target=new OwnX11Window(0xff0000)) {
            using var capture=new LinuxWindowCapture(target.Id,Environment.ProcessId);
            target.Destroy();Assert.Equal(LinuxWindowState.Destroyed,capture.QueryState());
            Assert.Throws<InvalidOperationException>(()=>capture.Capture(MediaTime.Zero,new(1,60)));
            Assert.Equal(LinuxWindowState.Destroyed,capture.QueryState());
        }
    }
    /// <summary>The explicit display overload captures the same window as the environment overload.</summary>
    [LinuxCaptureFact] public void OpensExplicitDisplay() {
        using var target=new OwnX11Window(0x00ff00);
        using var capture=new LinuxWindowCapture(target.Id,Environment.ProcessId,Environment.GetEnvironmentVariable("DISPLAY"));
        using var frame=capture.Capture(MediaTime.Zero,new(1,60));
        var pixels=frame.Surface.ReadRgba().Span;
        Assert.Equal(0,pixels[0]);Assert.Equal(255,pixels[1]);Assert.Equal(0,pixels[2]);
        Assert.Throws<InvalidOperationException>(()=>new LinuxWindowCapture(target.Id,Environment.ProcessId,":12345"));
    }
    /// <summary>Listing reports the owned window's identity, title, geometry and viewability, and drops it once destroyed.</summary>
    [LinuxCaptureFact] public void ListsOwnedClientWindow() {
        string display=Environment.GetEnvironmentVariable("DISPLAY");
        using var target=new OwnX11Window(0x0000ff);
        target.SetTitle("helengine capture listing fixture");
        var listed=X11WindowDirectory.ListClientWindows(display).Single(window=>window.WindowId==target.Id);
        Assert.Equal(Environment.ProcessId,listed.ProcessId);Assert.Equal("helengine capture listing fixture",listed.Title);
        Assert.Equal(64,listed.Width);Assert.Equal(48,listed.Height);Assert.Equal(10,listed.X);Assert.Equal(10,listed.Y);Assert.True(listed.IsViewable);
        target.Unmap();
        Assert.False(X11WindowDirectory.ListClientWindows(display).Single(window=>window.WindowId==target.Id).IsViewable);
        ulong id=target.Id;target.Destroy();
        Assert.DoesNotContain(X11WindowDirectory.ListClientWindows(display),window=>window.WindowId==id);
    }
}
