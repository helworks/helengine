namespace helengine.recording.linux.tests;

/// <summary>In-memory filesystem tracking reservations, publications and deletions.</summary>
sealed class RecordingTestFileSystem : IRecordingFileSystem {
    /// <summary>Existing file paths.</summary>
    internal readonly HashSet<string> Files = new(StringComparer.Ordinal);
    /// <summary>Existing directories.</summary>
    internal readonly HashSet<string> Directories = new(StringComparer.Ordinal) { "/videos" };
    /// <summary>Checks files and directories.</summary>
    public bool Exists(string path) => Files.Contains(path) || Directories.Contains(path);
    /// <summary>Checks directories.</summary>
    public bool DirectoryExists(string path) => Directories.Contains(path);
    /// <summary>Reserves a path exclusively.</summary>
    public void CreateNew(string path) { if (!Files.Add(path)) { throw new IOException("Exists: " + path); } }
    /// <summary>Renames without overwriting.</summary>
    public void MoveNoOverwrite(string source, string destination) {
        if (Files.Contains(destination)) { throw new IOException("Destination exists: " + destination); }
        if (!Files.Remove(source)) { throw new FileNotFoundException(source); }
        Files.Add(destination);
    }
    /// <summary>Removes a path.</summary>
    public void Delete(string ownedPath) => Files.Remove(ownedPath);
}
