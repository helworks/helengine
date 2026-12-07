namespace helengine.recording.linux;

/// <summary>Reserves a hidden work file next to the destination and publishes it with one non-overwriting rename after finalization.</summary>
sealed class RecordingOutputPublisher {
    /// <summary>Native or controlled filesystem operations.</summary>
    readonly IRecordingFileSystem Files;
    /// <summary>Creates a publisher over the given filesystem operations.</summary>
    internal RecordingOutputPublisher(IRecordingFileSystem files) { Files = files ?? throw new ArgumentNullException(nameof(files)); }
    /// <summary>Checks preflight occupancy without treating that check as reservation.</summary>
    internal bool Exists(string path) => Files.Exists(path);
    /// <summary>Checks the destination parent without creating anything.</summary>
    internal bool DirectoryExists(string path) => Files.DirectoryExists(path);
    /// <summary>Reserves ".&lt;name&gt;.&lt;guid&gt;.partial.mp4" in the destination directory, so publication is a same-filesystem rename.</summary>
    internal string CreateWorkFile(string outputPath) {
        string directory = Path.GetDirectoryName(outputPath);
        string path = Path.Combine(directory, "." + Path.GetFileNameWithoutExtension(outputPath) + "." + Guid.NewGuid().ToString("N") + ".partial.mp4");
        Files.CreateNew(path); return path;
    }
    /// <summary>Removes only the session-owned work file.</summary>
    internal void DeleteWorkFile(string ownedPath) => Files.Delete(ownedPath);
    /// <summary>Publishes the finalized work file; a destination created meanwhile by someone else is never replaced.</summary>
    internal void Publish(string completedWorkPath, string outputPath) => Files.MoveNoOverwrite(completedWorkPath, outputPath);
}
