using System.Diagnostics;
using helengine.media.linux;
using System.Security.Cryptography;
using helengine.media;
namespace helengine.media.linux.tests;
/// <summary>Exercises actual FFmpeg decoding, exact presentation intervals and source ownership.</summary>
public sealed class LinuxVideoDecoderTests {
    /// <summary>Fixed fixture directory, containing encoded videos only and never decoded pixels.</summary>
    const string Scratch="/tmp/heldota-implementation/linux-video/fixtures";
    /// <summary>VFR intervals follow decoded neighboring PTS, including backward reads and the final frame.</summary>
    [LinuxFact] public void VariableRateReadsPreserveCoveringFrameIntervals() {
        string path=CreateVideo("vfr", "testsrc=size=16x12:rate=4:duration=1", "setpts=if(eq(N\\,0)\\,0\\,if(eq(N\\,1)\\,1\\,if(eq(N\\,2)\\,3\\,6)))");
        using var resolver=CreateResolver();using var source=resolver.Open(Reference(path,16,12,new(7,4)));
        using var first=source.ReadVideoFrame(new(3,5));Assert.Equal(new MediaTime(1,4),first.Timestamp);Assert.Equal(new MediaTime(1,2),first.Duration);
        using var boundary=source.ReadVideoFrame(new(3,4));Assert.Equal(new MediaTime(3,4),boundary.Timestamp);Assert.Equal(new MediaTime(3,4),boundary.Duration);
        using var back=source.ReadVideoFrame(new(1,10));Assert.Equal(MediaTime.Zero,back.Timestamp);Assert.Equal(new MediaTime(1,4),back.Duration);
        using var last=source.ReadVideoFrame(new(8,5));Assert.Equal(new MediaTime(3,2),last.Timestamp);Assert.Equal(new MediaTime(1,4),last.Duration);
        Assert.Equal(16*12*4,first.Surface.ReadRgba().Length);Assert.NotEqual(first.Surface.ReadRgba().ToArray(),boundary.Surface.ReadRgba().ToArray());
        Assert.Throws<InvalidDataException>(()=>source.ReadVideoFrame(new(7,4)));
    }
    /// <summary>NTSC timestamps retain their exact codec time base instead of an assumed sampling interval.</summary>
    [LinuxFact] public void FractionalFrameRateRetainsRationalTimestamp() {
        string path=CreateVideo("ntsc","testsrc=size=16x12:rate=30000/1001:duration=0.2",null);
        using var resolver=CreateResolver();using var source=resolver.Open(Reference(path,16,12,new(1001,5000)));
        using var frame=source.ReadVideoFrame(new(1,20));Assert.Equal(new MediaTime(1001,30000),frame.Timestamp);Assert.Equal(new MediaTime(1001,30000),frame.Duration);
    }
    /// <summary>Display rotation is metadata; the decoder preserves stored pixel dimensions for the consumer.</summary>
    [LinuxFact] public void RotationIsReportedWithoutAutorotatingPixels() {
        string original=CreateVideo("rotation-source","testsrc=size=16x12:rate=4:duration=1",null);string rotated=Path.Combine(Scratch,"rotation.mp4");
        Run("/usr/bin/ffmpeg",["-v","error","-display_rotation","90","-i",original,"-c","copy","-y",rotated]);
        using var resolver=CreateResolver();using var source=resolver.Open(Reference(rotated,16,12,new(1,1)));
        using var frame=source.ReadVideoFrame(MediaTime.Zero);Assert.Equal(90,frame.RotationDegrees);Assert.Equal(16,frame.Surface.Width);Assert.Equal(12,frame.Surface.Height);Assert.Equal(12,frame.DisplayWidth);
    }
    /// <summary>Pinned bytes and filesystem boundaries are checked before decoding.</summary>
    [LinuxFact] public void RejectsChangedHashEscapingPathAndSymlink() {
        string path=CreateVideo("owned","testsrc=size=16x12:rate=4:duration=1",null);using var resolver=CreateResolver();
        var reference=Reference(path,16,12,new(1,1));reference.Sha256=new string('0',64);Assert.Throws<InvalidDataException>(()=>resolver.Open(reference));
        reference.Path="../vfr.mp4";Assert.Throws<InvalidDataException>(()=>resolver.Open(reference));
        string link=Path.Combine(Scratch,"link.mp4");File.Delete(link);File.CreateSymbolicLink(link,path);
        reference=Reference(path,16,12,new(1,1));reference.Path="link.mp4";Assert.Throws<InvalidDataException>(()=>resolver.Open(reference));File.Delete(link);
    }
    /// <summary>Distinct frames sharing PTS resolve to the final covering occurrence, matching the Windows cursor.</summary>
    [LinuxFact] public void RepeatedTimestampSelectsLastDecodedOccurrence() {
        Directory.CreateDirectory(Scratch);string path=Path.Combine(Scratch,"duplicates.mkv");
        Run("/usr/bin/ffmpeg",["-v","error","-f","lavfi","-i","testsrc=size=16x12:rate=4:duration=0.75","-vf","setpts=if(lt(N\\,2)\\,0\\,2)","-fps_mode","passthrough","-c:v","ffv1","-y",path]);
        var start=new ProcessStartInfo("/usr/bin/ffmpeg"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string argument in new[]{"-v","error","-i",path,"-vf","select=eq(n\\,1)","-frames:v","1","-fps_mode","passthrough","-pix_fmt","rgba","-f","rawvideo","pipe:1"}) {start.ArgumentList.Add(argument);}
        byte[] expected=new byte[16*12*4];using(var child=Process.Start(start)) {child.StandardOutput.BaseStream.ReadExactly(expected);Assert.Equal(-1,child.StandardOutput.BaseStream.ReadByte());string error=child.StandardError.ReadToEnd();Assert.True(child.WaitForExit(10000));Assert.True(child.ExitCode==0,error);}
        using var resolver=CreateResolver();using var source=resolver.Open(Reference(path,16,12,new(3,4)));
        using var frame=source.ReadVideoFrame(new(1,10));Assert.Equal(MediaTime.Zero,frame.Timestamp);Assert.Equal(new MediaTime(1,2),frame.Duration);Assert.Equal(expected,frame.Surface.ReadRgba().ToArray());
    }
    /// <summary>Nonzero stream origins normalize both presentation timestamps and container-only duration.</summary>
    [LinuxFact] public void NonzeroOriginNormalizesSourceDurationAndFrames() {
        string original=CreateVideo("offset-source","testsrc=size=16x12:rate=30000/1001:duration=0.2",null);string path=Path.Combine(Scratch,"offset.mkv");
        Run("/usr/bin/ffmpeg",["-v","error","-i",original,"-c","copy","-output_ts_offset","5","-y",path]);
        var info=FfmpegVideoProbe.Probe(path);Assert.Equal(new MediaTime(1,5),info.Duration);Assert.Equal(5000,info.StartPts);
        using var resolver=CreateResolver();using var source=resolver.Open(Reference(path,16,12,new(1,5)));
        using var frame=source.ReadVideoFrame(new(1,20));Assert.Equal(new MediaTime(33,1000),frame.Timestamp);Assert.Equal(new MediaTime(17,500),frame.Duration);
    }
    /// <summary>The final frame duration comes from decoded metadata even when container duration overstates its end.</summary>
    [LinuxFact] public void FinalDurationUsesDecodedFrameInsteadOfContainerEstimate() {
        string original=CreateVideo("duration-source","testsrc=size=16x12:rate=4:duration=1",null);string path=Path.Combine(Scratch,"duration.mkv");
        Run("/usr/bin/ffmpeg",["-v","error","-i",original,"-c","copy","-y",path]);
        byte[] bytes=System.IO.File.ReadAllBytes(path);int offset=bytes.AsSpan().IndexOf(new byte[]{0x44,0x89,0x88});Assert.True(offset>=0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(offset+3,8),BitConverter.DoubleToInt64Bits(2000));System.IO.File.WriteAllBytes(path,bytes);
        using var resolver=CreateResolver();using var source=resolver.Open(Reference(path,16,12,new(2,1)));
        using var frame=source.ReadVideoFrame(new(4,5));Assert.Equal(new MediaTime(3,4),frame.Timestamp);Assert.Equal(new MediaTime(1,4),frame.Duration);
        Assert.Throws<InvalidDataException>(()=>source.ReadVideoFrame(new(3,2)));
    }
    /// <summary>Decoder failures include bounded diagnostics instead of exposing a raw pipe EOF.</summary>
    [LinuxFact] public void DecoderFailurePreservesBoundedDiagnostics() {
        string path=CreateVideo("decoder-error","testsrc=size=16x12:rate=4:duration=1",null);
        string script=CreateScript("error","head -c 100000 /dev/zero | tr '\\000' x >&2\nprintf 'decoder-sentinel' >&2\nexit 42\n");
        using var resolver=new LinuxMediaSourceResolver(Scratch,script,"/usr/bin/ffprobe");using var source=resolver.Open(Reference(path,16,12,new(1,1)),CancellationToken.None);
        var error=Assert.Throws<InvalidDataException>(()=>source.ReadVideoFrame(MediaTime.Zero));Assert.Contains("decoder-sentinel",error.Message);Assert.True(error.Message.Length<17000);
    }
    /// <summary>Cancellation interrupts a blocked payload and reaps its owned child before returning.</summary>
    [LinuxFact] public async Task CancelledPayloadReapsDecoder() {
        string path=CreateVideo("cancel","testsrc=size=16x12:rate=4:duration=1",null);string script=CreateScript("cancel","exec sleep 600\n");
        using var resolver=new LinuxMediaSourceResolver(Scratch,script,"/usr/bin/ffprobe");using var source=resolver.Open(Reference(path,16,12,new(1,1)),CancellationToken.None);using var cancellation=new CancellationTokenSource();
        Task<MediaVideoFrame> pending=Task.Run(()=>source.ReadVideoFrame(MediaTime.Zero,cancellation.Token));int pid=await WaitForChild("cancel");cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>await pending.WaitAsync(TimeSpan.FromSeconds(5)));AssertReaped(pid);
    }
    /// <summary>Source disposal cancels a blocked read and waits for its decoder child to exit.</summary>
    [LinuxFact] public async Task DisposalReapsActiveDecoder() {
        string path=CreateVideo("dispose","testsrc=size=16x12:rate=4:duration=1",null);string script=CreateScript("dispose","exec sleep 600\n");
        using var resolver=new LinuxMediaSourceResolver(Scratch,script,"/usr/bin/ffprobe");using var source=resolver.Open(Reference(path,16,12,new(1,1)),CancellationToken.None);
        Task<MediaVideoFrame> pending=Task.Run(()=>source.ReadVideoFrame(MediaTime.Zero,CancellationToken.None));int pid=await WaitForChild("dispose");
        await Task.Run(source.Dispose).WaitAsync(TimeSpan.FromSeconds(5));await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>await pending);AssertReaped(pid);
    }
    /// <summary>Creates only fixture-owned trusted process helpers at deterministic locations.</summary>
    static string CreateScript(string name,string body) {
        Directory.CreateDirectory(Scratch);string pid=Path.Combine(Scratch,name+".pid");File.Delete(pid);string path=Path.Combine(Scratch,name+".sh");
        File.WriteAllText(path,"#!/bin/sh\nprintf '%s' \"$$\" > '"+pid+"'\n"+body);File.SetUnixFileMode(path,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);return path;
    }
    /// <summary>Waits only for the fixture's explicit PID receipt, with a bounded startup deadline.</summary>
    static async Task<int> WaitForChild(string name) {
        string pid=Path.Combine(Scratch,name+".pid");for(int attempt=0;attempt<500;attempt++) {if(System.IO.File.Exists(pid) && int.TryParse(await System.IO.File.ReadAllTextAsync(pid),out int value)) {return value;}await Task.Delay(10);}throw new TimeoutException("Decoder fixture did not start.");
    }
    /// <summary>Verifies the test-owned child is gone, without inspecting unrelated system processes.</summary>
    static void AssertReaped(int pid) {try {using var child=Process.GetProcessById(pid);Assert.True(child.HasExited);}catch(ArgumentException) { }}
    /// <summary>Creates an actual resolver using installed trusted Linux decoder binaries.</summary>
    static IMediaSourceResolver CreateResolver()=>new LinuxMediaSourceResolver(Scratch,"/usr/bin/ffmpeg","/usr/bin/ffprobe");
    /// <summary>Constructs a pinned video reference from the exact bytes generated by this fixture.</summary>
    static MediaReference Reference(string path,int width,int height,MediaTime duration)=>new(){Id="fixture",Kind="video",Path=Path.GetFileName(path),Sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(),Width=width,Height=height,Duration=duration};
    /// <summary>Generates a deterministic compressed fixture through the installed trusted encoder.</summary>
    static string CreateVideo(string name,string input,string filter) {
        Directory.CreateDirectory(Scratch);string path=Path.Combine(Scratch,name+".mp4");var arguments=new List<string>{"-v","error","-f","lavfi","-i",input};
        if(filter!=null) {arguments.AddRange(["-vf",filter]);}arguments.AddRange(["-fps_mode","vfr","-c:v","mpeg4","-q:v","2","-y",path]);Run("/usr/bin/ffmpeg",arguments);return path;
    }
    /// <summary>Runs only a fixture-owned child and fails the test with bounded diagnostics on encoder failure.</summary>
    static void Run(string executable,IEnumerable<string> arguments) {
        var start=new ProcessStartInfo(executable){UseShellExecute=false,RedirectStandardError=true};foreach(string argument in arguments) {start.ArgumentList.Add(argument);}
        using var child=Process.Start(start);string error=child.StandardError.ReadToEnd();Assert.True(child.WaitForExit(10000));Assert.True(child.ExitCode==0,error);
    }
}
