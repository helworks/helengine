namespace helengine.recording.linux.tests;

/// <summary>Runs native recording tests only when explicitly enabled on an isolated, test-owned Linux display.</summary>
sealed class LinuxRecordingFactAttribute : FactAttribute {
    /// <summary>Skips until the caller opts into own-window tests with HELENGINE_LINUX_CAPTURE_TESTS=1 and DISPLAY pointing at a private server.</summary>
    public LinuxRecordingFactAttribute() {
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("HELENGINE_LINUX_CAPTURE_TESTS") != "1" || !File.Exists("/usr/bin/ffmpeg")) {
            Skip = "Requires Linux, /usr/bin/ffmpeg and HELENGINE_LINUX_CAPTURE_TESTS=1 on an explicitly isolated DISPLAY.";
        }
    }
}
