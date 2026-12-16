using System.Text.Json;

namespace helengine.editor {
    /// <summary>Owns one locked, verified engine snapshot; game-module augmentation stays outside this tree.</summary>
    internal sealed class EditorGeneratedCoreCache : IDisposable {
        /// <summary>Canonical persistent root, independent of resettable build-graph directories.</summary>
        readonly string Root;
        /// <summary>Cross-process exclusive lease held through lookup, generation and publication.</summary>
        readonly FileStream Lease;
        /// <summary>Cancellation requested by the active build.</summary>
        readonly CancellationToken Cancellation;

        /// <summary>Acquires the profile's cache lease without treating real I/O failures as lock contention.</summary>
        internal EditorGeneratedCoreCache(string root, CancellationToken cancellationToken) {
            ArgumentException.ThrowIfNullOrWhiteSpace(root);
            Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            Cancellation = cancellationToken;
            RequireUnlinkedPath(Root);
            Directory.CreateDirectory(Root);
            string lockPath = Path.Combine(Root, "cache.lock");
            RequireUnlinkedPath(lockPath);
            while (true) {
                Cancellation.ThrowIfCancellationRequested();
                try {
                    Lease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                    break;
                } catch (IOException error) when ((error.HResult & 0xffff) == 11 || (error.HResult & 0xffff) == 32 || (error.HResult & 0xffff) == 33) {
                    Cancellation.WaitHandle.WaitOne(50);
                }
            }
        }

        /// <summary>Describes a failed lookup without exposing environment values or source paths.</summary>
        internal string MissReason { get; private set; }

        /// <summary>Restores only when the key and complete on-disk output inventory match the published hashes.</summary>
        internal bool TryRestore(string fingerprint, string outputRoot) {
            string output = RequireDisjoint(outputRoot);
            string manifest = Path.Combine(Root, "manifest.json");
            string tree = Path.Combine(Root, "tree");
            RequireUnlinkedPath(manifest);
            MissReason = "snapshot-missing";
            if (!File.Exists(manifest) || !Directory.Exists(tree)) { return false; }
            MissReason = "invalid-manifest";
            Dictionary<string, string> expected;
            try { expected = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(manifest)); }
            catch (JsonException) { return false; }
            if (expected == null || !expected.Remove("$fingerprint", out string key) || expected.Count == 0) { return false; }
            if (key != fingerprint) {
                MissReason = "inputs-changed";
                return false;
            }
            MissReason = "output-drift";
            if (!Matches(expected, Inventory(tree))) { return false; }
            CopyTree(tree, output);
            if (!Matches(expected, Inventory(output))) { return false; }
            MissReason = null;
            return true;
        }

        /// <summary>Publishes a fresh snapshot only after copying and verifying every generated file.</summary>
        internal void Store(string fingerprint, string sourceRoot) {
            string source = RequireDisjoint(sourceRoot);
            Dictionary<string, string> original = Inventory(source);
            if (original.Count == 0) { throw new InvalidDataException("Cannot cache an empty generated engine."); }
            string manifest = Path.Combine(Root, "manifest.json");
            RequireUnlinkedPath(manifest);
            File.Delete(manifest);
            string tree = Path.Combine(Root, "tree");
            CopyTree(source, tree);
            Dictionary<string, string> copied = Inventory(tree);
            if (!Matches(original, copied)) {
                throw new IOException("Generated engine changed while its cache snapshot was being copied.");
            }
            copied.Add("$fingerprint", fingerprint);
            string pending = Path.Combine(Root, "manifest.pending");
            RequireUnlinkedPath(pending);
            File.WriteAllText(pending, JsonSerializer.Serialize(copied));
            File.Move(pending, manifest, true);
        }

        /// <summary>Releases the cross-process cache lease even when generation or publication failed.</summary>
        public void Dispose() => Lease.Dispose();

        /// <summary>Rejects equal/nested roots before deleting or copying any generated output.</summary>
        string RequireDisjoint(string path) {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (full.Equals(Root, comparison) || full.StartsWith(Root + Path.DirectorySeparatorChar, comparison) || Root.StartsWith(full + Path.DirectorySeparatorChar, comparison)) {
                throw new ArgumentException("Generated engine output and cache roots must not overlap.", nameof(path));
            }
            RequireUnlinkedPath(full);
            return full;
        }

        /// <summary>Requires the complete set of names and hashes, including after copying a verified snapshot.</summary>
        static bool Matches(Dictionary<string, string> expected, Dictionary<string, string> actual) {
            return expected.Count == actual.Count && actual.All(pair =>
                expected.TryGetValue(pair.Key, out string digest) && digest == pair.Value);
        }

        /// <summary>Limits independent file operations to the available processors and at most four outstanding reads or copies.</summary>
        ParallelOptions FileOperations => new() {
            CancellationToken = Cancellation,
            MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 4)
        };

        /// <summary>Hashes every plain file in parallel and retains deterministic manifest insertion order.</summary>
        Dictionary<string, string> Inventory(string tree) {
            string[] paths = PlainFiles(tree).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            string[] digests = new string[paths.Length];
            Parallel.For(0, paths.Length, FileOperations, index => {
                digests[index] = EditorGeneratedCoreCacheFingerprint.Digest(paths[index]);
            });
            Dictionary<string, string> result = new(StringComparer.Ordinal);
            for (int index = 0; index < paths.Length; index++) {
                Cancellation.ThrowIfCancellationRequested();
                result.Add(Path.GetRelativePath(tree, paths[index]).Replace('\\', '/'), digests[index]);
            }
            return result;
        }

        /// <summary>Validates the path to the tree once, then checks each child before descending into it.</summary>
        IEnumerable<string> PlainFiles(string root) {
            RequireUnlinkedPath(root);
            return WalkDirectory(new DirectoryInfo(root));
        }

        /// <summary>Uses the attributes returned by directory enumeration to reject links, including dangling links.</summary>
        IEnumerable<string> WalkDirectory(DirectoryInfo directory) {
            foreach (FileSystemInfo entry in directory.EnumerateFileSystemInfos()) {
                Cancellation.ThrowIfCancellationRequested();
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) {
                    throw new InvalidDataException("Generated-core cache refuses linked paths: " + entry.FullName);
                }
                if (entry is DirectoryInfo child) {
                    foreach (string file in WalkDirectory(child)) { yield return file; }
                } else { yield return entry.FullName; }
            }
        }

        /// <summary>Copies immutable generated bytes and removes stale augmentation only from the verified destination.</summary>
        void CopyTree(string source, string destination) {
            string[] files = PlainFiles(source).ToArray();
            string[] targets = files.Select(file => Path.Combine(destination, Path.GetRelativePath(source, file))).ToArray();
            if (Directory.Exists(destination)) {
                _ = PlainFiles(destination).Count();
                Cancellation.ThrowIfCancellationRequested();
                Directory.Delete(destination, true);
            }
            Directory.CreateDirectory(destination);
            foreach (string folder in targets.Select(Path.GetDirectoryName).Distinct(StringComparer.Ordinal)) {
                Cancellation.ThrowIfCancellationRequested();
                Directory.CreateDirectory(folder);
            }
            Parallel.For(0, files.Length, FileOperations, index => File.Copy(files[index], targets[index]));
        }

        /// <summary>Checks every existing ancestor so a linked cache directory cannot redirect filesystem mutations.</summary>
        static void RequireUnlinkedPath(string path) {
            for (string current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current)) {
                FileAttributes attributes;
                try { attributes = File.GetAttributes(current); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                if ((attributes & FileAttributes.ReparsePoint) != 0) {
                    throw new InvalidDataException("Generated-core cache refuses linked paths: " + current);
                }
            }
        }
    }
}
