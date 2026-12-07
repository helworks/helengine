using System.Globalization;
namespace helengine.recording.linux;

/// <summary>Builds the exact FFmpeg/FFprobe argument lists for raw RGBA stdin to silent CFR60 HEVC MP4, without any shell interpolation.</summary>
static class FfmpegRecordingArguments {
    /// <summary>NVIDIA hardware HEVC encoder.</summary>
    internal const string NvidiaEncoder = "hevc_nvenc";
    /// <summary>Software HEVC encoder used when NVENC is unavailable or not wanted.</summary>
    internal const string SoftwareEncoder = "libx265";
    /// <summary>Fastest x265 preset: the software fallback must keep 60 FPS in real time (measured ~80 FPS at 1280x720 on a loaded 16-core host).</summary>
    internal const string SoftwarePreset = "ultrafast";
    /// <summary>Builds the long-running encoder command writing the MP4 work file.</summary>
    internal static List<string> BuildEncode(RecordingEncoderSettings settings) {
        var arguments = BuildCommon(settings);
        arguments.AddRange(["-movflags", "+faststart", "-video_track_timescale", "60000", "-f", "mp4", settings.WorkPath]);
        return arguments;
    }
    /// <summary>Builds a one-frame preflight that really opens the encoder session at the output size and discards the result.</summary>
    internal static List<string> BuildProbe(RecordingEncoderSettings settings) {
        var arguments = BuildCommon(settings);
        arguments.AddRange(["-frames:v", "1", "-f", "null", "-"]);
        return arguments;
    }
    /// <summary>Builds the FFprobe demux-only count of the finalized stream's video packets and codec.</summary>
    internal static List<string> BuildVerify(string path) => ["-v", "error", "-select_streams", "v:0", "-count_packets", "-show_entries", "stream=codec_name,nb_read_packets", "-of", "default=noprint_wrappers=1", path];
    /// <summary>Shared input, filter, codec and color tagging arguments.</summary>
    static List<string> BuildCommon(RecordingEncoderSettings settings) {
        if (settings.EncoderName is not (NvidiaEncoder or SoftwareEncoder)) { throw new ArgumentException("Encoder must be hevc_nvenc or libx265.", nameof(settings)); }
        if (settings.SourceWidth <= 0 || settings.SourceHeight <= 0) { throw new ArgumentOutOfRangeException(nameof(settings), "Positive source dimensions are required."); }
        string size = Text(settings.SourceWidth) + "x" + Text(settings.SourceHeight);
        string pad = settings.OutputWidth != settings.SourceWidth || settings.OutputHeight != settings.SourceHeight
            ? "pad=" + Text(settings.OutputWidth) + ":" + Text(settings.OutputHeight) + ":0:0:color=black," : "";
        var arguments = new List<string> { "-hide_banner", "-loglevel", "error", "-nostdin", "-y",
            "-f", "rawvideo", "-pixel_format", "rgba", "-video_size", size, "-framerate", "60/1", "-i", "pipe:0",
            "-map", "0:v:0", "-an", "-sn", "-dn",
            "-vf", pad + "scale=in_range=full:out_range=limited:out_color_matrix=bt709,format=yuv420p,setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709",
            "-c:v", settings.EncoderName };
        if (settings.EncoderName == NvidiaEncoder) {
            arguments.AddRange(["-preset", "p5", "-tune", "hq", "-rc", "vbr", "-rc-lookahead", "0", "-no-scenecut", "1"]);
        } else {
            arguments.AddRange(["-preset", SoftwarePreset, "-x265-params", "keyint=120:min-keyint=120:scenecut=0:bframes=0:open-gop=0:colorprim=bt709:transfer=bt709:colormatrix=bt709:range=limited:log-level=error"]);
        }
        arguments.AddRange(["-profile:v", "main", "-pix_fmt", "yuv420p", "-tag:v", "hvc1", "-r", "60/1", "-fps_mode", "cfr",
            "-b:v", Text(settings.Bitrate), "-maxrate", Text(settings.MaxBitrate), "-bufsize", Text(checked(settings.MaxBitrate * 2)), "-g", "120", "-bf", "0",
            "-color_range", "tv", "-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709"]);
        return arguments;
    }
    /// <summary>Formats an integer without culture-specific separators.</summary>
    static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
