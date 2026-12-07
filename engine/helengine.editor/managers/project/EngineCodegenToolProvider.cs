namespace helengine.editor {
    /// <summary>
    /// Resolves the codegen executable produced by the engine build: the published copy beside the editor first, then an on-demand build validated against current source contents inside its submodule commit directory.
    /// </summary>
    public sealed class EngineCodegenToolProvider : IEngineCodegenToolProvider {
        /// <summary>
        /// Directory beside the editor assembly that the build script publishes the tool into.
        /// </summary>
        public const string PublishedToolDirectoryName = "codegen";

        /// <summary>
        /// Gets the native apphost file name produced by dotnet publish for the current host.
        /// </summary>
        public static string ToolFileName => ResolveToolFileName(OperatingSystem.IsWindows());

        /// <summary>
        /// Relative path of the codegen project inside the submodule.
        /// </summary>
        const string CodegenProjectRelativePath = "codegen/codegen.csproj";

        /// <summary>
        /// Environment setting that lets build hosts pick the on-demand cache root; matches the editor's other isolated build state.
        /// </summary>
        const string WorkspaceRootEnvironmentVariableName = "HELENGINE_BUILD_WORKSPACE_ROOT";

        /// <summary>
        /// Default on-demand cache folder under the temp directory, shared with other isolated build state.
        /// </summary>
        const string IsolationFolderName = "helengine-builds";

        /// <summary>
        /// Records the source contents of the last successful on-demand publication.
        /// </summary>
        const string SourceFingerprintFileName = "source-fingerprint.sha256";

        readonly string EditorBaseDirectoryPath;
        readonly Func<string> ResolveSubmoduleRootPath;
        readonly string OnDemandCacheRootPath;
        readonly IEngineCodegenToolPublisher Publisher;

        /// <summary>
        /// Initializes the provider for the running editor using the real submodule and real external commands.
        /// </summary>
        /// <remarks>
        /// The submodule root is resolved lazily: a packaged editor has no source tree to locate, and the published copy beside it must resolve without one.
        /// </remarks>
        public EngineCodegenToolProvider()
            : this(
                AppContext.BaseDirectory,
                () => new EditorSourceBuildWorkspaceLocator().ResolveCSharpCodegenRootPath(),
                ResolveDefaultOnDemandCacheRootPath(),
                new DotNetEngineCodegenToolPublisher()) {
        }

        /// <summary>
        /// Initializes the provider with explicit roots and publisher; used by tests.
        /// </summary>
        /// <param name="editorBaseDirectoryPath">Directory that contains the editor assembly.</param>
        /// <param name="resolveSubmoduleRootPath">Resolves the codegen submodule root; invoked only when no published copy exists.</param>
        /// <param name="onDemandCacheRootPath">Root under which commit-keyed on-demand builds are stored.</param>
        /// <param name="publisher">External command abstraction.</param>
        internal EngineCodegenToolProvider(
            string editorBaseDirectoryPath,
            Func<string> resolveSubmoduleRootPath,
            string onDemandCacheRootPath,
            IEngineCodegenToolPublisher publisher) {
            if (string.IsNullOrWhiteSpace(editorBaseDirectoryPath)) {
                throw new ArgumentException("Editor base directory path must be provided.", nameof(editorBaseDirectoryPath));
            }
            if (string.IsNullOrWhiteSpace(onDemandCacheRootPath)) {
                throw new ArgumentException("On-demand cache root path must be provided.", nameof(onDemandCacheRootPath));
            }

            EditorBaseDirectoryPath = Path.GetFullPath(editorBaseDirectoryPath);
            ResolveSubmoduleRootPath = resolveSubmoduleRootPath ?? throw new ArgumentNullException(nameof(resolveSubmoduleRootPath));
            OnDemandCacheRootPath = Path.GetFullPath(onDemandCacheRootPath);
            Publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        }

        /// <inheritdoc />
        public string Resolve() {
            string publishedToolPath = Path.Combine(EditorBaseDirectoryPath, PublishedToolDirectoryName, ToolFileName);
            if (File.Exists(publishedToolPath)) {
                return publishedToolPath;
            }

            // Only a development build falls through to the submodule; locating it can fail outright in a packaged editor, so it happens after the published copy misses.
            string submoduleRootPath;
            try {
                string resolvedSubmoduleRootPath = ResolveSubmoduleRootPath();
                if (string.IsNullOrWhiteSpace(resolvedSubmoduleRootPath)) {
                    throw new InvalidOperationException("The codegen submodule root resolver returned no path.");
                }
                submoduleRootPath = Path.GetFullPath(resolvedSubmoduleRootPath);
            } catch (Exception ex) {
                throw new InvalidOperationException(
                    $"The engine codegen tool was not found at '{publishedToolPath}', and the codegen submodule could not be located, so no on-demand build is possible. Build through scripts/build-platform.ps1, which publishes the tool beside the editor.", ex);
            }

            string codegenProjectPath = Path.GetFullPath(Path.Combine(submoduleRootPath, CodegenProjectRelativePath));
            if (!File.Exists(codegenProjectPath)) {
                throw new InvalidOperationException(
                    $"The engine codegen tool was not found. No published copy at '{publishedToolPath}', and the codegen submodule at '{submoduleRootPath}' is not initialised ('{codegenProjectPath}' is missing). Run 'git submodule update --init --recursive' in the engine checkout, or build through scripts/build-platform.ps1 which publishes the tool.");
            }

            string commit;
            try {
                commit = Publisher.ReadCommit(submoduleRootPath);
            } catch (Exception ex) {
                throw new InvalidOperationException(
                    $"The engine codegen tool was not found at '{publishedToolPath}', and the on-demand build could not read the submodule commit because git could not be run. Build through scripts/build-platform.ps1, which publishes the tool.", ex);
            }
            if (string.IsNullOrWhiteSpace(commit)) {
                throw new InvalidOperationException(
                    $"The engine codegen tool was not found at '{publishedToolPath}', and git returned no commit for the submodule at '{submoduleRootPath}'.");
            }

            string onDemandDirectoryPath = Path.Combine(OnDemandCacheRootPath, PublishedToolDirectoryName, commit.Trim());
            string onDemandToolPath = Path.Combine(onDemandDirectoryPath, ToolFileName);
            string sourceFingerprintPath = Path.Combine(onDemandDirectoryPath, SourceFingerprintFileName);
            string sourceFingerprint = Publisher.ReadSourceFingerprint(submoduleRootPath);
            if (string.IsNullOrWhiteSpace(sourceFingerprint)) {
                throw new InvalidOperationException($"The source fingerprint for the codegen submodule at '{submoduleRootPath}' was empty.");
            }
            if (File.Exists(onDemandToolPath) &&
                File.Exists(sourceFingerprintPath) &&
                string.Equals(File.ReadAllText(sourceFingerprintPath), sourceFingerprint, StringComparison.Ordinal)) {
                return onDemandToolPath;
            }

            // A failed publish may overwrite part of the old tool, so invalidate its success stamp before starting.
            if (File.Exists(sourceFingerprintPath)) {
                File.Delete(sourceFingerprintPath);
            }
            try {
                Publisher.Publish(codegenProjectPath, onDemandDirectoryPath);
            } catch (Exception ex) {
                throw new InvalidOperationException(
                    $"The engine codegen tool was not found at '{publishedToolPath}', and the on-demand build of '{codegenProjectPath}' into '{onDemandDirectoryPath}' could not be run. Build through scripts/build-platform.ps1, which publishes the tool.", ex);
            }
            if (!File.Exists(onDemandToolPath)) {
                throw new InvalidOperationException(
                    $"Publishing the engine codegen tool from '{codegenProjectPath}' did not produce '{onDemandToolPath}'.");
            }

            File.WriteAllText(sourceFingerprintPath, sourceFingerprint);
            return onDemandToolPath;
        }

        /// <summary>Resolves the native apphost basename without changing published-tool or cache selection.</summary>
        /// <param name="isWindows">Whether the target host uses the Windows executable suffix.</param>
        /// <returns>The executable file name emitted by dotnet publish for that host.</returns>
        internal static string ResolveToolFileName(bool isWindows) => isWindows ? "codegen.exe" : "codegen";

        /// <summary>
        /// Resolves the default on-demand cache root, honouring the same workspace override the editor's other isolated build state uses.
        /// </summary>
        /// <returns>Absolute cache root.</returns>
        static string ResolveDefaultOnDemandCacheRootPath() {
            string configuredWorkspaceRootPath = Environment.GetEnvironmentVariable(WorkspaceRootEnvironmentVariableName);
            if (!string.IsNullOrWhiteSpace(configuredWorkspaceRootPath)) {
                return Path.GetFullPath(configuredWorkspaceRootPath);
            }

            return Path.Combine(Path.GetTempPath(), IsolationFolderName);
        }
    }
}
