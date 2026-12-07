namespace helengine.recording.linux;

/// <summary>Implements exclusive reservation and no-overwrite rename on the local filesystem (.NET uses link/unlink on Unix for non-overwriting moves).</summary>
sealed class RecordingFileSystem : IRecordingFileSystem {
    /// <summary>Checks files and directories so neither is overwritten by a recording.</summary>
    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
    /// <summary>Rejects absent parents and ordinary files used as output directories.</summary>
    public bool DirectoryExists(string path) => Directory.Exists(path);
    /// <summary>Reserves a new empty file without truncating an existing one.</summary>
    public void CreateNew(string path) { using var reservation = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
    /// <summary>Moves without overwriting any path raced into the destination.</summary>
    public void MoveNoOverwrite(string source, string destination) => File.Move(source, destination, false);
    /// <summary>Deletes a session-owned file, tolerating one that was already published.</summary>
    public void Delete(string ownedPath) => File.Delete(ownedPath);
}
