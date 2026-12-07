namespace helengine.recording.linux.tests;

/// <summary>Creates a fresh per-test directory under HELENGINE_TEST_SCRATCH_ROOT (or the system temp directory) and removes it afterwards.</summary>
sealed class RecordingTestScratch : IDisposable {
    /// <summary>Creates an empty directory owned by one test.</summary>
    internal RecordingTestScratch() {
        string root = Environment.GetEnvironmentVariable("HELENGINE_TEST_SCRATCH_ROOT") ?? Path.Combine(Path.GetTempPath(), "helengine-recording-linux-tests");
        Directory = Path.Combine(root, Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
    }
    /// <summary>Owned directory path.</summary>
    internal string Directory { get; }
    /// <summary>Path of a file inside the owned directory.</summary>
    internal string File(string name) => Path.Combine(Directory, name);
    /// <summary>Removes the directory unless HELENGINE_TEST_KEEP_SCRATCH=1 asks to keep recordings for inspection.</summary>
    public void Dispose() {
        if (Environment.GetEnvironmentVariable("HELENGINE_TEST_KEEP_SCRATCH") == "1") { return; }
        System.IO.Directory.Delete(Directory, true);
    }
}
