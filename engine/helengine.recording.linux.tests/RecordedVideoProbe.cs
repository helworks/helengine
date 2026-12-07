using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
namespace helengine.recording.linux.tests;

/// <summary>Independent validation helpers that run the installed FFprobe/FFmpeg on a recorded file.</summary>
static class RecordedVideoProbe {
    /// <summary>Reads stream facts with a full decode frame count.</summary>
    internal static async Task<RecordedVideoInfo> ProbeAsync(string path) {
        string json = Encoding(await RunAsync("/usr/bin/ffprobe", ["-v", "error", "-count_frames", "-show_streams", "-of", "json", path]));
        using var document = JsonDocument.Parse(json);
        var streams = document.RootElement.GetProperty("streams").EnumerateArray().ToList();
        var video = streams.Single(stream => stream.GetProperty("codec_type").GetString() == "video");
        return new RecordedVideoInfo {
            Codec = video.GetProperty("codec_name").GetString(), Tag = video.GetProperty("codec_tag_string").GetString(),
            AverageFrameRate = video.GetProperty("avg_frame_rate").GetString(), RealFrameRate = video.GetProperty("r_frame_rate").GetString(),
            Frames = long.Parse(video.GetProperty("nb_read_frames").GetString(), CultureInfo.InvariantCulture),
            Duration = double.Parse(video.GetProperty("duration").GetString(), CultureInfo.InvariantCulture),
            Width = video.GetProperty("width").GetInt32(), Height = video.GetProperty("height").GetInt32(), PixelFormat = video.GetProperty("pix_fmt").GetString(),
            HasAudio = streams.Any(stream => stream.GetProperty("codec_type").GetString() == "audio")
        };
    }
    /// <summary>Returns the MD5 of every decoded frame in order (FFmpeg framemd5 muxer).</summary>
    internal static async Task<List<string>> FrameHashesAsync(string path) {
        string text = Encoding(await RunAsync("/usr/bin/ffmpeg", ["-v", "error", "-i", path, "-map", "0:v:0", "-f", "framemd5", "-"]));
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(line => !line.StartsWith('#')).Select(line => line.Split(',')[^1].Trim()).ToList();
    }
    /// <summary>Decodes every frame to gray at the given size and returns the raw planes in order.</summary>
    internal static async Task<List<byte[]>> GrayFramesAsync(string path, int width, int height) {
        byte[] raw = await RunAsync("/usr/bin/ffmpeg", ["-v", "error", "-i", path, "-map", "0:v:0", "-vf", "scale=" + width + ":" + height + ":flags=area,format=gray", "-f", "rawvideo", "-"]);
        int size = width * height;
        if (raw.Length % size != 0) { throw new InvalidDataException("Decoded gray output is not a whole number of frames."); }
        return Enumerable.Range(0, raw.Length / size).Select(index => raw.AsSpan(index * size, size).ToArray()).ToList();
    }
    /// <summary>Decodes UTF-8 text output.</summary>
    static string Encoding(byte[] bytes) => System.Text.Encoding.UTF8.GetString(bytes);
    /// <summary>Runs one validation child with an explicit argument list and returns stdout, failing on nonzero exit.</summary>
    static async Task<byte[]> RunAsync(string executable, IReadOnlyList<string> arguments) {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
        using var process = Process.Start(start);
        using var output = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(output); var errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try { await process.WaitForExitAsync(timeout.Token); await Task.WhenAll(copy, errors); }
        catch (OperationCanceledException) { process.Kill(true); throw; }
        if (process.ExitCode != 0) { throw new InvalidOperationException(executable + " failed: " + await errors); }
        return output.ToArray();
    }
}
