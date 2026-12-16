using System.Numerics;
namespace helengine.media.windows;
/// <summary>Windows reference playback of the same indexed MDEC/SPU HVID bytes consumed by PS1.</summary>
public sealed class HvidMediaSource : IMediaSource {
    /// <summary>Owned immutable source lease.</summary>
    readonly OwnedMediaFile File;
    /// <summary>Validated container and independent seek metadata.</summary>
    readonly HvidFile Container;
    /// <summary>Graphics device borrowed from the playback session.</summary>
    readonly Device Device;
    /// <summary>Explicit FFmpeg executable providing the MDEC reference decoder.</summary>
    readonly string Executable;
    /// <summary>Protects stream seek operations and caches across audio and video producers.</summary>
    readonly object Gate=new();
    /// <summary>First frame in the single retained fifteen-frame decode group.</summary>
    uint GroupFirst=uint.MaxValue;
    /// <summary>One decoded group; memory does not grow with video duration.</summary>
    byte[] GroupPixels;
    /// <summary>Frame packet whose independent audio samples are currently retained.</summary>
    uint AudioFrame=uint.MaxValue;
    /// <summary>One independently decoded SPU audio packet.</summary>
    short[] AudioSamples;
    /// <summary>Tracks deterministic source lease release.</summary>
    bool Disposed;
    /// <summary>Checks pinned dimensions and HVID metadata before any reference decode or GPU allocation.</summary>
    public HvidMediaSource(OwnedMediaFile file,MediaReference reference,Device device,string ffmpegExecutable="ffmpeg") {
        ArgumentNullException.ThrowIfNull(file);ArgumentNullException.ThrowIfNull(reference);Device=device ?? throw new ArgumentNullException(nameof(device));
        if(string.IsNullOrWhiteSpace(ffmpegExecutable)) {throw new ArgumentException("A reference decoder executable is required.",nameof(ffmpegExecutable));}
        File=file;Executable=ffmpegExecutable;Container=new(file.Stream);
        if(Container.Width!=reference.Width || Container.Height!=reference.Height) {throw new InvalidDataException("HVID dimensions do not match the pinned source.");}
    }
    /// <summary>Authored display aspect numerator, available without changing the common media frame contract.</summary>
    public uint DisplayAspectNumerator => Container.DisplayAspectNumerator;
    /// <summary>Authored display aspect denominator.</summary>
    public uint DisplayAspectDenominator => Container.DisplayAspectDenominator;
    /// <summary>Exact end of valid source content on the shared audio clock.</summary>
    public MediaTime Duration => new(Container.DurationSamples,22050);
    /// <summary>Returns the frame whose sample-based presentation interval covers the exact requested instant.</summary>
    public MediaVideoFrame ReadVideoFrame(MediaTime sourceTime) {lock(Gate) {
        ObjectDisposedException.ThrowIf(Disposed,this);sourceTime.Validate();
        if(sourceTime<MediaTime.Zero || sourceTime>=Duration) {throw new InvalidDataException("Requested HVID video time is outside the source.");}
        uint frame=FindFrame((BigInteger)sourceTime.Numerator*22050,sourceTime.Denominator,false),first=frame/15*15;
        if(GroupFirst!=first) {byte[] pixels=HvidVideoDecoder.Decode(Container,first,Math.Min(15,Container.FrameCount-first),Executable);GroupPixels=pixels;GroupFirst=first;}
        int frameBytes=checked(Container.Width*Container.Height*4),offset=checked((int)(frame-first)*frameBytes);var pinned=GCHandle.Alloc(GroupPixels,GCHandleType.Pinned);Texture2D texture;
        try {
            var description=new Texture2DDescription {Width=Container.Width,Height=Container.Height,MipLevels=1,ArraySize=1,Format=Format.R8G8B8A8_UNorm,SampleDescription=new(1,0),Usage=ResourceUsage.Immutable,BindFlags=BindFlags.ShaderResource};
            texture=new Texture2D(Device,description,[new SharpDX.DataBox(IntPtr.Add(pinned.AddrOfPinnedObject(),offset),Container.Width*4,0)]);
        } finally {pinned.Free();}
        uint pts=Container.Pts(frame),end=frame+1<Container.FrameCount?Container.Pts(frame+1):Container.DurationSamples;
        return new(new(pts,22050),new(end-pts,22050),new DirectX11VideoSurface(Device,texture,false));
    }}
    /// <summary>Converts independently decoded mono samples to bounded stereo PCM using exact sample positions and linear interpolation.</summary>
    public AudioBlock ReadAudio(long sourceSampleIndex,int sampleCount,AudioFormat target) {lock(Gate) {
        ObjectDisposedException.ThrowIf(Disposed,this);ArgumentNullException.ThrowIfNull(target);
        if(sourceSampleIndex<0 || sampleCount<0 || sampleCount>65536) {throw new ArgumentOutOfRangeException(nameof(sampleCount));}
        float[] output=new float[checked(sampleCount*target.Channels)];bool silence=true;
        for(int i=0;i<sampleCount;i++) {
            BigInteger position=((BigInteger)sourceSampleIndex+i)*22050;long native=checked((long)(position/target.SampleRate));int remainder=(int)(position%target.SampleRate);
            if(native>=Container.DurationSamples) {continue;}
            float first=Sample(native),second=native+1<Container.DurationSamples?Sample(native+1):first;
            float value=(first+(second-first)*remainder/target.SampleRate)/32768f;
            for(int channel=0;channel<target.Channels;channel++) {output[i*target.Channels+channel]=value;}if(value!=0) {silence=false;}
        }
        return new(sourceSampleIndex,output,target,silence);
    }}
    /// <summary>Releases bounded caches and the owned file while returned GPU frames retain independent ownership.</summary>
    public void Dispose() {lock(Gate) {if(Disposed) {return;}Disposed=true;GroupPixels=null;AudioSamples=null;File.Dispose();}}
    /// <summary>Finds the last frame starting at or before an exact sample position.</summary>
    uint FindFrame(BigInteger numerator,long denominator,bool audio) {
        uint low=0,high=Container.FrameCount;
        while(low+1<high) {uint middle=low+(high-low)/2;uint pts=audio?Container.AudioStart(middle):Container.Pts(middle);if((BigInteger)pts*denominator<=numerator) {low=middle;}else {high=middle;}}
        return low;
    }
    /// <summary>Seeks by independent ADPCM packet and returns one valid original-rate sample.</summary>
    short Sample(long sample) {
        uint frame=FindFrame(sample,1,true);
        if(AudioFrame!=frame) {short[] decoded=HvidSpuDecoder.Decode(Container.ReadPacket(frame).Audio);AudioSamples=decoded;AudioFrame=frame;}
        return AudioSamples[checked((int)(sample-Container.AudioStart(frame)))];
    }
}
