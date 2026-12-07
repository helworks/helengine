namespace helengine.recording.linux.tests;

/// <summary>Runs tests that start the installed /usr/bin/ffmpeg and /usr/bin/ffprobe only on Linux hosts that have them.</summary>
sealed class LinuxFfmpegFactAttribute : FactAttribute {
    /// <summary>Skips visibly when the platform or executables are missing.</summary>
    public LinuxFfmpegFactAttribute() {
        if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/ffmpeg") || !File.Exists("/usr/bin/ffprobe")) { Skip = "Requires Linux with /usr/bin/ffmpeg and /usr/bin/ffprobe."; }
    }
}
