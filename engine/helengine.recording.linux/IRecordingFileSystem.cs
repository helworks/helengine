namespace helengine.recording.linux;

/// <summary>File operations with explicit exclusive creation and non-overwriting rename semantics.</summary>
interface IRecordingFileSystem {
    /// <summary>Checks whether a destination is already occupied by a file or directory.</summary>
    bool Exists(string path);
    /// <summary>Checks that the output parent is an existing directory before recording starts.</summary>
    bool DirectoryExists(string path);
    /// <summary>Creates an empty file only if absent, reserving the name for this session.</summary>
    void CreateNew(string path);
    /// <summary>Renames within one directory without replacing a destination created by a competing writer.</summary>
    void MoveNoOverwrite(string source, string destination);
    /// <summary>Removes a path that this recording session created.</summary>
    void Delete(string ownedPath);
}
