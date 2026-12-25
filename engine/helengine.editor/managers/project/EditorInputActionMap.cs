using helengine.files;
using System.Security.Cryptography;

namespace helengine.editor {
    /// <summary>One editable project draft. Discarding this object cancels every unsaved binding change.</summary>
    internal sealed class EditorInputActionMap {
        /// <summary>Project root used by the engine's verified authoring operations.</summary>
        readonly string ProjectRoot;

        /// <summary>Absolute destination of the project action asset.</summary>
        readonly string FilePath;

        /// <summary>Last known file revision, checked while the authoring lock is held.</summary>
        string Revision;

        /// <summary>Gets the unpublished draft.</summary>
        internal InputActionMapAsset Map { get; }

        /// <summary>Starts editing the exact bytes that were read, or an empty new project map.</summary>
        EditorInputActionMap(string projectRoot, string filePath, byte[] bytes) {
            ProjectRoot = projectRoot;
            FilePath = filePath;
            Revision = bytes == null ? "missing" : Digest(bytes);
            Map = bytes == null ? InputActionMapFile.Create() : InputActionMapFile.Read(bytes);
        }

        /// <summary>Reads the map without publishing anything. Unexpected data fails the edit explicitly.</summary>
        internal static EditorInputActionMap Open(string projectRoot) {
            string root = Path.GetFullPath(projectRoot);
            if (!Directory.Exists(root)) { throw new DirectoryNotFoundException(root); }
            string path = Path.Combine(root, InputActionMapFile.RelativePath);
            byte[] bytes = EditorFileAttributesProbe.TryGetAttributes(path, out _)
                ? EditorAuthoringMutationScope.ReadAllBytes(root, path) : null;
            return new EditorInputActionMap(root, path, bytes);
        }

        /// <summary>Allocates a free stable ID without changing the ID of an existing or unassigned action.</summary>
        internal InputActionDefinition Add(string name, int context) {
            HashSet<int> used = new HashSet<int> {
                StandardPlatformActionIds.AcceptActionId.Value, StandardPlatformActionIds.ReturnActionId.Value
            };
            for (int i = 0; i < Map.Count; i++) { used.Add(Map.GetAction(i).Id.Value); }
            int id = 1;
            while (used.Contains(id)) { id++; }
            return Map.Define(name, new InputContextId(context), new InputActionId(id));
        }

        /// <summary>Refuses stale drafts and writes a complete HELE asset with the editor's atomic writer.</summary>
        internal void Save() {
            byte[] bytes = InputActionMapFile.Serialize(Map);
            using EditorProjectWriteLock writeLock = EditorProjectWriteLock.Acquire(ProjectRoot);
            if (Revision != EditorAuthoringMutationScope.TryGetVerifiedSha256(ProjectRoot, FilePath)) {
                throw new IOException("Input actions changed on disk. Reopen the map before saving.");
            }
            EditorAuthoringMutationScope.EnsureDirectory(ProjectRoot, Path.GetDirectoryName(FilePath));
            EditorAuthoringMutationScope.WriteAllBytesAtomically(ProjectRoot, FilePath, bytes);
            Revision = Digest(bytes);
        }

        /// <summary>Matches the revision format used by the authoring mutation scope.</summary>
        static string Digest(byte[] bytes) {
            return Convert.ToHexStringLower(SHA256.HashData(bytes));
        }
    }
}
