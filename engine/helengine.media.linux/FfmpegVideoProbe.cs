using System.Globalization;
using System.Text.Json;
using helengine.media;
namespace helengine.media.linux;
/// <summary>Inspects local primary video without loading decoded pixels or an entire frame index.</summary>
public static class FfmpegVideoProbe {
    /// <summary>Probes stream metadata through a trusted installed binary with bounded output and cancellation.</summary>
    public static FfmpegVideoInfo Probe(string path,string ffprobeExecutable="/usr/bin/ffprobe",CancellationToken token=default) {
        using var process=new FfmpegDecodeProcess(ffprobeExecutable,["-v","error","-select_streams","v:0","-show_entries","stream=width,height,time_base,start_pts,duration_ts:stream_side_data=rotation:format=duration","-of","json",Path.GetFullPath(path)],token,CancellationToken.None,TimeSpan.FromSeconds(30));
        using var json=JsonDocument.Parse(process.ReadMetadataAsync().GetAwaiter().GetResult());var streams=json.RootElement.GetProperty("streams");
        if(streams.GetArrayLength()!=1) {throw new InvalidDataException("A primary video stream is required.");}var stream=streams[0];
        var info=new FfmpegVideoInfo {Width=stream.GetProperty("width").GetInt32(),Height=stream.GetProperty("height").GetInt32(),TimeBase=ParseRational(stream.GetProperty("time_base").GetString()),StartPts=stream.TryGetProperty("start_pts",out var start)?start.GetInt64():0};
        if(info.Width<=0 || info.Height<=0 || (long)info.Width*info.Height*4>128*1024*1024 || info.TimeBase<=MediaTime.Zero) {throw new InvalidDataException("Video geometry or time base exceeds supported bounds.");}
        if(stream.TryGetProperty("duration_ts",out var duration)) {info.Duration=new MediaTime(duration.GetInt64(),1)*info.TimeBase;}
        else {info.Duration=ParseDecimal(json.RootElement.GetProperty("format").GetProperty("duration").GetString())-new MediaTime(info.StartPts,1)*info.TimeBase;}
        if(info.Duration<=MediaTime.Zero) {throw new InvalidDataException("A positive finite source duration is required.");}
        if(stream.TryGetProperty("side_data_list",out var sideData)) {
            foreach(var entry in sideData.EnumerateArray()) {
                if(!entry.TryGetProperty("rotation",out var rotation)) {continue;}int angle=rotation.GetInt32();info.RotationDegrees=((angle%360)+360)%360;
                if(info.RotationDegrees is not (0 or 90 or 180 or 270)) {throw new InvalidDataException("Video display rotation must be a multiple of ninety degrees.");}
            }
        }
        return info;
    }
    /// <summary>Parses FFprobe's exact codec time base without a floating point conversion.</summary>
    static MediaTime ParseRational(string value) {string[] parts=value.Split('/');if(parts.Length!=2) {throw new InvalidDataException("Invalid video time base.");}return new(long.Parse(parts[0],CultureInfo.InvariantCulture),long.Parse(parts[1],CultureInfo.InvariantCulture));}
    /// <summary>Parses finite decimal metadata as an exact rational, preserving FFprobe's declared precision.</summary>
    static MediaTime ParseDecimal(string value) {
        decimal seconds=decimal.Parse(value,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture);int scale=(decimal.GetBits(seconds)[3]>>16)&255;
        long denominator=1;for(int index=0;index<scale;index++) {denominator=checked(denominator*10);}return new(checked((long)(seconds*denominator)),denominator);
    }
}
