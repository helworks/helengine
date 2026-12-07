namespace helengine.baseplatform.Paths {
    /// <summary>Copies one declared runtime artifact while rejecting filesystem indirection at or within either owned staging root.</summary>
    public static class PlatformRuntimeArtifactStager {
        /// <summary>Preserves the exact canonical runtime path and requires ordinary source and destination entries before creating or copying files.</summary>
        /// <param name="sourceRoot">Owned root containing the already cooked runtime artifact.</param>
        /// <param name="destinationRoot">Owned package or Resources root receiving the same relative path.</param>
        /// <param name="relativePath">Producer-declared canonical runtime path.</param>
        public static void Copy(string sourceRoot, string destinationRoot, string relativePath) {
            string canonical = CanonicalPackagedAssetPath.ValidateCanonical(relativePath);
            string sourceBase = ResolveRoot(sourceRoot);
            string destinationBase = ResolveRoot(destinationRoot);
            string source = Path.Combine(sourceBase, canonical.Replace('/', Path.DirectorySeparatorChar));
            string destination = Path.Combine(destinationBase, canonical.Replace('/', Path.DirectorySeparatorChar));
            ValidateExistingEntries(sourceBase, canonical);
            ValidateExistingEntries(destinationBase, canonical);
            if (!File.Exists(source)) {
                throw new FileNotFoundException("Required declared runtime artifact was not staged: " + canonical, source);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            ValidateExistingEntries(sourceBase, canonical);
            ValidateExistingEntries(destinationBase, canonical);
            if (!string.Equals(source, destination, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) {
                File.Copy(source, destination, true);
            }
        }

        /// <summary>Captures a supplied staging root without following or accepting a link at the root itself.</summary>
        /// <param name="root">Caller-owned root whose parent paths remain outside this artifact operation.</param>
        /// <returns>The absolute root retaining filesystem-root separator semantics.</returns>
        static string ResolveRoot(string root) {
            if (string.IsNullOrWhiteSpace(root)) {
                throw new ArgumentException("A runtime artifact staging root is required.", nameof(root));
            }
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        }

        /// <summary>Validates the root and every existing descendant directory or leaf before staging can follow any contained path.</summary>
        /// <param name="root">Declared staging root; operating-system aliases above it are outside the owned boundary.</param>
        /// <param name="canonical">Validated runtime path whose components must be ordinary entries.</param>
        static void ValidateExistingEntries(string root, string canonical) {
            ValidateExistingEntry(root, true);
            string[] segments = canonical.Split('/');
            string current = root;
            for (int index = 0; index < segments.Length; index++) {
                current = Path.Combine(current, segments[index]);
                ValidateExistingEntry(current, index < segments.Length - 1);
            }
        }

        /// <summary>Rejects linked or incorrectly shaped existing entries while allowing destination directories and files to be created later.</summary>
        /// <param name="path">Existing or not-yet-created root, descendant directory or artifact leaf.</param>
        /// <param name="directory">Whether an existing entry must be a directory rather than the final file.</param>
        static void ValidateExistingEntry(string path, bool directory) {
            FileAttributes attributes;
            try {
                attributes = File.GetAttributes(path);
            } catch (FileNotFoundException) {
                return;
            } catch (DirectoryNotFoundException) {
                return;
            }
            if ((attributes & FileAttributes.ReparsePoint) != 0) {
                throw new InvalidOperationException("Runtime artifact staging cannot follow a linked root or path entry: " + path);
            }
            bool isDirectory = (attributes & FileAttributes.Directory) != 0;
            if (isDirectory != directory) {
                throw new InvalidOperationException("Runtime artifact staging requires an ordinary " + (directory ? "directory: " : "file: ") + path);
            }
        }
    }
}
