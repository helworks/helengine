using helengine.baseplatform.Manifest;
using helengine.baseplatform.Profiles;
using helengine.baseplatform.Targets;
using helengine.baseplatform.Definitions;

namespace helengine.baseplatform.Requests {

    /// <summary>
    /// Describes a single asset-platform build invocation using a fully resolved manifest, target variants, and filesystem roots.
    /// </summary>
    public class PlatformBuildRequest {
        /// <summary>
        /// Initializes a new build request for one target platform output.
        /// </summary>
        /// <param name="manifest">The fully resolved manifest the builder must transform.</param>
        /// <param name="targetVariants">The requested runtime target variants that share the build request.</param>
        /// <param name="cookProfiles">The shared cook profiles referenced by the requested target variants.</param>
        /// <param name="outputRoot">The root directory where cooked outputs should be written.</param>
        /// <param name="workingRoot">The temporary working directory the builder may use during execution.</param>
        /// <param name="selectedBuildProfileId">The builder-selected build profile identifier.</param>
        /// <param name="selectedGraphicsProfileId">The builder-selected graphics profile identifier.</param>
        /// <param name="selectedCodegenProfileId">The builder-selected codegen profile identifier.</param>
        /// <param name="selectedBuildOptionValues">The selected build-profile option values.</param>
        /// <param name="selectedGraphicsOptionValues">The selected graphics-profile option values.</param>
        /// <param name="selectedCodegenOptionValues">The selected codegen-profile option values.</param>
        /// <param name="generatedCoreCppRootPath">The generated core C++ root supplied by the platform installation.</param>
        /// <param name="selectedMediaProfileId">The selected media-profile identifier.</param>
        /// <param name="selectedStorageProfileId">The selected storage-profile identifier.</param>
        /// <param name="selectedEnvironmentId">The selected editor/cooker environment identifier.</param>
        /// <param name="nativeObjectCacheRoot">Optional persistent native object root for this project, platform, and profile.</param>
        /// <exception cref="ArgumentNullException">Thrown when the manifest, target variants, cook profiles, or filesystem roots are missing.</exception>
        /// <exception cref="ArgumentException">Thrown when any required string value is missing or a referenced cook profile is unavailable.</exception>
        public PlatformBuildRequest(
            PlatformBuildManifest manifest,
            PlatformBuildTargetVariant[] targetVariants,
            PlatformCookProfile[] cookProfiles,
            string outputRoot,
            string workingRoot)
            : this(manifest, targetVariants, cookProfiles, outputRoot, workingRoot, string.Empty, string.Empty, string.Empty, null, null, null, string.Empty, string.Empty, string.Empty, "release", string.Empty, PlatformBuildExecutionScope.Full) {
        }

        /// <summary>
        /// Initializes a new build request for one target platform output.
        /// </summary>
        /// <param name="manifest">The fully resolved manifest the builder must transform.</param>
        /// <param name="targetVariants">The requested runtime target variants that share the build request.</param>
        /// <param name="cookProfiles">The shared cook profiles referenced by the requested target variants.</param>
        /// <param name="outputRoot">The root directory where cooked outputs should be written.</param>
        /// <param name="workingRoot">The temporary working directory the builder may use during execution.</param>
        /// <param name="selectedBuildProfileId">The builder-selected build profile identifier.</param>
        /// <param name="selectedGraphicsProfileId">The builder-selected graphics profile identifier.</param>
        /// <param name="selectedCodegenProfileId">The builder-selected codegen profile identifier.</param>
        /// <param name="selectedBuildOptionValues">The selected build-profile option values.</param>
        /// <param name="selectedGraphicsOptionValues">The selected graphics-profile option values.</param>
        /// <param name="selectedCodegenOptionValues">The selected codegen-profile option values.</param>
        /// <param name="generatedCoreCppRootPath">The generated core C++ root supplied by the platform installation.</param>
        /// <param name="selectedMediaProfileId">The selected media-profile identifier.</param>
        /// <param name="selectedStorageProfileId">The selected storage-profile identifier.</param>
        /// <param name="selectedEnvironmentId">The selected editor/cooker environment identifier.</param>
        /// <param name="nativeObjectCacheRoot">Optional persistent native object root for this project, platform, and profile.</param>
        /// <param name="executionScope">How much of the build pipeline to run; <see cref="PlatformBuildExecutionScope.AssetsOnly"/> stops after cooking content.</param>
        /// <param name="nativeIncludeDirectories">Optional existing absolute native header directories captured for compilation.</param>
        /// <exception cref="ArgumentNullException">Thrown when the manifest, target variants, cook profiles, or filesystem roots are missing.</exception>
        /// <exception cref="ArgumentException">Thrown when any required string value is missing or a referenced cook profile is unavailable.</exception>
        public PlatformBuildRequest(
            PlatformBuildManifest manifest,
            PlatformBuildTargetVariant[] targetVariants,
            PlatformCookProfile[] cookProfiles,
            string outputRoot,
            string workingRoot,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            string selectedCodegenProfileId,
            IReadOnlyDictionary<string, string> selectedBuildOptionValues,
            IReadOnlyDictionary<string, string> selectedGraphicsOptionValues,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            string generatedCoreCppRootPath = "",
            string selectedMediaProfileId = "",
            string selectedStorageProfileId = "",
            string selectedEnvironmentId = "release",
            string nativeObjectCacheRoot = "",
            PlatformBuildExecutionScope executionScope = PlatformBuildExecutionScope.Full,
            IReadOnlyList<string> nativeIncludeDirectories = null) {
            if (manifest == null) {
                throw new ArgumentNullException(nameof(manifest));
            } else if (targetVariants == null) {
                throw new ArgumentNullException(nameof(targetVariants), "Target variants are required.");
            } else if (targetVariants.Length == 0) {
                throw new ArgumentException("At least one target variant is required.", nameof(targetVariants));
            } else if (Array.Exists(targetVariants, targetVariant => targetVariant == null)) {
                throw new ArgumentException("Target variants cannot contain null entries.", nameof(targetVariants));
            } else if (cookProfiles == null) {
                throw new ArgumentNullException(nameof(cookProfiles), "Cook profiles are required.");
            } else if (cookProfiles.Length == 0) {
                throw new ArgumentException("At least one cook profile is required.", nameof(cookProfiles));
            } else if (Array.Exists(cookProfiles, cookProfile => cookProfile == null)) {
                throw new ArgumentException("Cook profiles cannot contain null entries.", nameof(cookProfiles));
            } else if (string.IsNullOrWhiteSpace(outputRoot)) {
                throw new ArgumentException("Output root is required.", nameof(outputRoot));
            } else if (string.IsNullOrWhiteSpace(workingRoot)) {
                throw new ArgumentException("Working root is required.", nameof(workingRoot));
            }

            HashSet<string> cookProfileIds = new(StringComparer.Ordinal);
            for (int index = 0; index < cookProfiles.Length; index++) {
                PlatformCookProfile cookProfile = cookProfiles[index];
                if (!cookProfileIds.Add(cookProfile.CookProfileId)) {
                    throw new ArgumentException($"Duplicate cook profile id '{cookProfile.CookProfileId}' is not allowed.", nameof(cookProfiles));
                }
            }

            HashSet<string> targetVariantIds = new(StringComparer.Ordinal);
            for (int index = 0; index < targetVariants.Length; index++) {
                PlatformBuildTargetVariant targetVariant = targetVariants[index];
                if (!targetVariantIds.Add(targetVariant.TargetVariantId)) {
                    throw new ArgumentException($"Duplicate target variant id '{targetVariant.TargetVariantId}' is not allowed.", nameof(targetVariants));
                }

                if (!cookProfileIds.Contains(targetVariant.CookProfileId)) {
                    throw new ArgumentException(
                        $"Target variant '{targetVariant.TargetVariantId}' references missing cook profile '{targetVariant.CookProfileId}'.",
                        nameof(targetVariants));
                }
            }

            Manifest = manifest;
            TargetVariants = [.. targetVariants];
            CookProfiles = [.. cookProfiles];
            OutputRoot = outputRoot;
            WorkingRoot = workingRoot;
            SelectedBuildProfileId = selectedBuildProfileId ?? string.Empty;
            SelectedGraphicsProfileId = selectedGraphicsProfileId ?? string.Empty;
            SelectedCodegenProfileId = selectedCodegenProfileId ?? string.Empty;
            SelectedBuildOptionValues = selectedBuildOptionValues != null
                ? new Dictionary<string, string>(selectedBuildOptionValues)
                : [];
            SelectedGraphicsOptionValues = selectedGraphicsOptionValues != null
                ? new Dictionary<string, string>(selectedGraphicsOptionValues)
                : [];
            SelectedCodegenOptionValues = selectedCodegenOptionValues != null
                ? new Dictionary<string, string>(selectedCodegenOptionValues)
                : [];
            NumericPolicy = PlatformNumericPolicyResolver.Read(SelectedCodegenOptionValues, NumericPrecisionPolicy.Default);
            GeneratedCoreCppRootPath = generatedCoreCppRootPath ?? string.Empty;
            SelectedMediaProfileId = selectedMediaProfileId ?? string.Empty;
            SelectedStorageProfileId = selectedStorageProfileId ?? string.Empty;
            SelectedEnvironmentId = string.IsNullOrWhiteSpace(selectedEnvironmentId) ? "release" : selectedEnvironmentId.Trim();
            NativeObjectCacheRoot = nativeObjectCacheRoot ?? string.Empty;
            ExecutionScope = executionScope;
            NativeIncludeDirectories = CaptureNativeIncludeDirectories(nativeIncludeDirectories);
        }

        /// <summary>Creates a package request carrying the exact immutable SDK snapshot already used by shader cooking.</summary>
        /// <param name="nativeIncludeDirectories">Optional existing absolute native header directories shared with the platform builder.</param>
        public PlatformBuildRequest(
            Builders.PlatformCookContext cookContext,
            PlatformBuildManifest manifest,
            PlatformBuildTargetVariant[] targetVariants,
            PlatformCookProfile[] cookProfiles,
            string outputRoot,
            string workingRoot,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            string selectedCodegenProfileId,
            IReadOnlyDictionary<string, string> selectedBuildOptionValues,
            IReadOnlyDictionary<string, string> selectedGraphicsOptionValues,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            string generatedCoreCppRootPath = "",
            string selectedMediaProfileId = "",
            string selectedStorageProfileId = "",
            string selectedEnvironmentId = "release",
            string nativeObjectCacheRoot = "",
            PlatformBuildExecutionScope executionScope = PlatformBuildExecutionScope.Full,
            IReadOnlyList<string> nativeIncludeDirectories = null)
            : this(manifest, targetVariants, cookProfiles, outputRoot, workingRoot, selectedBuildProfileId,
                selectedGraphicsProfileId, selectedCodegenProfileId, selectedBuildOptionValues,
                selectedGraphicsOptionValues, selectedCodegenOptionValues, generatedCoreCppRootPath,
                selectedMediaProfileId, selectedStorageProfileId, selectedEnvironmentId, nativeObjectCacheRoot, executionScope, nativeIncludeDirectories) {
            CookContext = cookContext ?? throw new ArgumentNullException(nameof(cookContext));
        }

        /// <summary>Gets the SDK snapshot shared with cooking; legacy callers without SDK-dependent builders leave it absent.</summary>
        public Builders.PlatformCookContext CookContext { get; }

        /// <summary>
        /// Gets the fully resolved platform build manifest that the builder must process.
        /// </summary>
        public PlatformBuildManifest Manifest { get; }

        /// <summary>
        /// Gets the runtime target variants requested for this build.
        /// </summary>
        public PlatformBuildTargetVariant[] TargetVariants { get; }

        /// <summary>
        /// Gets the cook profiles referenced by the requested target variants.
        /// </summary>
        public PlatformCookProfile[] CookProfiles { get; }

        /// <summary>
        /// Gets the root directory where final cooked outputs should be written.
        /// </summary>
        public string OutputRoot { get; }

        /// <summary>
        /// Gets the temporary working directory the builder may use during execution.
        /// </summary>
        public string WorkingRoot { get; }

        /// <summary>
        /// Gets the selected builder-provided build profile identifier.
        /// </summary>
        public string SelectedBuildProfileId { get; }

        /// <summary>
        /// Gets the selected builder-provided graphics profile identifier.
        /// </summary>
        public string SelectedGraphicsProfileId { get; }

        /// <summary>
        /// Gets the selected builder-provided codegen profile identifier.
        /// </summary>
        public string SelectedCodegenProfileId { get; }

        /// <summary>
        /// Gets the selected builder-provided build option values.
        /// </summary>
        public IReadOnlyDictionary<string, string> SelectedBuildOptionValues { get; }

        /// <summary>
        /// Gets the selected builder-provided graphics option values.
        /// </summary>
        public IReadOnlyDictionary<string, string> SelectedGraphicsOptionValues { get; }

        /// <summary>
        /// Gets the selected builder-provided codegen option values.
        /// </summary>
        public IReadOnlyDictionary<string, string> SelectedCodegenOptionValues { get; }

        /// <summary>Gets the immutable numeric policy captured from this request's copied options.</summary>
        public NumericPrecisionPolicy NumericPolicy { get; }

        /// <summary>
        /// Gets the generated core C++ root path supplied by the platform installation.
        /// </summary>
        public string GeneratedCoreCppRootPath { get; }

        /// <summary>
        /// Gets the selected builder-provided media profile identifier.
        /// </summary>
        public string SelectedMediaProfileId { get; }

        /// <summary>
        /// Gets the selected builder-provided storage profile identifier.
        /// </summary>
        public string SelectedStorageProfileId { get; }

        /// <summary>
        /// Gets the selected editor/cooker environment identifier.
        /// </summary>
        public string SelectedEnvironmentId { get; }

        /// <summary>
        /// Gets the persistent native object/build root for this project, platform, and profile; an empty value disables native caching.
        /// </summary>
        public string NativeObjectCacheRoot { get; }

        /// <summary>
        /// Gets how much of the build pipeline this request runs; full unless the caller asked for an assets-only cook.
        /// </summary>
        public PlatformBuildExecutionScope ExecutionScope { get; }

        /// <summary>Gets the validated absolute header roots explicitly supplied to native compilation; an empty list is valid for projects without native headers.</summary>
        public IReadOnlyList<string> NativeIncludeDirectories { get; }

        /// <summary>Captures optional native header roots without allowing caller mutation or implicit working-directory resolution.</summary>
        /// <param name="directories">Optional explicit native include roots.</param>
        /// <returns>A read-only snapshot of existing absolute directories, or an empty list when none were supplied.</returns>
        static IReadOnlyList<string> CaptureNativeIncludeDirectories(IReadOnlyList<string> directories) {
            if (directories == null) { return Array.Empty<string>(); }
            List<string> captured = new();
            foreach (string directory in directories) {
                if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory)) {
                    throw new ArgumentException("Native include directories must be nonempty absolute paths.", nameof(directories));
                }
                string fullPath = Path.GetFullPath(directory);
                if (!Directory.Exists(fullPath)) {
                    throw new DirectoryNotFoundException("Native include directory does not exist: " + fullPath);
                }
                captured.Add(fullPath);
            }
            return captured.AsReadOnly();
        }

    }
}
