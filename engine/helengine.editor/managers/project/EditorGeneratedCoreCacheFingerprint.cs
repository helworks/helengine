using System.Security.Cryptography;
using System.Text.Json;

namespace helengine.editor {
    /// <summary>Identifies generated-engine inputs by bytes and inventory, independently of timestamps.</summary>
    internal static class EditorGeneratedCoreCacheFingerprint {
        /// <summary>Conventional intermediate directories excluded only from authored source-tree discovery.</summary>
        static readonly HashSet<string> OutputDirectories = new(StringComparer.OrdinalIgnoreCase) {
            ".git", ".vs", "bin", "obj", "builds", ".codex-build"
        };

        /// <summary>Hashes source inventories, explicitly resolved tool/dependency files and ordered semantic tokens.</summary>
        internal static string Compute(IReadOnlyList<string> sourceRoots, IReadOnlyList<string> files,
            IReadOnlyList<string> tokens, CancellationToken cancellationToken) {
            ArgumentNullException.ThrowIfNull(sourceRoots);
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(tokens);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Append(hash, "helengine-generated-core-cache-v1");
            foreach (string token in tokens) { Append(hash, token); }
            foreach (string root in sourceRoots.Select(Path.GetFullPath).Distinct().OrderBy(path => path, StringComparer.Ordinal)) {
                cancellationToken.ThrowIfCancellationRequested();
                Append(hash, "source-root");
                Append(hash, root);
                AppendFiles(hash, EnumerateSourceFiles(root), cancellationToken);
            }
            AppendFiles(hash, files.Select(Path.GetFullPath).Distinct(), cancellationToken);
            return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        }

        /// <summary>Walks source trees without following links or feeding generated output back into the key.</summary>
        internal static IEnumerable<string> EnumerateSourceFiles(string root) {
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) {
                throw new NotSupportedException("Generated-core source cache does not traverse linked directories: " + root);
            }
            foreach (FileSystemInfo entry in new DirectoryInfo(root).EnumerateFileSystemInfos()) {
                if (OutputDirectories.Contains(entry.Name)) { continue; }
                string path = entry.FullName;
                FileAttributes attributes = entry.Attributes;
                if ((attributes & FileAttributes.ReparsePoint) != 0) {
                    throw new NotSupportedException("Generated-core source cache does not traverse links: " + path);
                }
                if ((attributes & FileAttributes.Directory) != 0) {
                    foreach (string file in EnumerateSourceFiles(path)) { yield return file; }
                } else {
                    yield return path;
                }
            }
        }

        /// <summary>Returns a bounded-memory SHA-256 digest of one existing file.</summary>
        internal static string Digest(string path) {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
            return Convert.ToHexStringLower(SHA256.HashData(stream));
        }

        /// <summary>Reads every dependency in a bounded pool but appends its original v1 frames strictly in ordinal path order.</summary>
        static void AppendFiles(IncrementalHash hash, IEnumerable<string> paths, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            string[] ordered = paths.OrderBy(path => path, StringComparer.Ordinal).ToArray();
            string[] digests = new string[ordered.Length];
            ParallelOptions options = new() {
                CancellationToken = cancellationToken,
                MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount)
            };
            Parallel.For(0, ordered.Length, options, index => {
                try { digests[index] = Digest(ordered[index]); }
                catch (FileNotFoundException) { digests[index] = "missing"; }
                catch (DirectoryNotFoundException) { digests[index] = "missing"; }
            });
            for (int index = 0; index < ordered.Length; index++) {
                cancellationToken.ThrowIfCancellationRequested();
                Append(hash, "file");
                Append(hash, ordered[index]);
                Append(hash, digests[index]);
            }
        }

        /// <summary>Uses JSON string framing to keep arbitrary paths and values unambiguous.</summary>
        static void Append(IncrementalHash hash, string value) {
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(value));
        }
    }
}
