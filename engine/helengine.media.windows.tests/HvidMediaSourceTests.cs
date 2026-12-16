using helengine.media;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using System.Buffers.Binary;
using System.Security.Cryptography;
namespace helengine.media.windows.tests;
/// <summary>Exercises the shared PS1 fixture through the actual Windows MDEC/SPU reference cursor.</summary>
public sealed class HvidMediaSourceTests {
    /// <summary>Portable fixture location supplied by the test runner, with a test-output fixture directory as fallback.</summary>
    static string Root => Path.GetFullPath(Environment.GetEnvironmentVariable("HELENGINE_HVID_FIXTURE_DIRECTORY") ?? Path.Combine(AppContext.BaseDirectory,"hvid-fixtures"));
    /// <summary>Runner-provided scratch location; agent runs supply their exclusive MCP storage lease here.</summary>
    static string OutputRoot => Path.GetFullPath(Environment.GetEnvironmentVariable("HELENGINE_HVID_TEST_OUTPUT_DIRECTORY") ?? Root);
    /// <summary>Exact frame timing survives backward seeks, group transitions and independent source cursors.</summary>
    [Fact] public void IndexedSeeksReturnIndependentOwnedFrames() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);
        using var first=Open(device);using var second=Open(device);
        using var initial=first.ReadVideoFrame(MediaTime.Zero);byte[] initialPixels=initial.Surface.ReadRgba().ToArray();
        using var later=first.ReadVideoFrame(new(29,3));
        using var independent=second.ReadVideoFrame(MediaTime.Zero);
        using var repeated=first.ReadVideoFrame(MediaTime.Zero);
        using var boundary=first.ReadVideoFrame(new(1,1));
        Assert.Equal(MediaTime.Zero,repeated.Timestamp);Assert.Equal(new MediaTime(1,15),repeated.Duration);
        Assert.Equal(new MediaTime(1,1),boundary.Timestamp);Assert.Equal(new MediaTime(29,3),later.Timestamp);
        Assert.Equal(initialPixels,repeated.Surface.ReadRgba().ToArray());Assert.Equal(initialPixels,independent.Surface.ReadRgba().ToArray());
        Assert.True(initialPixels.Where((value,index)=>index%4!=3).Any(value=>value>32));
        Assert.All(initialPixels.Where((value,index)=>index%4==3),value=>Assert.Equal(255,value));
    }
    /// <summary>Measures complete sequential reference decode with GPU readback and sample-aligned audio rather than extrapolating from packet sizes.</summary>
    [Fact] public void SequentialPlaybackDecodesEveryFrameAndAudioInterval() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);using var source=Open(device);
        var watch=System.Diagnostics.Stopwatch.StartNew();long samples=0;
        for(int i=0;i<150;i++) {
            using var frame=source.ReadVideoFrame(new(i,15));Assert.Equal(new MediaTime(i,15),frame.Timestamp);
            Assert.Equal(256*192*4,frame.Surface.ReadRgba().Length);
            var audio=source.ReadAudio(i*1470,1470,new(22050,2));samples+=audio.SampleCount;
        }
        watch.Stop();Assert.Equal(220500,samples);
        File.WriteAllText(Path.Combine(OutputRoot,"hvid-windows-benchmark.json"),System.Text.Json.JsonSerializer.Serialize(new {Frames=150,SourceSeconds=10,DecodeSeconds=watch.Elapsed.TotalSeconds,DecodedFramesPerSecond=150/watch.Elapsed.TotalSeconds,Includes="MDEC groups of 15, GPU texture upload/readback, SPU PCM stereo reads"}));
    }
    /// <summary>Returned GPU frames own their pixels after the source file and group cache are released.</summary>
    [Fact] public void VideoFrameOutlivesSource() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);
        var source=Open(device);using var frame=source.ReadVideoFrame(MediaTime.Zero);source.Dispose();source.Dispose();
        Assert.Equal(256*192*4,frame.Surface.ReadRgba().Length);
        Assert.Throws<ObjectDisposedException>(()=>source.ReadVideoFrame(MediaTime.Zero));
    }
    /// <summary>Random reads across packet boundaries match an independent native PSX-ADPCM decoder within its predictor rounding difference.</summary>
    [Fact] public void PacketAudioSeeksMatchIndependentReferencePcm() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);using var source=Open(device);
        short[] reference=HvidReferencePcm.Read(Path.Combine(Root,"test.hvid"));
        foreach(int start in new[] {0,1450,22045,219000,1450}) {
            var block=source.ReadAudio(start,1000,new(22050,2));float[] actual=block.Samples.ToArray();
            Assert.Equal(start,block.FirstSample);Assert.Equal(1000,block.SampleCount);
            for(int i=0;i<1000;i++) {float expected=reference[start+i]/32768f;Assert.InRange(Math.Abs(expected-actual[i*2]),0,64/32768f);Assert.Equal(actual[i*2],actual[i*2+1]);}
        }
    }
    /// <summary>Rate conversion uses exact source positions and stereo duplication without losing sample origin.</summary>
    [Fact] public void AudioResamplingAndEndPaddingAreDeterministic() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);using var source=Open(device);
        var actual=source.ReadAudio(47980,128,new(48000,2));var repeated=source.ReadAudio(47980,128,new(48000,2));
        Assert.Equal(actual.Samples.ToArray(),repeated.Samples.ToArray());Assert.Equal(47980,actual.FirstSample);
        var native=source.ReadAudio(22040,100,new(22050,2)).Samples.ToArray();float[] converted=actual.Samples.ToArray();
        for(int i=0;i<128;i++) {long position=(47980L+i)*22050;int sample=(int)(position/48000)-22040;float fraction=(position%48000)/48000f;float expected=native[sample*2]+(native[(sample+1)*2]-native[sample*2])*fraction;Assert.InRange(Math.Abs(expected-converted[i*2]),0,0.000001f);Assert.Equal(converted[i*2],converted[i*2+1]);}
        var ending=source.ReadAudio(220495,12,new(22050,2)).Samples.ToArray();Assert.All(ending.Skip(10),value=>Assert.Equal(0,value));
        Assert.Throws<InvalidDataException>(()=>source.ReadVideoFrame(new(10,1)));
        Assert.Throws<InvalidDataException>(()=>source.ReadVideoFrame(new(-1,1)));
    }
    /// <summary>Header, index and payload damage fail visibly before decoding unchecked media bytes.</summary>
    [Theory]
    [InlineData("header")]
    [InlineData("index")]
    [InlineData("packet")]
    [InlineData("length")]
    public void CorruptContainerIsRejected(string damage) {
        byte[] bytes=File.ReadAllBytes(Path.Combine(Root,"test.hvid"));
        int offset=damage switch {"header"=>12,"index"=>checked((int)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(64))),"packet"=>2048+32,_=>2048+24};
        bytes[offset]^=128;string path=Path.Combine(OutputRoot,"hvid-corrupt-"+damage+".hvid");File.WriteAllBytes(path,bytes);
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);
        using var file=new OwnedMediaFile(path,new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read));
        if(damage is "header" or "index") {Assert.Throws<InvalidDataException>(()=>new HvidMediaSource(file,Reference(path),device));}
        else {using var source=new HvidMediaSource(file,Reference(path),device);Assert.Throws<InvalidDataException>(()=>source.ReadAudio(0,1,new(22050,2)));}
    }
    /// <summary>Correct checksums cannot make unsupported dimensions, an oversized rate denominator or an inexact duration acceptable.</summary>
    [Theory]
    [InlineData("width")]
    [InlineData("denominator")]
    [InlineData("duration")]
    public void UnsupportedMetadataIsRejectedDespiteValidHeaderCrc(string change) {
        byte[] bytes=File.ReadAllBytes(Path.Combine(Root,"test.hvid"));
        if(change=="width") {BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(12),336);}
        else if(change=="denominator") {BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24),1500015);BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28),100001);}
        else {BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(52),220501);}
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(92),HeaderCrc(bytes));
        string path=Path.Combine(OutputRoot,"hvid-metadata-"+change+".hvid");File.WriteAllBytes(path,bytes);
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);using var file=new OwnedMediaFile(path,new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read));
        var error=Assert.Throws<InvalidDataException>(()=>new HvidMediaSource(file,Reference(path),device));
        Assert.Contains(change=="duration"?"Inconsistent HVID":"Unsupported HVID",error.Message);
    }
    /// <summary>Recomputes the standard IEEE checksum so metadata tests exercise semantic validation after integrity checks.</summary>
    static uint HeaderCrc(byte[] bytes) {
        uint value=uint.MaxValue;for(int i=0;i<92;i++) {value^=bytes[i];for(int bit=0;bit<8;bit++) {value=(value>>1)^((value&1)==0?0:0xedb88320u);}}return ~value;
    }
    /// <summary>Resolver hash verification routes HVID assets to the reference source without changing IMediaSource.</summary>
    [Fact] public void ResolverOpensPinnedHvidBytes() {
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.BgraSupport);using var resolver=new WindowsMediaSourceResolver(Root,device);
        using var source=resolver.Open(Reference(Path.Combine(Root,"test.hvid")));Assert.IsType<HvidMediaSource>(source);
    }
    /// <summary>Opens a separate immutable file lease for every source cursor.</summary>
    static HvidMediaSource Open(Device device) {
        string path=Path.Combine(Root,"test.hvid");return new(new(path,new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)),Reference(path),device);
    }
    /// <summary>Builds a pinned reference to the fixed ten-second tool-generated HVID fixture.</summary>
    static MediaReference Reference(string path) => new() {Id="hvid",Kind="video",Path=Path.GetFileName(path),Width=256,Height=192,Duration=new(10,1),Sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant()};
}
