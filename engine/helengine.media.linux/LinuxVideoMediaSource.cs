using System.Globalization;
using helengine.media;
namespace helengine.media.linux;
/// <summary>Reads independent, exact-PTS Linux video samples through owned FFprobe and FFmpeg children.</summary>
public sealed class LinuxVideoMediaSource : IMediaSource {
    /// <summary>Verified file descriptor held for the entire source lifetime.</summary>
    readonly FileStream File;
    /// <summary>Descriptor path keeps pathname replacement from substituting another source after hashing.</summary>
    readonly string DescriptorPath;
    /// <summary>Trusted installed decoder executable.</summary>
    readonly string Ffmpeg;
    /// <summary>Trusted installed timestamp inspection executable.</summary>
    readonly string Ffprobe;
    /// <summary>Primary stream geometry, exact time base, duration and orientation.</summary>
    readonly FfmpegVideoInfo Info;
    /// <summary>Cancels and reaps children immediately when the source is disposed.</summary>
    readonly CancellationTokenSource Lifetime=new();
    /// <summary>Rejects simultaneous readers instead of retaining a queue of frame requests.</summary>
    readonly SemaphoreSlim Reader=new(1,1);
    /// <summary>Prevents reads following disposal.</summary>
    bool Disposed;
    /// <summary>Accepts only an already verified descriptor and matching probed stream metadata.</summary>
    internal LinuxVideoMediaSource(FileStream file,string descriptorPath,FfmpegVideoInfo info,string ffmpeg,string ffprobe) {File=file;DescriptorPath=descriptorPath;Info=info;Ffmpeg=ffmpeg;Ffprobe=ffprobe;}
    /// <summary>Returns the last actual presentation frame at or before a normalized source instant.</summary>
    public MediaVideoFrame ReadVideoFrame(MediaTime sourceTime)=>ReadVideoFrame(sourceTime,CancellationToken.None);
    /// <summary>Reads one bounded sample with cancellation propagated to both owned decoder children.</summary>
    public MediaVideoFrame ReadVideoFrame(MediaTime sourceTime,CancellationToken token) {
        ObjectDisposedException.ThrowIf(Disposed,this);sourceTime.Validate();token.ThrowIfCancellationRequested();
        if(sourceTime<MediaTime.Zero || sourceTime>=Info.Duration) {throw new InvalidDataException("Requested video time is outside the source.");}
        if(!Reader.Wait(0,token)) {throw new InvalidOperationException("Concurrent video reads are not supported.");}
        try {return ReadAsync(sourceTime,token).GetAwaiter().GetResult();}finally {Reader.Release();}
    }
    /// <summary>Rejects audio explicitly; this Linux backend currently provides video samples only.</summary>
    public AudioBlock ReadAudio(long sourceSampleIndex,int sampleCount,AudioFormat target)=>throw new NotSupportedException("Linux video decoding does not yet expose PCM audio.");
    /// <summary>Cancels children and closes the verified descriptor after the in-flight sample is reaped.</summary>
    public void Dispose() {if(Disposed) {return;}Disposed=true;Lifetime.Cancel();Reader.Wait();try {File.Dispose();Lifetime.Dispose();}finally {Reader.Release();}}
    /// <summary>Finds the covering frame using decoded timestamps, then decodes only its original integer PTS.</summary>
    async Task<MediaVideoFrame> ReadAsync(MediaTime sourceTime,CancellationToken token) {
        long selected=long.MinValue,selectedDuration=0;int matchingFrames=0;bool hasNext=false;MediaTime next=Info.Duration;MediaTime scanStart=sourceTime>new MediaTime(1,1)?sourceTime-new MediaTime(1,1):MediaTime.Zero;
        using(var probe=new FfmpegDecodeProcess(Ffprobe,["-v","error","-select_streams","v:0","-read_intervals",Seconds(scanStart+new MediaTime(Info.StartPts,1)*Info.TimeBase)+"%","-show_frames","-show_entries","frame=best_effort_timestamp,duration,pkt_duration","-of","compact=p=0:nk=0",DescriptorPath],token,Lifetime.Token,TimeSpan.FromSeconds(30))) {
            string line;
            while((line=await probe.ReadLineAsync())!=null) {
                if(!line.StartsWith("best_effort_timestamp=",StringComparison.Ordinal)) {continue;}long pts=TimestampField(line,"best_effort_timestamp",long.MinValue);
                if(pts==long.MinValue) {throw new InvalidDataException("Decoded frame has no usable presentation timestamp.");}
                var timestamp=new MediaTime(checked(pts-Info.StartPts),1)*Info.TimeBase;
                if(timestamp>sourceTime) {next=timestamp;hasNext=true;break;}matchingFrames=pts==selected?checked(matchingFrames+1):1;selected=pts;selectedDuration=TimestampField(line,"duration",0);
                if(selectedDuration<=0) {selectedDuration=TimestampField(line,"pkt_duration",0);}
            }
            if(line==null) {await probe.CompleteAsync();}
        }
        if(selected==long.MinValue) {throw new InvalidDataException("Video source has no covering frame at the requested instant.");}
        MediaTime actual=new MediaTime(checked(selected-Info.StartPts),1)*Info.TimeBase;MediaTime duration=hasNext?next-actual:new MediaTime(selectedDuration,1)*Info.TimeBase;
        if(duration<=MediaTime.Zero || sourceTime>=actual+duration) {throw new InvalidDataException("Decoded frame has no covering positive presentation interval.");}
        MediaTime seek=actual>new MediaTime(1,1)?actual-new MediaTime(1,1):MediaTime.Zero;
        using var decoder=new FfmpegDecodeProcess(Ffmpeg,["-v","error","-nostdin","-ss",Seconds(seek),"-copyts","-noautorotate","-i",DescriptorPath,"-map","0:v:0","-an","-sn","-dn","-vf","select=eq(pts\\,"+selected.ToString(CultureInfo.InvariantCulture)+")","-frames:v",matchingFrames.ToString(CultureInfo.InvariantCulture),"-fps_mode","passthrough","-pix_fmt","rgba","-f","rawvideo","pipe:1"],token,Lifetime.Token,TimeSpan.FromSeconds(30));
        byte[] pixels=new byte[checked(Info.Width*Info.Height*4)];
        try {for(int occurrence=0;occurrence<matchingFrames;occurrence++) {await decoder.Output.ReadExactlyAsync(pixels,decoder.Token);}}
        catch(EndOfStreamException error) {await decoder.CompleteAsync();throw new InvalidDataException("Decoder returned an incomplete RGBA frame.",error);}
        byte[] extra=new byte[1];if(await decoder.Output.ReadAsync(extra,decoder.Token)!=0) {throw new InvalidDataException("Decoder exceeded the requested bounded RGBA output.");}
        await decoder.CompleteAsync();return new(actual,duration,new LinuxRgbaVideoSurface(Info.Width,Info.Height,pixels),Info.RotationDegrees);
    }
    /// <summary>Reads an integer field from bounded FFprobe output without converting codec ticks to floating point.</summary>
    static long TimestampField(string line,string name,long missing) {
        foreach(string field in line.Split('|')) {if(field.StartsWith(name+"=",StringComparison.Ordinal) && long.TryParse(field.AsSpan(name.Length+1),NumberStyles.Integer,CultureInfo.InvariantCulture,out long value)) {return value;}}return missing;
    }
    /// <summary>Formats only seek hints as decimal seconds; frame identity and selection retain exact integer PTS.</summary>
    static string Seconds(MediaTime time)=>((decimal)time.Numerator/time.Denominator).ToString("0.##################",CultureInfo.InvariantCulture);
}
