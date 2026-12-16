using System.Diagnostics;
using System.Text.Json;

namespace helengine.editor {
    /// <summary>Collects conservative engine, toolchain and restored dependency inputs without including authored game scenes.</summary>
    internal static class EditorGeneratedCoreCacheInputs {
        /// <summary>Implicit ancestor configuration files that can change MSBuild or SDK evaluation.</summary>
        static readonly string[] AncestorFiles = {
            "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "global.json", "NuGet.Config", "nuget.config"
        };

        /// <summary>Launch metadata and native-only scheduling settings that the PS1 C++ generator never consumes.</summary>
        static readonly string[] SessionVariables = {
            "SSH_CLIENT", "SSH_CONNECTION", "SSH_TTY", "INVOCATION_ID", "SYSTEMD_EXEC_PID", "JOURNAL_STREAM",
            "PS1_BUILD_JOBS", "CODEX_TOOL_CALL_ID"
        };

        /// <summary>Removes launch metadata from both the PS1 child and its key so MSBuild cannot consume an unkeyed value.</summary>
        internal static void PrepareEnvironment(string platformId, IDictionary<string, string> environment) {
            if (!string.Equals(platformId, "ps1", StringComparison.OrdinalIgnoreCase)) { return; }
            foreach (string name in SessionVariables) { environment.Remove(name); }
        }

        /// <summary>Frames every remaining child variable in ordinal order without logging its name or value.</summary>
        internal static void AppendEnvironment(List<string> tokens, string platformId, IDictionary<string, string> environment) {
            PrepareEnvironment(platformId, environment);
            foreach (KeyValuePair<string, string> variable in environment.OrderBy(entry => entry.Key, StringComparer.Ordinal)) {
                tokens.Add("environment-name=" + variable.Key);
                tokens.Add("environment-value=" + variable.Value);
            }
        }

        /// <summary>Re-discovers inputs on every call so source, dependency and SDK inventory changes invalidate snapshots.</summary>
        internal static string Compute(string platformId, string codegenTool, IReadOnlyList<string> projects,
            IReadOnlyList<string> arguments, CancellationToken cancellationToken) {
            HashSet<string> roots = new(StringComparer.Ordinal);
            HashSet<string> files = new(StringComparer.Ordinal);
            List<string> tokens = new(arguments);
            tokens.Add("host=" + System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier);
            tokens.Add("runtime=" + Environment.Version);
            tokens.Add("working-directory=" + Directory.GetCurrentDirectory());
            tokens.Add("codegen-executable=" + Path.GetFullPath(codegenTool));
            AppendEnvironment(tokens, platformId, new ProcessStartInfo().Environment);
            for (int index = 0; index + 1 < arguments.Count; index++) {
                if (arguments[index] == "--feature-catalog") { files.Add(Path.GetFullPath(arguments[index + 1])); }
            }
            foreach (string project in projects) {
                files.Add(Path.GetFullPath(project));
                roots.Add(Path.GetDirectoryName(Path.GetFullPath(project)));
                EditorGeneratedCoreCacheProjectInputs.Collect(project, roots, files);
            }
            AddPayload(Path.GetDirectoryName(Path.GetFullPath(codegenTool)), files, cancellationToken);
            files.Add(typeof(EditorGeneratedCoreCacheInputs).Assembly.Location);
            string sdkRoot = ResolveDotnetRoot();
            AddPayload(Path.Combine(sdkRoot, "sdk"), files, cancellationToken);
            AddPayload(Path.Combine(sdkRoot, "packs"), files, cancellationToken);
            AddPayload(Path.Combine(sdkRoot, "shared"), files, cancellationToken);
            HashSet<string> selectedProjects = files.Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFullPath).ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            string artifacts = Environment.GetEnvironmentVariable("ArtifactsPath");
            if (!string.IsNullOrWhiteSpace(artifacts) && Directory.Exists(Path.Combine(artifacts, "obj"))) {
                foreach (string assets in Directory.EnumerateFiles(Path.Combine(artifacts, "obj"), "project.assets.json", SearchOption.AllDirectories)) {
                    using JsonDocument document = JsonDocument.Parse(File.ReadAllText(assets));
                    if (document.RootElement.TryGetProperty("project", out JsonElement project) &&
                        project.TryGetProperty("restore", out JsonElement restore) &&
                        restore.TryGetProperty("projectPath", out JsonElement projectPath) &&
                        selectedProjects.Contains(Path.GetFullPath(projectPath.GetString()))) {
                        AddRestoreInputs(assets, roots, files, cancellationToken);
                    }
                }
            }
            foreach (string project in selectedProjects) {
                string assets = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(project)), "obj", "project.assets.json");
                files.Add(assets);
                if (File.Exists(assets)) { AddRestoreInputs(assets, roots, files, cancellationToken); }
            }
            foreach (string root in roots.ToArray()) {
                for (string ancestor = root; ancestor != null; ancestor = Path.GetDirectoryName(ancestor)) {
                    foreach (string name in AncestorFiles) {
                        string path = Path.Combine(ancestor, name);
                        files.Add(path);
                        if (File.Exists(path) && (name.EndsWith(".props", StringComparison.Ordinal) || name.EndsWith(".targets", StringComparison.Ordinal))) {
                            EditorGeneratedCoreCacheProjectInputs.CollectConfiguration(path, root, roots, files);
                        }
                    }
                }
            }
            // Only selected projects and their imported sources participate, not unrelated tools or vendored projects.
            string[] minimalRoots = roots.Where(root => !roots.Any(other => other != root && IsBelow(other, root))).ToArray();
            return EditorGeneratedCoreCacheFingerprint.Compute(minimalRoots, files.ToArray(), tokens, cancellationToken);
        }

        /// <summary>Includes restored project graphs and actual package-file bytes, not just package version strings.</summary>
        static void AddRestoreInputs(string path, HashSet<string> roots, HashSet<string> files, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            files.Add(path);
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            JsonElement root = document.RootElement;
            if (root.TryGetProperty("project", out JsonElement project) && project.TryGetProperty("restore", out JsonElement restore)) {
                if (restore.TryGetProperty("projectPath", out JsonElement projectPath)) {
                    roots.Add(Path.GetDirectoryName(Path.GetFullPath(projectPath.GetString())));
                }
                if (restore.TryGetProperty("frameworks", out JsonElement frameworks)) {
                    foreach (JsonProperty framework in frameworks.EnumerateObject()) {
                        if (!framework.Value.TryGetProperty("projectReferences", out JsonElement references)) { continue; }
                        foreach (JsonProperty reference in references.EnumerateObject()) {
                            roots.Add(Path.GetDirectoryName(Path.GetFullPath(reference.Name)));
                        }
                    }
                }
            }
            if (!root.TryGetProperty("libraries", out JsonElement libraries) || !root.TryGetProperty("packageFolders", out JsonElement folders)) { return; }
            foreach (JsonProperty library in libraries.EnumerateObject()) {
                if (!library.Value.TryGetProperty("type", out JsonElement type) || type.GetString() != "package") { continue; }
                string relative = library.Value.GetProperty("path").GetString();
                foreach (JsonProperty folder in folders.EnumerateObject()) {
                    string package = Path.GetFullPath(Path.Combine(folder.Name, relative));
                    if (!IsBelow(Path.GetFullPath(folder.Name), package)) { throw new InvalidDataException("Package dependency escapes its restore root."); }
                    if (!Directory.Exists(package)) { files.Add(Path.Combine(package, ".missing-package")); continue; }
                    foreach (JsonElement entry in library.Value.GetProperty("files").EnumerateArray()) {
                        string file = Path.GetFullPath(Path.Combine(package, entry.GetString()));
                        if (!IsBelow(package, file)) { throw new InvalidDataException("Package dependency escapes its package directory."); }
                        files.Add(file);
                    }
                }
            }
        }

        /// <summary>Includes every payload file so compiler support code and reference packs cannot silently change.</summary>
        static void AddPayload(string root, HashSet<string> files, CancellationToken cancellationToken) {
            if (!Directory.Exists(root)) { throw new NotSupportedException("Cannot identify required codegen payload: " + root); }
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) {
                throw new NotSupportedException("Cannot cache a linked codegen payload directory: " + root);
            }
            foreach (FileSystemInfo entry in new DirectoryInfo(root).EnumerateFileSystemInfos()) {
                cancellationToken.ThrowIfCancellationRequested();
                if ((entry.Attributes & FileAttributes.Directory) != 0) { AddPayload(entry.FullName, files, cancellationToken); }
                else { files.Add(entry.FullName); }
            }
        }

        /// <summary>Resolves the installed SDK used by normal dotnet/MSBuild discovery; otherwise caching is disabled.</summary>
        static string ResolveDotnetRoot() {
            List<string> candidates = new();
            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath)) { candidates.Add(Environment.ProcessPath); }
            foreach (string name in new[] { "DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_ROOT_ARM64" }) {
                string root = Environment.GetEnvironmentVariable(name);
                if (!string.IsNullOrWhiteSpace(root)) { candidates.Add(Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet")); }
            }
            foreach (string path in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) {
                candidates.Add(Path.Combine(path, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
            }
            foreach (string candidate in candidates) {
                if (!File.Exists(candidate)) { continue; }
                string executable = File.ResolveLinkTarget(candidate, true)?.FullName ?? Path.GetFullPath(candidate);
                string root = Path.GetDirectoryName(executable);
                if (Directory.Exists(Path.Combine(root, "sdk")) && Directory.Exists(Path.Combine(root, "packs"))) { return root; }
            }
            throw new NotSupportedException("Cannot locate a complete dotnet SDK for generated-engine cache identity.");
        }

        /// <summary>Uses separator-aware containment appropriate to the host filesystem.</summary>
        static bool IsBelow(string root, string path) {
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, comparison);
        }
    }
}
