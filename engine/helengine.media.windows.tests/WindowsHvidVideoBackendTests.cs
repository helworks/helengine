using helengine.media;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
namespace helengine.media.windows.tests;
/// <summary>Tests effective scene video controls, real decoder pictures and real decoded PCM with silent output.</summary>
public sealed class WindowsHvidVideoBackendTests {
    /// <summary>Portable fixture root supplied by the runner or deployed alongside test output.</summary>
    static string Root => Path.GetFullPath(Environment.GetEnvironmentVariable("HELENGINE_HVID_FIXTURE_DIRECTORY") ?? Path.Combine(AppContext.BaseDirectory,"hvid-fixtures"));
    /// <summary>Scene controls advance on consumed sound, preserve seek generations and apply gain to actual PCM.</summary>
    [Fact] public void ScenePlayerUsesConsumedAudioAndIndependentPictures() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);var output=new HvidTestAudioOutput();using var backend=new WindowsHvidVideoBackend(Root,device,output);var player=new VideoPlayer(backend);
        player.Open("test.hvid");Assert.Equal(VideoPlaybackState.Ready,player.State);Assert.Equal(10,player.Duration);Assert.Null(backend.CurrentFrame);
        player.SetVolume(0);player.Play();output.Advance(1470);player.Update();Assert.Equal(1f/15,player.CurrentTime);Assert.Equal(1,backend.Telemetry.CurrentFrame);Assert.All(output.LastBlock.Samples.ToArray(),value=>Assert.Equal(0,value));Assert.NotNull(backend.CurrentFrame);
        player.Pause();output.Advance(1470);Assert.Equal(1f/15,player.CurrentTime);Assert.Equal(VideoPlaybackState.Paused,player.State);
        long previousGeneration=output.Generation;player.Seek(2);Assert.Equal(2,player.CurrentTime);Assert.Equal(VideoPlaybackState.Paused,player.State);Assert.Equal(0,output.ReadGeneration(previousGeneration).SampleCount);
        player.SetVolume(1);player.Resume();output.Advance(1470);player.Update();Assert.True(output.LastBlock.Samples.ToArray().Any(value=>Math.Abs(value)>.01));Assert.InRange(player.CurrentTime,2.06f,2.07f);
        player.Stop();Assert.Equal(VideoPlaybackState.Stopped,player.State);Assert.Equal(0,player.CurrentTime);Assert.Null(backend.CurrentFrame);
    }
    /// <summary>Natural completion fires exactly once, while an automatic loop stays Playing at sample zero.</summary>
    [Fact] public void CompletionAndLoopingFollowRealPcmEnd() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);var output=new HvidTestAudioOutput();using var backend=new WindowsHvidVideoBackend(Root,device,output);var player=new VideoPlayer(backend);int finished=0;player.OnFinished+=()=>finished++;
        player.Open("test.hvid");player.Play();output.Advance(220500);player.Update();player.Update();Assert.Equal(VideoPlaybackState.Finished,player.State);Assert.Equal(1,finished);Assert.Equal(10,player.CurrentTime);
        player.SetLoop(true);player.Play();output.Advance(220500);player.Update();Assert.Equal(VideoPlaybackState.Playing,player.State);Assert.Equal(0,player.CurrentTime);Assert.Equal(1,finished);
    }
    /// <summary>GPU fullscreen composition draws real source pixels and centered black borders without a window.</summary>
    [Fact] public void PresenterDrawsAspectPreservingVideoIntoOffscreenTarget() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);var output=new HvidTestAudioOutput();using var backend=new WindowsHvidVideoBackend(Root,device,output);backend.Open("test.hvid");backend.Play();
        using var presenter=new WindowsHvidVideoPresenter(device);var description=new Texture2DDescription {Width=64,Height=64,MipLevels=1,ArraySize=1,Format=SharpDX.DXGI.Format.R8G8B8A8_UNorm,SampleDescription=new(1,0),Usage=ResourceUsage.Default,BindFlags=BindFlags.RenderTarget};
        using var texture=new Texture2D(device,description);using var target=new RenderTargetView(device,texture);presenter.Present(backend.CurrentFrame,4,3,target,64,64);
        System.Runtime.InteropServices.Marshal.AddRef(texture.NativePointer);using var surface=new DirectX11VideoSurface(device,new Texture2D(texture.NativePointer),false);byte[] pixels=surface.ReadRgba().ToArray();
        Assert.All(pixels.Take(64*8*4).Where((value,index)=>index%4!=3),value=>Assert.Equal(0,value));
        Assert.True(pixels.Skip(64*8*4).Take(64*48*4).Where((value,index)=>index%4!=3).Any(value=>value>32));
        Assert.All(pixels.Skip(64*56*4).Where((value,index)=>index%4!=3),value=>Assert.Equal(0,value));
    }
    /// <summary>Ordinary Windows input stays unchanged while any input with authored HVID assets enables the reference backend.</summary>
    [Fact] public void BackendRegistrationDependsOnInputAssets() {
        string outputRoot=Path.GetFullPath(Environment.GetEnvironmentVariable("HELENGINE_HVID_TEST_OUTPUT_DIRECTORY") ?? Root);
        string ordinary=Path.Combine(outputRoot,"ordinary-content"),video=Path.Combine(outputRoot,"hvid-content");
        Directory.CreateDirectory(Path.Combine(ordinary,"assets","images"));Directory.CreateDirectory(Path.Combine(video,"assets","videos","ps1"));
        File.WriteAllBytes(Path.Combine(ordinary,"assets","images","image.bin"),[1]);
        File.WriteAllBytes(Path.Combine(video,"assets","videos","ps1","TEST.hvid"),[1]);
        Assert.False(WindowsHvidVideoBackend.HasHvidAssets(ordinary));Assert.True(WindowsHvidVideoBackend.HasHvidAssets(video));
    }
    /// <summary>Windows junctions cannot redirect an otherwise root-contained video path to another directory.</summary>
    [Fact] public void JunctionCannotEscapeAuthorizedContentRoot() {
        string outputRoot=Path.GetFullPath(Environment.GetEnvironmentVariable("HELENGINE_HVID_TEST_OUTPUT_DIRECTORY") ?? Root);
        string content=Path.Combine(outputRoot,"reparse-content"),outside=Path.Combine(outputRoot,"reparse-outside"),link=Path.Combine(content,"linked");
        Directory.CreateDirectory(content);Directory.CreateDirectory(outside);File.WriteAllBytes(Path.Combine(outside,"outside.hvid"),[1]);
        if(!Directory.Exists(link)) {
            var start=new System.Diagnostics.ProcessStartInfo("powershell.exe") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(string argument in new[] {"-NoProfile","-NonInteractive","-Command","New-Item -ItemType Junction -Path $env:HVID_JUNCTION_LINK -Target $env:HVID_JUNCTION_TARGET -ErrorAction Stop | Out-Null"}) {start.ArgumentList.Add(argument);}
            start.Environment["HVID_JUNCTION_LINK"]=link;start.Environment["HVID_JUNCTION_TARGET"]=outside;
            using var process=System.Diagnostics.Process.Start(start) ?? throw new IOException("Unable to create the junction test fixture.");
            Task<string> error=process.StandardError.ReadToEndAsync();Task<string> output=process.StandardOutput.ReadToEndAsync();
            if(!process.WaitForExit(10000)) {process.Kill(true);throw new TimeoutException("Junction fixture creation timed out.");}
            Assert.True(process.ExitCode==0,error.GetAwaiter().GetResult());output.GetAwaiter().GetResult();
        }
        Assert.Throws<InvalidDataException>(()=>WindowsHvidVideoBackend.ResolvePath(content,"linked/outside.hvid"));
    }
    /// <summary>ISO names from unrelated projects and one-to-three-character staged variants resolve without demo-specific engine rules.</summary>
    [Theory]
    [InlineData("V320B.HVD","V320B.hvid")]
    [InlineData("WIDE.LOW","WIDE.low.hvid")]
    [InlineData("INTRO.HVD","INTRO.hvid")]
    [InlineData("LOGO.HI2","LOGO.hi2.hvid")]
    [InlineData("TITLE_1.Q","TITLE_1.q.hvid")]
    public void PortableIsoNamesAndVariantsResolve(string isoName,string assetName) {
        Assert.Equal(Path.Combine(Root,"assets","videos","ps1",assetName),WindowsHvidVideoBackend.ResolvePath(Root,isoName));
    }
    /// <summary>Disc-style demo names map to desktop assets without allowing content-root traversal.</summary>
    [Fact] public void DemoAliasesAndFailuresAreExplicit() {
        Assert.Equal(Path.Combine(Root,"assets","videos","ps1","TEST.hvid"),WindowsHvidVideoBackend.ResolvePath(Root,"TEST.HVD"));
        Assert.Equal(Path.Combine(Root,"assets","videos","ps1","TEST.low.hvid"),WindowsHvidVideoBackend.ResolvePath(Root,"TEST.LOW"));
        Assert.Throws<InvalidDataException>(()=>WindowsHvidVideoBackend.ResolvePath(Root,"../outside.hvid"));
        Assert.Throws<InvalidDataException>(()=>WindowsHvidVideoBackend.ResolvePath(Root,Path.Combine(Root,"test.hvid")));
        Assert.Throws<InvalidDataException>(()=>WindowsHvidVideoBackend.ResolvePath(Root,"test.hvid:alternate"));
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);using var backend=new WindowsHvidVideoBackend(Root,device,new HvidTestAudioOutput());backend.Open("missing-file.hvid");Assert.Equal(VideoPlaybackState.Faulted,backend.State);Assert.NotEmpty(backend.Error);
    }
}
