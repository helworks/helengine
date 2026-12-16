using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using helengine.baseplatform.Builders;
using helengine.baseplatform.Definitions;
using helengine.baseplatform.Profiles;

namespace helengine.editor {
    /// <summary>
    /// Regenerates the shared native source tree for core and portable input before platform builds run.
    /// </summary>
    public class EditorGeneratedCoreRegenerationService {
        /// <summary>
        /// Loads the HelEngine repository root for local source builds.
        /// </summary>
        readonly EditorSourceBuildWorkspaceLocator WorkspaceLocator;

        /// <summary>
        /// Initializes one generated-core regeneration service.
        /// </summary>
        public EditorGeneratedCoreRegenerationService() {
            WorkspaceLocator = new EditorSourceBuildWorkspaceLocator();
        }

        /// <summary>
        /// Regenerates the generated core tree and the portable input tree for one platform build using the builder-provided codegen metadata.
        /// </summary>
        /// <param name="platformDefinition">Typed platform metadata exposed by the active builder.</param>
        /// <param name="codegenProfile">Selected codegen profile metadata.</param>
        /// <param name="selectedCodegenOptionValues">Selected codegen option values persisted by the editor.</param>
        /// <param name="generatedCoreRootPath">Absolute output root for the fresh generated-core tree.</param>
        /// <param name="additionalPreprocessorSymbols">Scene-derived and platform-derived preprocessor symbols that should be forwarded to code generation.</param>
        /// <param name="cancellationToken">Cancellation token that can stop regeneration cooperatively.</param>
        /// <param name="cacheRootPath">Optional persistent profile cache outside the resettable generated tree.</param>
        public virtual void Regenerate(
            PlatformDefinition platformDefinition,
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            string generatedCoreRootPath,
            string codegenToolPath,
            IReadOnlyList<string> generatedCoreProjectPaths,
            IReadOnlyList<string> additionalPreprocessorSymbols,
            CancellationToken cancellationToken,
            string cacheRootPath = null) {
            if (platformDefinition == null) {
                throw new ArgumentNullException(nameof(platformDefinition));
            }
            if (codegenProfile == null) {
                throw new ArgumentNullException(nameof(codegenProfile));
            }
            if (selectedCodegenOptionValues == null) {
                throw new ArgumentNullException(nameof(selectedCodegenOptionValues));
            }
            if (string.IsNullOrWhiteSpace(codegenToolPath)) {
                throw new ArgumentException("Codegen tool path must be provided.", nameof(codegenToolPath));
            }
            if (generatedCoreProjectPaths == null) {
                throw new ArgumentNullException(nameof(generatedCoreProjectPaths));
            }
            if (additionalPreprocessorSymbols == null) {
                throw new ArgumentNullException(nameof(additionalPreprocessorSymbols));
            }
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core output root must be provided.", nameof(generatedCoreRootPath));
            }
            if (codegenProfile.OutputLanguage != PlatformCodegenLanguage.Cpp) {
                throw new NotSupportedException($"The editor-owned regeneration service currently supports only C++ output, not '{codegenProfile.OutputLanguage}'.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            string helEngineRootPath = WorkspaceLocator.ResolveHelEngineRootPath();
            string fullCodegenToolPath = Path.GetFullPath(codegenToolPath);
            string generatedCoreOutputRoot = Path.GetFullPath(generatedCoreRootPath);
            string regenerationLogPath = ResolveGeneratedCoreRegenerationLogPath(generatedCoreOutputRoot);
            string helengineCoreProjectPath = Path.Combine(helEngineRootPath, "engine", "helengine.core", "helengine.core.csproj");
            string helengineShaderProjectPath = Path.Combine(helEngineRootPath, "engine", "helengine.shader", "helengine.shader.csproj");
            string helengineInputProjectPath = Path.Combine(helEngineRootPath, "engine", "helengine.input", "helengine.input.csproj");
            string helengineHelPhysicsProjectPath = Path.Combine(helEngineRootPath, "engine", "helengine.helphysics", "helengine.helphysics.csproj");
            string bundledRuntimeSupportRootPath = Path.Combine(
                Path.GetDirectoryName(fullCodegenToolPath) ?? throw new InvalidOperationException($"Unable to resolve the codegen tool directory from '{fullCodegenToolPath}'."),
                ".net.cpp");
            string scratchRootPath = ResolveGeneratedCoreScratchRootPath(generatedCoreOutputRoot, platformDefinition.PlatformId);
            string tempRoot = Path.Combine(scratchRootPath, Guid.NewGuid().ToString("N"));
            string shaderOutputRoot = Path.Combine(tempRoot, "shader");
            string portableInputOutputRoot = Path.Combine(tempRoot, "portable-input");
            string helPhysicsOutputRoot = Path.Combine(tempRoot, "helphysics");
            string externalProjectsOutputRoot = Path.Combine(tempRoot, "external");
            bool shouldRegenerateShaderProject = ShouldRegenerateShaderProject(platformDefinition, additionalPreprocessorSymbols);
            bool shouldRegeneratePhysics3DProject = ShouldRegeneratePhysics3DProject(additionalPreprocessorSymbols);

            if (!File.Exists(helengineCoreProjectPath)) {
                throw new FileNotFoundException($"Could not find helengine.core project at '{helengineCoreProjectPath}'.", helengineCoreProjectPath);
            }
            if (shouldRegenerateShaderProject && !File.Exists(helengineShaderProjectPath)) {
                throw new FileNotFoundException($"Could not find helengine.shader project at '{helengineShaderProjectPath}'.", helengineShaderProjectPath);
            }
            if (!File.Exists(helengineInputProjectPath)) {
                throw new FileNotFoundException($"Could not find helengine.input project at '{helengineInputProjectPath}'.", helengineInputProjectPath);
            }
            if (shouldRegeneratePhysics3DProject && !File.Exists(helengineHelPhysicsProjectPath)) {
                throw new FileNotFoundException($"Could not find helengine.helphysics project at '{helengineHelPhysicsProjectPath}'.", helengineHelPhysicsProjectPath);
            }
            if (!File.Exists(fullCodegenToolPath)) {
                throw new FileNotFoundException($"Could not find the bundled csharpcodegen executable at '{fullCodegenToolPath}'.", fullCodegenToolPath);
            }
            using EditorGeneratedCoreCache cache = string.IsNullOrWhiteSpace(cacheRootPath)
                ? null : new EditorGeneratedCoreCache(cacheRootPath, cancellationToken);
            List<string> cacheProjects = new() { helengineCoreProjectPath, helengineInputProjectPath };
            if (shouldRegenerateShaderProject) { cacheProjects.Add(helengineShaderProjectPath); }
            if (shouldRegeneratePhysics3DProject) { cacheProjects.Add(helengineHelPhysicsProjectPath); }
            List<string> cacheArguments = new();
            if (cache != null) {
                int builtInCount = cacheProjects.Count;
                foreach (string path in generatedCoreProjectPaths) {
                    if (string.IsNullOrWhiteSpace(path)) {
                        throw new InvalidOperationException("Generated-core project paths must not contain empty entries.");
                    }
                    cacheProjects.Add(Path.GetFullPath(path));
                }
                IReadOnlyList<string> cacheSymbols = CombineAdditionalPreprocessorSymbols(
                    ResolvePortableInputPreprocessorSymbols(platformDefinition), additionalPreprocessorSymbols);
                // Conversion reports and handoff files may contain absolute generated-core paths.
                for (int index = 0; index < cacheProjects.Count; index++) {
                    cacheArguments.AddRange(BuildArguments(cacheProjects[index], generatedCoreOutputRoot,
                        platformDefinition, codegenProfile, selectedCodegenOptionValues, cacheSymbols, index >= builtInCount));
                }
            }
            string cacheKey = cache == null ? null : ComputeCacheKey(platformDefinition.PlatformId, fullCodegenToolPath,
                cacheProjects, cacheArguments, regenerationLogPath, cancellationToken);
            if (cacheKey != null && cache.TryRestore(cacheKey, generatedCoreOutputRoot)) {
                AppendRegenerationLog(regenerationLogPath, "engine-cache-hit " + cacheKey);
                Console.WriteLine("[codegen] engine-cache-hit");
                return;
            }
            if (cache != null) {
                string reason = cacheKey == null ? "unsupported-inputs" : cache.MissReason;
                AppendRegenerationLog(regenerationLogPath, "engine-cache-miss " + reason);
                Console.WriteLine("[codegen] engine-cache-miss " + reason);
            }
            if (Directory.Exists(generatedCoreOutputRoot)) {
                Directory.Delete(generatedCoreOutputRoot, true);
            }
            Directory.CreateDirectory(generatedCoreOutputRoot);
            AppendRegenerationLog(regenerationLogPath, $"regeneration-start platform={platformDefinition.PlatformId} codegen={fullCodegenToolPath}");
            Exception regenerationException = null;
            try {
                IReadOnlyList<string> portableInputPreprocessorSymbols = ResolvePortableInputPreprocessorSymbols(platformDefinition);
                IReadOnlyList<string> combinedPreprocessorSymbols = CombineAdditionalPreprocessorSymbols(
                    portableInputPreprocessorSymbols,
                    additionalPreprocessorSymbols);
                AppendRegenerationLog(regenerationLogPath, $"project-start path={helengineCoreProjectPath}");
                RegenerateProject(
                    fullCodegenToolPath,
                    helengineCoreProjectPath,
                    generatedCoreOutputRoot,
                    platformDefinition,
                    codegenProfile,
                    selectedCodegenOptionValues,
                    combinedPreprocessorSymbols,
                    false,
                    regenerationLogPath,
                    cancellationToken);
                AppendRegenerationLog(regenerationLogPath, $"project-complete path={helengineCoreProjectPath}");
                if (shouldRegenerateShaderProject) {
                    AppendRegenerationLog(regenerationLogPath, $"project-start path={helengineShaderProjectPath}");
                    RegenerateProject(
                        fullCodegenToolPath,
                        helengineShaderProjectPath,
                        shaderOutputRoot,
                        platformDefinition,
                        codegenProfile,
                        selectedCodegenOptionValues,
                        combinedPreprocessorSymbols,
                        false,
                        regenerationLogPath,
                        cancellationToken);
                    AppendRegenerationLog(regenerationLogPath, $"project-complete path={helengineShaderProjectPath}");
                }
                AppendRegenerationLog(regenerationLogPath, $"project-start path={helengineInputProjectPath}");
                RegenerateProject(
                    fullCodegenToolPath,
                    helengineInputProjectPath,
                    portableInputOutputRoot,
                    platformDefinition,
                    codegenProfile,
                    selectedCodegenOptionValues,
                    combinedPreprocessorSymbols,
                    false,
                    regenerationLogPath,
                    cancellationToken);
                AppendRegenerationLog(regenerationLogPath, $"project-complete path={helengineInputProjectPath}");
                if (shouldRegenerateShaderProject) {
                    AppendRegenerationLog(regenerationLogPath, "merge-start shader");
                    MergeGeneratedSourceTree(shaderOutputRoot, generatedCoreOutputRoot);
                    MergeGeneratedConversionReport(shaderOutputRoot, generatedCoreOutputRoot);
                    AppendRegenerationLog(regenerationLogPath, "merge-complete shader");
                }
                AppendRegenerationLog(regenerationLogPath, "merge-start portable-input");
                MergeGeneratedSourceTree(portableInputOutputRoot, generatedCoreOutputRoot);
                MergeGeneratedConversionReport(portableInputOutputRoot, generatedCoreOutputRoot);
                AppendRegenerationLog(regenerationLogPath, "merge-complete portable-input");
                if (shouldRegeneratePhysics3DProject) {
                    AppendRegenerationLog(regenerationLogPath, $"project-start path={helengineHelPhysicsProjectPath}");
                    RegenerateProject(
                        fullCodegenToolPath,
                        helengineHelPhysicsProjectPath,
                        helPhysicsOutputRoot,
                        platformDefinition,
                        codegenProfile,
                        selectedCodegenOptionValues,
                        combinedPreprocessorSymbols,
                        false,
                        regenerationLogPath,
                        cancellationToken);
                    AppendRegenerationLog(regenerationLogPath, $"project-complete path={helengineHelPhysicsProjectPath}");
                    AppendRegenerationLog(regenerationLogPath, "merge-start helphysics");
                    MergeGeneratedSourceTree(helPhysicsOutputRoot, generatedCoreOutputRoot);
                    MergeGeneratedConversionReport(helPhysicsOutputRoot, generatedCoreOutputRoot);
                    AppendRegenerationLog(regenerationLogPath, "merge-complete helphysics");
                }
                AppendRegenerationLog(regenerationLogPath, "external-projects-start");
                RegenerateAdditionalGeneratedCoreProjects(
                    generatedCoreProjectPaths,
                    fullCodegenToolPath,
                    externalProjectsOutputRoot,
                    generatedCoreOutputRoot,
                    platformDefinition,
                    codegenProfile,
                    selectedCodegenOptionValues,
                    combinedPreprocessorSymbols,
                    regenerationLogPath,
                    cancellationToken);
                AppendRegenerationLog(regenerationLogPath, "external-projects-complete");
                AppendRegenerationLog(regenerationLogPath, "runtime-support-merge-start");
                MergeBundledRuntimeSupportTree(bundledRuntimeSupportRootPath, generatedCoreOutputRoot);
                AppendRegenerationLog(regenerationLogPath, "runtime-support-merge-complete");
                AppendRegenerationLog(regenerationLogPath, "runtime-module-support-start");
                EnsureGeneratedRuntimeModuleRegistrationSupport(generatedCoreOutputRoot);
                AppendRegenerationLog(regenerationLogPath, "runtime-module-support-complete");
                AppendRegenerationLog(regenerationLogPath, "deserializer-support-start");
                EnsureGeneratedRuntimeComponentDeserializerSupport(generatedCoreOutputRoot, platformDefinition.PlatformId);
                AppendRegenerationLog(regenerationLogPath, "deserializer-support-complete");
                AppendRegenerationLog(regenerationLogPath, "editor-only-generated-source-cleanup-start");
                DeleteEditorOnlyGeneratedSourceFiles(generatedCoreOutputRoot);
                AppendRegenerationLog(regenerationLogPath, "editor-only-generated-source-cleanup-complete");
                AppendRegenerationLog(regenerationLogPath, "unity-translation-unit-start");
                WriteGeneratedCoreTranslationUnit(generatedCoreOutputRoot);
                AppendRegenerationLog(regenerationLogPath, "unity-translation-unit-complete");
                if (cacheKey != null) {
                    string completedKey = ComputeCacheKey(platformDefinition.PlatformId, fullCodegenToolPath,
                        cacheProjects, cacheArguments, regenerationLogPath, cancellationToken);
                    if (completedKey == cacheKey) {
                        cache.Store(cacheKey, generatedCoreOutputRoot);
                        AppendRegenerationLog(regenerationLogPath, "engine-cache-published " + cacheKey);
                        Console.WriteLine("[codegen] engine-cache-published");
                    } else {
                        AppendRegenerationLog(regenerationLogPath, "engine-cache-not-published inputs-changed");
                        Console.WriteLine("[codegen] engine-cache-not-published: inputs changed during generation");
                    }
                }
            } catch (Exception ex) {
                regenerationException = ex;
                AppendRegenerationLog(regenerationLogPath, $"regeneration-failed {ex}");
                throw;
            } finally {
                AppendRegenerationLog(regenerationLogPath, $"cleanup-start path={tempRoot}");
                try {
                    DeleteDirectoryIfPresent(tempRoot);
                    AppendRegenerationLog(regenerationLogPath, $"cleanup-complete path={tempRoot}");
                } catch (Exception cleanupException) {
                    AppendRegenerationLog(regenerationLogPath, $"cleanup-failed {cleanupException}");
                    if (regenerationException != null) {
                        throw new AggregateException(
                            "Generated-core regeneration failed and its scratch workspace cleanup also failed.",
                            regenerationException,
                            cleanupException);
                    }
                    throw;
                }
            }
        }

        /// <summary>Disables optional reuse for inputs whose dependency tree cannot be safely inventoried.</summary>
        static string ComputeCacheKey(string platformId, string codegenTool, IReadOnlyList<string> projects,
            IReadOnlyList<string> arguments, string logPath, CancellationToken cancellationToken) {
            try { return EditorGeneratedCoreCacheInputs.Compute(platformId, codegenTool, projects, arguments, cancellationToken); }
            catch (NotSupportedException exception) {
                AppendRegenerationLog(logPath, "engine-cache-disabled " + exception.Message);
                Console.WriteLine("[codegen] engine-cache-disabled: " + exception.Message);
                return null;
            }
        }

        /// <summary>
        /// Regenerates one project into one output tree.
        /// </summary>
        /// <param name="fileName">Path to the codegen executable.</param>
        /// <param name="projectPath">Project path to convert.</param>
        /// <param name="outputRootPath">Output tree that receives the generated files.</param>
        /// <param name="platformDefinition">Typed platform metadata exposed by the active builder.</param>
        /// <param name="codegenProfile">Selected codegen profile metadata.</param>
        /// <param name="selectedCodegenOptionValues">Selected codegen option values persisted by the editor.</param>
        /// <param name="additionalPreprocessorSymbols">Feature symbols injected for portable-input compilation.</param>
        /// <param name="includeProjectDefinedPreprocessorSymbols">Whether project-defined preprocessor symbols should be included for the converted project.</param>
        /// <param name="regenerationLogPath">Persistent diagnostic log file that should receive the launched codegen command.</param>
        /// <param name="cancellationToken">Cancellation token that can stop regeneration cooperatively.</param>
        static void RegenerateProject(
            string fileName,
            string projectPath,
            string outputRootPath,
            PlatformDefinition platformDefinition,
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            IReadOnlyList<string> additionalPreprocessorSymbols,
            bool includeProjectDefinedPreprocessorSymbols,
            string regenerationLogPath,
            CancellationToken cancellationToken) {
            if (string.IsNullOrWhiteSpace(fileName)) {
                throw new ArgumentException("Codegen executable path must be provided.", nameof(fileName));
            }
            if (string.IsNullOrWhiteSpace(projectPath)) {
                throw new ArgumentException("Project path must be provided.", nameof(projectPath));
            }
            if (string.IsNullOrWhiteSpace(outputRootPath)) {
                throw new ArgumentException("Output root path must be provided.", nameof(outputRootPath));
            }
            if (platformDefinition == null) {
                throw new ArgumentNullException(nameof(platformDefinition));
            }
            if (codegenProfile == null) {
                throw new ArgumentNullException(nameof(codegenProfile));
            }
            if (selectedCodegenOptionValues == null) {
                throw new ArgumentNullException(nameof(selectedCodegenOptionValues));
            }
            if (additionalPreprocessorSymbols == null) {
                throw new ArgumentNullException(nameof(additionalPreprocessorSymbols));
            }
            if (string.IsNullOrWhiteSpace(regenerationLogPath)) {
                throw new ArgumentException("Regeneration log path must be provided.", nameof(regenerationLogPath));
            }

            List<string> arguments = BuildArguments(
                projectPath,
                outputRootPath,
                platformDefinition,
                codegenProfile,
                selectedCodegenOptionValues,
                additionalPreprocessorSymbols,
                includeProjectDefinedPreprocessorSymbols);

            string commandLine = $"{fileName} {string.Join(" ", arguments.Select(QuoteArgument))}";
            AppendRegenerationLog(regenerationLogPath, $"process-command {commandLine}");
            RunProcess(fileName, arguments, Path.GetDirectoryName(fileName) ?? Directory.GetCurrentDirectory(),
                platformDefinition.PlatformId, projectPath, regenerationLogPath, cancellationToken);
        }

        /// <summary>
        /// Regenerates the additional managed projects declared by one external platform plugin manifest and merges them into generated-core.
        /// </summary>
        /// <param name="generatedCoreProjectPaths">Managed project paths declared for generated-core merging.</param>
        /// <param name="fileName">Path to the codegen executable.</param>
        /// <param name="externalProjectsOutputRoot">Temporary root that receives generated output from the external projects.</param>
        /// <param name="generatedCoreOutputRoot">Combined generated-core output root.</param>
        /// <param name="platformDefinition">Typed platform metadata exposed by the active builder.</param>
        /// <param name="codegenProfile">Selected codegen profile metadata.</param>
        /// <param name="selectedCodegenOptionValues">Selected codegen option values persisted by the editor.</param>
        /// <param name="additionalPreprocessorSymbols">Feature symbols injected for conversion.</param>
        /// <param name="regenerationLogPath">Persistent diagnostic log file that should receive the launched codegen commands.</param>
        /// <param name="cancellationToken">Cancellation token that can stop regeneration cooperatively.</param>
        static void RegenerateAdditionalGeneratedCoreProjects(
            IReadOnlyList<string> generatedCoreProjectPaths,
            string fileName,
            string externalProjectsOutputRoot,
            string generatedCoreOutputRoot,
            PlatformDefinition platformDefinition,
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            IReadOnlyList<string> additionalPreprocessorSymbols,
            string regenerationLogPath,
            CancellationToken cancellationToken) {
            if (generatedCoreProjectPaths == null) {
                throw new ArgumentNullException(nameof(generatedCoreProjectPaths));
            }
            if (generatedCoreProjectPaths.Count == 0) {
                return;
            }

            for (int index = 0; index < generatedCoreProjectPaths.Count; index++) {
                string projectPath = generatedCoreProjectPaths[index];
                if (string.IsNullOrWhiteSpace(projectPath)) {
                    throw new InvalidOperationException("Generated-core project paths must not contain empty entries.");
                }
                if (!File.Exists(projectPath)) {
                    throw new FileNotFoundException($"Generated-core managed project '{projectPath}' was not found.", projectPath);
                }

                string projectOutputRoot = Path.Combine(externalProjectsOutputRoot, index.ToString("D2"));
                RestoreRuntimeProject(projectPath, platformDefinition.PlatformId, regenerationLogPath, cancellationToken);
                RegenerateProject(
                    fileName,
                    projectPath,
                    projectOutputRoot,
                    platformDefinition,
                    codegenProfile,
                    selectedCodegenOptionValues,
                    additionalPreprocessorSymbols,
                    true,
                    regenerationLogPath,
                    cancellationToken);
                MergeExternalGeneratedProjectSourceTree(projectPath, projectOutputRoot, generatedCoreOutputRoot);
                MergeGeneratedConversionReport(projectOutputRoot, generatedCoreOutputRoot);
            }
        }

        /// <summary>
        /// Builds one codegen command-line argument list from the selected platform and codegen settings.
        /// </summary>
        /// <param name="projectPath">Project path to convert.</param>
        /// <param name="outputRootPath">Output tree that receives the generated files.</param>
        /// <param name="platformDefinition">Typed platform metadata exposed by the active builder.</param>
        /// <param name="codegenProfile">Selected codegen profile metadata.</param>
        /// <param name="selectedCodegenOptionValues">Selected codegen option values persisted by the editor.</param>
        /// <param name="additionalPreprocessorSymbols">Feature symbols injected for portable-input compilation.</param>
        /// <param name="includeProjectDefinedPreprocessorSymbols">Whether project-defined preprocessor symbols should be included for the converted project.</param>
        /// <returns>Ordered codegen process arguments.</returns>
        internal static List<string> BuildArguments(
            string projectPath,
            string outputRootPath,
            PlatformDefinition platformDefinition,
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            IReadOnlyList<string> additionalPreprocessorSymbols,
            bool includeProjectDefinedPreprocessorSymbols) {
            if (string.IsNullOrWhiteSpace(projectPath)) {
                throw new ArgumentException("Project path must be provided.", nameof(projectPath));
            }
            if (string.IsNullOrWhiteSpace(outputRootPath)) {
                throw new ArgumentException("Output root path must be provided.", nameof(outputRootPath));
            }
            if (platformDefinition == null) {
                throw new ArgumentNullException(nameof(platformDefinition));
            }
            if (codegenProfile == null) {
                throw new ArgumentNullException(nameof(codegenProfile));
            }
            if (selectedCodegenOptionValues == null) {
                throw new ArgumentNullException(nameof(selectedCodegenOptionValues));
            }
            if (additionalPreprocessorSymbols == null) {
                throw new ArgumentNullException(nameof(additionalPreprocessorSymbols));
            }

            List<string> arguments = [
                "--cpp",
                "--project",
                projectPath,
                "--output",
                outputRootPath,
                "--feature-catalog",
                ResolveHelengineFeatureCatalogPath(),
                "--platform",
                platformDefinition.PlatformId,
                "--language",
                codegenProfile.OutputLanguage.ToString().ToLowerInvariant(),
                "--endianness",
                codegenProfile.Endianness == PlatformSerializationEndianness.LittleEndian ? "little" : "big",
                "--set",
                $"include-project-defined-preprocessor-symbols={(includeProjectDefinedPreprocessorSymbols ? "true" : "false")}"
            ];

            IReadOnlyDictionary<string, string> effectiveCodegenOptionValues = ResolveEffectiveCodegenOptionValues(
                codegenProfile,
                selectedCodegenOptionValues);

            if (effectiveCodegenOptionValues.TryGetValue(PlatformCodegenSettingIds.PresetId, out string presetId)
                && !string.IsNullOrWhiteSpace(presetId)) {
                arguments.Add("--preset");
                arguments.Add(presetId);
            }

            foreach (KeyValuePair<string, string> selectedOption in effectiveCodegenOptionValues.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)) {
                if (string.IsNullOrWhiteSpace(selectedOption.Key)
                    || string.Equals(selectedOption.Key, "additional-preprocessor-symbols", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(selectedOption.Key, PlatformCodegenSettingIds.PresetId, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                arguments.Add("--set");
                arguments.Add($"{selectedOption.Key}={selectedOption.Value}");
            }

            string combinedPreprocessorSymbols = CombinePreprocessorSymbols(
                selectedCodegenOptionValues,
                additionalPreprocessorSymbols);
            if (!string.IsNullOrWhiteSpace(combinedPreprocessorSymbols)) {
                arguments.Add("--set");
                arguments.Add($"additional-preprocessor-symbols={combinedPreprocessorSymbols}");
            }

            return arguments;
        }

        /// <summary>
        /// Resolves the effective codegen option values by overlaying editor-selected overrides onto the active profile defaults.
        /// </summary>
        /// <param name="codegenProfile">Active codegen profile whose defaults should be forwarded to codegen.</param>
        /// <param name="selectedCodegenOptionValues">Editor-selected codegen option overrides.</param>
        /// <returns>One dictionary containing profile defaults plus explicit overrides.</returns>
        static IReadOnlyDictionary<string, string> ResolveEffectiveCodegenOptionValues(
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues) {
            if (codegenProfile == null) {
                throw new ArgumentNullException(nameof(codegenProfile));
            }
            if (selectedCodegenOptionValues == null) {
                throw new ArgumentNullException(nameof(selectedCodegenOptionValues));
            }

            Dictionary<string, string> effectiveValues = new(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < codegenProfile.Settings.Length; index++) {
                PlatformSettingDefinition setting = codegenProfile.Settings[index];
                if (setting == null || string.IsNullOrWhiteSpace(setting.SettingId) || string.IsNullOrWhiteSpace(setting.DefaultValue)) {
                    continue;
                }

                effectiveValues[setting.SettingId] = setting.DefaultValue;
            }

            foreach (KeyValuePair<string, string> selectedOption in selectedCodegenOptionValues) {
                if (string.IsNullOrWhiteSpace(selectedOption.Key) || string.IsNullOrWhiteSpace(selectedOption.Value)) {
                    continue;
                }

                effectiveValues[selectedOption.Key] = selectedOption.Value;
            }

            return effectiveValues;
        }

        /// <summary>
        /// Resolves the checked-in helengine codegen feature catalog path beneath the active HelEngine source root.
        /// </summary>
        /// <returns>Absolute path to the helengine feature catalog file.</returns>
        internal static string ResolveHelengineFeatureCatalogPath() {
            string helEngineRootPath = new EditorSourceBuildWorkspaceLocator().ResolveHelEngineRootPath();
            string featureCatalogPath = Path.Combine(
                helEngineRootPath,
                "engine",
                "helengine.editor",
                "codegen",
                "features",
                "helengine-feature-catalog.json");
            if (!File.Exists(featureCatalogPath)) {
                throw new FileNotFoundException(
                    "Could not locate the checked-in helengine codegen feature catalog.",
                    featureCatalogPath);
            }

            return featureCatalogPath;
        }

        /// <summary>
        /// Returns the feature symbols used by portable input codegen for one platform.
        /// </summary>
        /// <param name="platformDefinition">Typed platform metadata exposed by the active builder.</param>
        /// <returns>Preprocessor symbols that should be supplied to the input codegen run.</returns>
        internal static IReadOnlyList<string> ResolvePortableInputPreprocessorSymbols(PlatformDefinition platformDefinition) {
            return EditorPlatformPreprocessorSymbolService.ResolvePortableInputSymbols(platformDefinition);
        }

        /// <summary>
        /// Combines multiple preprocessor symbol sources into one ordered unique list.
        /// </summary>
        /// <param name="firstSymbols">Primary symbol source.</param>
        /// <param name="secondSymbols">Secondary symbol source.</param>
        /// <returns>Ordered unique symbol list.</returns>
        internal static IReadOnlyList<string> CombineAdditionalPreprocessorSymbols(
            IReadOnlyList<string> firstSymbols,
            IReadOnlyList<string> secondSymbols) {
            if (firstSymbols == null) {
                throw new ArgumentNullException(nameof(firstSymbols));
            }
            if (secondSymbols == null) {
                throw new ArgumentNullException(nameof(secondSymbols));
            }

            List<string> combinedSymbols = new List<string>();
            AddUniqueSymbols(combinedSymbols, firstSymbols);
            AddUniqueSymbols(combinedSymbols, secondSymbols);
            return combinedSymbols;
        }

        /// <summary>
        /// Determines whether the current platform requires generated shader runtime sources.
        /// </summary>
        /// <param name="platformDefinition">Target platform definition being regenerated.</param>
        /// <returns>True when the target runtime supports the generated shader subsystem.</returns>
        internal static bool ShouldRegenerateShaderProject(PlatformDefinition platformDefinition) {
            return ShouldRegenerateShaderProject(platformDefinition, []);
        }

        /// <summary>
        /// Determines whether the current platform requires generated shader runtime sources, honoring a
        /// force-disabled shaders feature so shaderless consoles never transpile the shader project.
        /// </summary>
        /// <param name="platformDefinition">Target platform definition being regenerated.</param>
        /// <param name="additionalPreprocessorSymbols">Preprocessor symbols selected for the regeneration, including disabled-feature symbols.</param>
        /// <returns>True when the target runtime supports the generated shader subsystem.</returns>
        internal static bool ShouldRegenerateShaderProject(PlatformDefinition platformDefinition, IReadOnlyList<string> additionalPreprocessorSymbols) {
            if (platformDefinition == null) {
                throw new ArgumentNullException(nameof(platformDefinition));
            }
            if (additionalPreprocessorSymbols == null) {
                throw new ArgumentNullException(nameof(additionalPreprocessorSymbols));
            }

            string disabledShadersSymbol = EditorPlatformPreprocessorSymbolService.BuildDisabledFeatureSymbol("shaders");
            for (int index = 0; index < additionalPreprocessorSymbols.Count; index++) {
                if (string.Equals(additionalPreprocessorSymbols[index], disabledShadersSymbol, StringComparison.Ordinal)) {
                    return false;
                }
            }

            return !string.Equals(platformDefinition.PlatformId, "ps2", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(platformDefinition.PlatformId, "psp", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns whether scene-derived preprocessor symbols require the 3D physics project in the generated native core.
        /// </summary>
        /// <param name="additionalPreprocessorSymbols">Scene-derived symbols forwarded to generated-core regeneration.</param>
        /// <returns>True when physics scene features require native physics runtime sources.</returns>
        internal static bool ShouldRegeneratePhysics3DProject(IReadOnlyList<string> additionalPreprocessorSymbols) {
            if (additionalPreprocessorSymbols == null) {
                throw new ArgumentNullException(nameof(additionalPreprocessorSymbols));
            }

            for (int index = 0; index < additionalPreprocessorSymbols.Count; index++) {
                string symbol = additionalPreprocessorSymbols[index];
                if (string.Equals(symbol, PhysicsSceneFeatureSymbolCatalog3D.SceneFeatureStrippingSymbol, StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Refreshes one external runtime project's conditional reference graph before Roslyn opens it, replacing managed tooling restore metadata in the same output.
        /// </summary>
        /// <param name="projectPath">Absolute existing managed project selected by the platform's generated-core project list.</param>
        /// <param name="platformId">Build target whose session environment also applies to restore.</param>
        /// <param name="regenerationLogPath">Existing build log receiving the actual restore command and SDK diagnostics.</param>
        /// <param name="cancellationToken">Cancellation that stops the owned SDK child before conversion continues.</param>
        static void RestoreRuntimeProject(string projectPath, string platformId, string regenerationLogPath, CancellationToken cancellationToken) {
            if (!Path.IsPathFullyQualified(projectPath)) {
                throw new ArgumentException("Native runtime restore requires an absolute managed project path.", nameof(projectPath));
            }
            string directory = Path.GetDirectoryName(projectPath)
                ?? throw new InvalidOperationException("Native runtime restore requires the managed project's directory.");
            List<string> arguments = ["restore", projectPath, "--force-evaluate", "-p:HelEngineNativeRuntime=true", "--verbosity", "quiet"];
            AppendRegenerationLog(regenerationLogPath, "runtime-restore dotnet " + string.Join(" ", arguments.Select(QuoteArgument)));
            RunProcess("dotnet", arguments, directory, platformId, projectPath, regenerationLogPath, cancellationToken);
        }

        /// <summary>
        /// Runs one process and throws when it fails.
        /// </summary>
        /// <param name="fileName">Executable path.</param>
        /// <param name="arguments">Process arguments.</param>
        /// <param name="workingDirectory">Current working directory for the process.</param>
        /// <param name="platformId">Target selecting the same child environment as the generated-core fingerprint.</param>
        /// <param name="projectPath">Absolute path of the project being converted by the launched codegen process.</param>
        /// <param name="regenerationLogPath">Absolute path of the persistent regeneration log for the active build.</param>
        /// <param name="cancellationToken">Cancellation token that can stop the process wait loop.</param>
        static void RunProcess(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            string platformId,
            string projectPath,
            string regenerationLogPath,
            CancellationToken cancellationToken) {
            string displayArguments = string.Join(" ", arguments.Select(QuoteArgument));
            ProcessStartInfo startInfo = new ProcessStartInfo {
                FileName = fileName,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            EditorGeneratedCoreCacheInputs.PrepareEnvironment(platformId, startInfo.Environment);
            // Generated players consume runtime sources from each existing project; tooling-only references remain managed.
            startInfo.Environment["HelEngineNativeRuntime"] = "true";
            // Exclude the optional painting dependency from the MSBuild graph as well as the portable sources.
            if (arguments.Any(argument => argument.StartsWith("additional-preprocessor-symbols=", StringComparison.Ordinal)
                && argument.Substring("additional-preprocessor-symbols=".Length).Split(';').Contains("HELENGINE_RUNTIME_NO_PAINTING"))) {
                startInfo.Environment["HelEngineOmitPainting"] = "true";
            }
            for (int index = 0; index < arguments.Count; index++) {
                startInfo.ArgumentList.Add(arguments[index]);
            }

            using CodegenProcessDiagnosticReporter reporter = new(
                projectPath,
                regenerationLogPath,
                Console.WriteLine,
                Console.Error.WriteLine);
            NativeProcessRunResult result = new NativeProcessRunner().Run(
                startInfo,
                cancellationToken,
                reporter.ReportOutputLine,
                reporter.ReportProcessStarted,
                captureOutput: false);
            if (result.ExitCode != 0) {
                throw new InvalidOperationException($"Process '{fileName} {displayArguments}' failed with exit code {result.ExitCode}.");
            }
        }

        /// <summary>
        /// Resolves the platform-owned scratch root beside the generated-core output so concurrent builds remain isolated inside their own workspaces.
        /// </summary>
        /// <param name="generatedCoreOutputRoot">Absolute generated-core output directory owned by the active platform build workspace.</param>
        /// <param name="platformId">Stable platform identifier used to separate scratch trees within the workspace.</param>
        /// <returns>The workspace-owned directory under which one regeneration run may create its unique scratch directory.</returns>
        internal static string ResolveGeneratedCoreScratchRootPath(string generatedCoreOutputRoot, string platformId) {
            if (string.IsNullOrWhiteSpace(generatedCoreOutputRoot)) {
                throw new ArgumentException("Generated core output root must be provided.", nameof(generatedCoreOutputRoot));
            }
            if (string.IsNullOrWhiteSpace(platformId)) {
                throw new ArgumentException("Platform identifier must be provided.", nameof(platformId));
            }

            string fullGeneratedCoreOutputRoot = Path.GetFullPath(generatedCoreOutputRoot);
            string buildWorkspaceRootPath = Path.GetDirectoryName(fullGeneratedCoreOutputRoot)
                ?? throw new InvalidOperationException($"Unable to resolve the build workspace containing generated-core output '{fullGeneratedCoreOutputRoot}'.");
            return Path.Combine(buildWorkspaceRootPath, "generated-core-scratch", platformId);
        }

        /// <summary>
        /// Deletes one regeneration scratch directory tree when it exists.
        /// </summary>
        /// <param name="path">Scratch directory path to delete.</param>
        static void DeleteDirectoryIfPresent(string path) {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) {
                Directory.Delete(path, true);
            }
        }

        /// <summary>
        /// Resolves the diagnostic regeneration log path that sits alongside one build workspace.
        /// </summary>
        /// <param name="generatedCoreOutputRoot">Absolute generated core output root.</param>
        /// <returns>Absolute log file path.</returns>
        static string ResolveGeneratedCoreRegenerationLogPath(string generatedCoreOutputRoot) {
            if (string.IsNullOrWhiteSpace(generatedCoreOutputRoot)) {
                throw new ArgumentException("Generated core output root must be provided.", nameof(generatedCoreOutputRoot));
            }

            string executionRootPath = Path.GetDirectoryName(generatedCoreOutputRoot)
                ?? throw new InvalidOperationException($"Could not resolve the execution root for generated-core path '{generatedCoreOutputRoot}'.");
            string logsRootPath = Path.Combine(executionRootPath, "logs");
            Directory.CreateDirectory(logsRootPath);
            return Path.Combine(logsRootPath, "generated-core-regeneration.log");
        }

        /// <summary>
        /// Appends one timestamped diagnostic line to the generated-core regeneration log.
        /// </summary>
        /// <param name="logPath">Absolute regeneration log path.</param>
        /// <param name="message">Diagnostic message to append.</param>
        internal static void AppendRegenerationLog(string logPath, string message) {
            if (string.IsNullOrWhiteSpace(logPath)) {
                throw new ArgumentException("Log path must be provided.", nameof(logPath));
            }
            if (string.IsNullOrWhiteSpace(message)) {
                throw new ArgumentException("Log message must be provided.", nameof(message));
            }

            string timestampedMessage = $"{DateTime.UtcNow:O} {message}{Environment.NewLine}";
            File.AppendAllText(logPath, timestampedMessage);
        }

        /// <summary>
        /// Copies the portable input source files into the combined native output tree.
        /// </summary>
        /// <param name="sourceRootPath">Temporary portable-input output root.</param>
        /// <param name="destinationRootPath">Combined generated-core output root.</param>
        internal static void MergeGeneratedSourceTree(string sourceRootPath, string destinationRootPath) {
            if (string.IsNullOrWhiteSpace(sourceRootPath)) {
                throw new ArgumentException("Source root path must be provided.", nameof(sourceRootPath));
            }
            if (string.IsNullOrWhiteSpace(destinationRootPath)) {
                throw new ArgumentException("Destination root path must be provided.", nameof(destinationRootPath));
            }

            if (!Directory.Exists(sourceRootPath)) {
                return;
            }

            string[] sourceFiles = Directory.GetFiles(sourceRootPath, "*", SearchOption.AllDirectories);
            Array.Sort(sourceFiles, StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < sourceFiles.Length; index++) {
                string sourceFilePath = sourceFiles[index];
                if (!ShouldMergeGeneratedSourceFile(sourceFilePath)) {
                    continue;
                }

                string relativePath = Path.GetRelativePath(sourceRootPath, sourceFilePath);
                string destinationFilePath = Path.Combine(destinationRootPath, relativePath);
                string? destinationDirectoryPath = Path.GetDirectoryName(destinationFilePath);
                if (!string.IsNullOrWhiteSpace(destinationDirectoryPath)) {
                    Directory.CreateDirectory(destinationDirectoryPath);
                }

                File.Copy(sourceFilePath, destinationFilePath, true);
            }
        }

        /// <summary>
        /// Merges only the generated native files that correspond to source files physically owned by one external generated-core project.
        /// </summary>
        /// <param name="projectPath">Managed project path that produced the generated source tree.</param>
        /// <param name="sourceRootPath">Generated output root for the external project.</param>
        /// <param name="destinationRootPath">Combined generated-core output root.</param>
        internal static void MergeExternalGeneratedProjectSourceTree(string projectPath, string sourceRootPath, string destinationRootPath) {
            if (string.IsNullOrWhiteSpace(projectPath)) {
                throw new ArgumentException("Project path must be provided.", nameof(projectPath));
            }
            if (string.IsNullOrWhiteSpace(sourceRootPath)) {
                throw new ArgumentException("Source root path must be provided.", nameof(sourceRootPath));
            }
            if (string.IsNullOrWhiteSpace(destinationRootPath)) {
                throw new ArgumentException("Destination root path must be provided.", nameof(destinationRootPath));
            }
            if (!Directory.Exists(sourceRootPath)) {
                return;
            }

            string projectDirectoryPath = Path.GetDirectoryName(projectPath)
                ?? throw new InvalidOperationException($"Could not resolve the directory for generated-core project '{projectPath}'.");
            HashSet<string> ownedGeneratedBaseNames = DiscoverExternalGeneratedProjectOwnedBaseNames(projectDirectoryPath);
            if (ownedGeneratedBaseNames.Count < 1) {
                return;
            }

            string[] sourceFiles = Directory.GetFiles(sourceRootPath, "*", SearchOption.AllDirectories);
            Array.Sort(sourceFiles, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> sourceFilesByFileName = BuildGeneratedSourceLookup(sourceFiles);
            HashSet<string> copiedRelativePaths = new(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < sourceFiles.Length; index++) {
                string sourceFilePath = sourceFiles[index];
                if (!ShouldMergeGeneratedSourceFile(sourceFilePath)) {
                    continue;
                }

                string sourceBaseName = Path.GetFileNameWithoutExtension(sourceFilePath);
                if (!ownedGeneratedBaseNames.Contains(sourceBaseName)) {
                    continue;
                }

                CopyGeneratedSourceFile(sourceRootPath, destinationRootPath, sourceFilePath, copiedRelativePaths);
            }

            CopyTransitiveExternalGeneratedDependencies(sourceRootPath, destinationRootPath, sourceFilesByFileName, copiedRelativePaths);
        }

        /// <summary>
        /// Discovers the generated native base names that belong to one external managed project by enumerating the project-owned source files under its directory.
        /// </summary>
        /// <param name="projectDirectoryPath">Directory that owns the external generated-core project file.</param>
        /// <returns>Set of generated native file base names that should be merged into generated-core.</returns>
        static HashSet<string> DiscoverExternalGeneratedProjectOwnedBaseNames(string projectDirectoryPath) {
            if (string.IsNullOrWhiteSpace(projectDirectoryPath)) {
                throw new ArgumentException("Project directory path must be provided.", nameof(projectDirectoryPath));
            }
            if (!Directory.Exists(projectDirectoryPath)) {
                return new HashSet<string>(StringComparer.Ordinal);
            }

            HashSet<string> ownedBaseNames = new(StringComparer.Ordinal);
            string[] sourceFiles = Directory.GetFiles(projectDirectoryPath, "*.cs", SearchOption.AllDirectories);
            Array.Sort(sourceFiles, StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < sourceFiles.Length; index++) {
                string sourceFilePath = sourceFiles[index];
                if (IsGeneratedCoreProjectInfrastructurePath(sourceFilePath)) {
                    continue;
                }

                ownedBaseNames.Add(Path.GetFileNameWithoutExtension(sourceFilePath));
            }

            return ownedBaseNames;
        }

        /// <summary>
        /// Returns whether one source path belongs to build output or intermediate directories that should not influence external generated-core ownership.
        /// </summary>
        /// <param name="sourceFilePath">Absolute source file path under the external project directory.</param>
        /// <returns>True when the file belongs to infrastructure directories rather than authored project code.</returns>
        static bool IsGeneratedCoreProjectInfrastructurePath(string sourceFilePath) {
            if (string.IsNullOrWhiteSpace(sourceFilePath)) {
                return true;
            }

            string normalizedPath = sourceFilePath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            string binSegment = Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar;
            if (normalizedPath.IndexOf(binSegment, StringComparison.OrdinalIgnoreCase) >= 0) {
                return true;
            }

            string objSegment = Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar;
            if (normalizedPath.IndexOf(objSegment, StringComparison.OrdinalIgnoreCase) >= 0) {
                return true;
            }

            string pluginSegment = Path.DirectorySeparatorChar + "Plugin" + Path.DirectorySeparatorChar;
            if (normalizedPath.IndexOf(pluginSegment, StringComparison.OrdinalIgnoreCase) >= 0) {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Builds one lookup keyed by generated file name for all source artifacts emitted by one generated project conversion.
        /// </summary>
        /// <param name="sourceFiles">All generated source artifacts emitted for one project.</param>
        /// <returns>Dictionary keyed by generated file name.</returns>
        static Dictionary<string, string> BuildGeneratedSourceLookup(string[] sourceFiles) {
            Dictionary<string, string> sourceFilesByFileName = new(StringComparer.Ordinal);
            for (int index = 0; index < sourceFiles.Length; index++) {
                string sourceFilePath = sourceFiles[index];
                if (!ShouldMergeGeneratedSourceFile(sourceFilePath)) {
                    continue;
                }

                string fileName = Path.GetFileName(sourceFilePath);
                if (!sourceFilesByFileName.ContainsKey(fileName)) {
                    sourceFilesByFileName.Add(fileName, sourceFilePath);
                }
            }

            return sourceFilesByFileName;
        }

        /// <summary>
        /// Copies one generated source artifact into the combined generated-core root and tracks the copied relative path for dependency expansion.
        /// </summary>
        /// <param name="sourceRootPath">Generated output root for the external project.</param>
        /// <param name="destinationRootPath">Combined generated-core output root.</param>
        /// <param name="sourceFilePath">Generated source artifact that should be copied.</param>
        /// <param name="copiedRelativePaths">Relative paths already copied from the external project output.</param>
        static void CopyGeneratedSourceFile(
            string sourceRootPath,
            string destinationRootPath,
            string sourceFilePath,
            HashSet<string> copiedRelativePaths) {
            string relativePath = Path.GetRelativePath(sourceRootPath, sourceFilePath);
            string destinationFilePath = Path.Combine(destinationRootPath, relativePath);
            string? destinationDirectoryPath = Path.GetDirectoryName(destinationFilePath);
            if (!string.IsNullOrWhiteSpace(destinationDirectoryPath)) {
                Directory.CreateDirectory(destinationDirectoryPath);
            }

            File.Copy(sourceFilePath, destinationFilePath, true);
            copiedRelativePaths.Add(relativePath.Replace('\\', '/'));
        }

        /// <summary>
        /// Copies only the generated dependency files that are actually referenced by the external project artifacts already merged into generated-core.
        /// </summary>
        /// <param name="sourceRootPath">Generated output root for the external project.</param>
        /// <param name="destinationRootPath">Combined generated-core output root.</param>
        /// <param name="sourceFilesByFileName">Generated source lookup keyed by file name.</param>
        /// <param name="copiedRelativePaths">Relative paths already copied from the external project output.</param>
        static void CopyTransitiveExternalGeneratedDependencies(
            string sourceRootPath,
            string destinationRootPath,
            Dictionary<string, string> sourceFilesByFileName,
            HashSet<string> copiedRelativePaths) {
            Queue<string> pendingRelativePaths = new Queue<string>(copiedRelativePaths.OrderBy(value => value, StringComparer.OrdinalIgnoreCase));
            while (pendingRelativePaths.Count > 0) {
                string relativePath = pendingRelativePaths.Dequeue();
                string destinationFilePath = Path.Combine(destinationRootPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(destinationFilePath)) {
                    continue;
                }

                string extension = Path.GetExtension(destinationFilePath);
                if (!string.Equals(extension, ".cpp", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(extension, ".hpp", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                string[] lines = File.ReadAllLines(destinationFilePath);
                for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++) {
                    string includeFileName = TryParseQuotedIncludeFileName(lines[lineIndex]);
                    if (string.IsNullOrWhiteSpace(includeFileName)) {
                        continue;
                    }
                    if (includeFileName.IndexOf('/') >= 0 || includeFileName.IndexOf('\\') >= 0) {
                        continue;
                    }
                    if (!includeFileName.EndsWith(".hpp", StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }
                    if (File.Exists(Path.Combine(destinationRootPath, includeFileName))) {
                        continue;
                    }
                    if (!sourceFilesByFileName.TryGetValue(includeFileName, out string dependencyHeaderPath)) {
                        continue;
                    }

                    string dependencyHeaderRelativePath = Path.GetRelativePath(sourceRootPath, dependencyHeaderPath).Replace('\\', '/');
                    if (!copiedRelativePaths.Contains(dependencyHeaderRelativePath)) {
                        CopyGeneratedSourceFile(sourceRootPath, destinationRootPath, dependencyHeaderPath, copiedRelativePaths);
                        pendingRelativePaths.Enqueue(dependencyHeaderRelativePath);
                    }

                    string dependencySourceFileName = Path.GetFileNameWithoutExtension(includeFileName) + ".cpp";
                    if (!sourceFilesByFileName.TryGetValue(dependencySourceFileName, out string dependencySourcePath)) {
                        continue;
                    }

                    string dependencySourceRelativePath = Path.GetRelativePath(sourceRootPath, dependencySourcePath).Replace('\\', '/');
                    if (copiedRelativePaths.Contains(dependencySourceRelativePath)) {
                        continue;
                    }

                    CopyGeneratedSourceFile(sourceRootPath, destinationRootPath, dependencySourcePath, copiedRelativePaths);
                    pendingRelativePaths.Enqueue(dependencySourceRelativePath);
                }
            }
        }

        /// <summary>
        /// Merges one generated conversion report into the combined generated-core report so feature summaries and native feature manifests reflect all merged projects.
        /// </summary>
        /// <param name="sourceRootPath">Temporary generated output root that may contain a conversion report.</param>
        /// <param name="destinationRootPath">Combined generated-core output root that should receive the merged report.</param>
        internal static void MergeGeneratedConversionReport(string sourceRootPath, string destinationRootPath) {
            if (string.IsNullOrWhiteSpace(sourceRootPath)) {
                throw new ArgumentException("Source root path must be provided.", nameof(sourceRootPath));
            }
            if (string.IsNullOrWhiteSpace(destinationRootPath)) {
                throw new ArgumentException("Destination root path must be provided.", nameof(destinationRootPath));
            }

            string sourceReportPath = Path.Combine(sourceRootPath, "cpp-conversion-report.json");
            if (!File.Exists(sourceReportPath)) {
                return;
            }

            string destinationReportPath = Path.Combine(destinationRootPath, "cpp-conversion-report.json");
            if (!File.Exists(destinationReportPath)) {
                File.Copy(sourceReportPath, destinationReportPath, false);
                return;
            }

            JsonObject sourceReport = JsonNode.Parse(File.ReadAllText(sourceReportPath)) as JsonObject
                ?? throw new InvalidOperationException($"Generated conversion report '{sourceReportPath}' did not contain a valid JSON object.");
            JsonObject destinationReport = JsonNode.Parse(File.ReadAllText(destinationReportPath)) as JsonObject
                ?? throw new InvalidOperationException($"Generated conversion report '{destinationReportPath}' did not contain a valid JSON object.");

            JsonObject destinationBuildFeatures = GetOrCreateBuildFeaturesObject(destinationReport);
            JsonObject sourceBuildFeatures = GetOrCreateBuildFeaturesObject(sourceReport);
            MergeFeatureDecisionArray(destinationBuildFeatures, sourceBuildFeatures);
            MergeFeatureMetadataArray(destinationBuildFeatures, sourceBuildFeatures, "detectedRoots");
            MergeFeatureMetadataArray(destinationBuildFeatures, sourceBuildFeatures, "conflicts");

            File.WriteAllText(destinationReportPath, destinationReport.ToJsonString(new JsonSerializerOptions {
                WriteIndented = true
            }));
        }

        /// <summary>
        /// Copies bundled codegen runtime support files into the generated output tree when conversion output omitted them.
        /// </summary>
        /// <param name="bundledRuntimeSupportRootPath">Bundled runtime support root that ships beside the codegen executable.</param>
        /// <param name="destinationRootPath">Combined generated-core output root that must become self-contained.</param>
        internal static void MergeBundledRuntimeSupportTree(string bundledRuntimeSupportRootPath, string destinationRootPath) {
            if (string.IsNullOrWhiteSpace(bundledRuntimeSupportRootPath)) {
                throw new ArgumentException("Bundled runtime support root path must be provided.", nameof(bundledRuntimeSupportRootPath));
            }
            if (string.IsNullOrWhiteSpace(destinationRootPath)) {
                throw new ArgumentException("Destination root path must be provided.", nameof(destinationRootPath));
            }

            if (!Directory.Exists(bundledRuntimeSupportRootPath)) {
                return;
            }

            string[] sourceFiles = Directory.GetFiles(bundledRuntimeSupportRootPath, "*", SearchOption.AllDirectories);
            Array.Sort(sourceFiles, StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < sourceFiles.Length; index++) {
                string sourceFilePath = sourceFiles[index];
                if (!ShouldMergeGeneratedSourceFile(sourceFilePath)) {
                    continue;
                }

                string relativePath = Path.GetRelativePath(bundledRuntimeSupportRootPath, sourceFilePath);
                string destinationFilePath = Path.Combine(destinationRootPath, relativePath);
                if (File.Exists(destinationFilePath)) {
                    continue;
                }

                string? destinationDirectoryPath = Path.GetDirectoryName(destinationFilePath);
                if (!string.IsNullOrWhiteSpace(destinationDirectoryPath)) {
                    Directory.CreateDirectory(destinationDirectoryPath);
                }

                File.Copy(sourceFilePath, destinationFilePath, false);
            }
        }

        /// <summary>
        /// Ensures generated runtime component deserializer support files exist in one generated core source tree.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        /// <param name="platformId">Target platform identifier reserved for future generator-owned specialization hooks.</param>
        internal static void EnsureGeneratedRuntimeComponentDeserializerSupport(string generatedCoreRootPath, string platformId) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }

            if (!Directory.Exists(generatedCoreRootPath)) {
                return;
            }

            string generatedRuntimeComponentRegistrationSourcePath = Path.Combine(
                generatedCoreRootPath,
                "GeneratedRuntimeComponentDeserializerRegistration.cpp");
            if (!File.Exists(generatedRuntimeComponentRegistrationSourcePath)) {
                EmitGeneratedAutomaticRuntimeComponentDeserializers(generatedCoreRootPath);
            }
        }

        /// <summary>
        /// Ensures generated runtime module registration support files exist in one generated core source tree.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        internal static void EnsureGeneratedRuntimeModuleRegistrationSupport(string generatedCoreRootPath) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }

            Directory.CreateDirectory(generatedCoreRootPath);
            File.WriteAllText(
                Path.Combine(generatedCoreRootPath, "GeneratedRuntimeModuleRegistration.hpp"),
                BuildGeneratedRuntimeModuleRegistrationHeader());
            File.WriteAllText(
                Path.Combine(generatedCoreRootPath, "GeneratedRuntimeModuleRegistration.cpp"),
                BuildGeneratedRuntimeModuleRegistrationSource(Array.Empty<GeneratedRuntimeModuleManifestAttribute>()));
        }

        /// <summary>
        /// Emits one generated runtime module registration surface for the supplied used runtime types.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute generated core output root that should receive the generated files.</param>
        /// <param name="usedTypes">Runtime types used by the cooked build.</param>
        /// <param name="generatedCoreProjectPaths">Optional extra generated-core managed projects whose manifest assemblies must be discovered explicitly.</param>
        internal static void EmitGeneratedRuntimeModuleRegistration(
            string generatedCoreRootPath,
            IReadOnlyList<Type> usedTypes,
            IReadOnlyList<string> generatedCoreProjectPaths = null) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            } else if (usedTypes == null) {
                throw new ArgumentNullException(nameof(usedTypes));
            }

            Directory.CreateDirectory(generatedCoreRootPath);
            IReadOnlyList<Assembly> assemblies = ResolveGeneratedRuntimeModuleManifestAssemblies(null, generatedCoreProjectPaths);
            IReadOnlyList<GeneratedRuntimeModuleManifestAttribute> manifests = DiscoverGeneratedRuntimeModuleManifests(assemblies);
            IReadOnlyList<GeneratedRuntimeModuleManifestAttribute> activeManifests = ResolveActiveGeneratedRuntimeModuleManifests(manifests, usedTypes);

            File.WriteAllText(
                Path.Combine(generatedCoreRootPath, "GeneratedRuntimeModuleRegistration.hpp"),
                BuildGeneratedRuntimeModuleRegistrationHeader());
            File.WriteAllText(
                Path.Combine(generatedCoreRootPath, "GeneratedRuntimeModuleRegistration.cpp"),
                BuildGeneratedRuntimeModuleRegistrationSource(activeManifests));
        }

        /// <summary>
        /// Resolves the assemblies that can contribute generated runtime module manifests during an editor build.
        /// The default HelPhysics assembly is included explicitly because its contract activation types live in the
        /// shared physics assembly and do not load the provider assembly on their own.
        /// </summary>
        /// <param name="additionalAssemblies">Optional assemblies already known from the active build closure.</param>
        /// <param name="generatedCoreProjectPaths">Optional generated-core managed projects declared by the platform. Each project's assembly is loaded by name from beside the editor so its manifests are found even when nothing else loaded it.</param>
        /// <returns>Distinct non-dynamic assemblies in deterministic order.</returns>
        internal static IReadOnlyList<Assembly> ResolveGeneratedRuntimeModuleManifestAssemblies(
            IReadOnlyList<Assembly> additionalAssemblies = null,
            IReadOnlyList<string> generatedCoreProjectPaths = null) {
            HashSet<Assembly> assemblies = new HashSet<Assembly>();
            Assembly[] loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int index = 0; index < loadedAssemblies.Length; index++) {
                Assembly assembly = loadedAssemblies[index];
                if (assembly != null && !assembly.IsDynamic) {
                    assemblies.Add(assembly);
                }
            }

            if (additionalAssemblies != null) {
                for (int index = 0; index < additionalAssemblies.Count; index++) {
                    Assembly assembly = additionalAssemblies[index];
                    if (assembly != null && !assembly.IsDynamic) {
                        assemblies.Add(assembly);
                    }
                }
            }

            if (generatedCoreProjectPaths != null) {
                for (int index = 0; index < generatedCoreProjectPaths.Count; index++) {
                    Assembly assembly = TryLoadGeneratedCoreProjectAssembly(generatedCoreProjectPaths[index]);
                    if (assembly != null) {
                        assemblies.Add(assembly);
                    }
                }
            }

            assemblies.Add(typeof(global::helengine.HelPhysicsRuntimeComponentRegistration).Assembly);
            return assemblies
                .OrderBy(assembly => assembly.FullName, StringComparer.Ordinal)
                .ToArray();
        }
        /// <summary>
        /// Loads the assembly of one generated-core managed project by assembly name from beside the editor.
        /// Projects that are only transpiled and have no assembly shipped with the editor (for example a platform's own managed project) contribute no manifest and yield null after the skip is reported on the build console.
        /// </summary>
        /// <param name="projectPath">Managed project path declared by the platform.</param>
        /// <returns>The loaded assembly, or null when no assembly of that name is available next to the editor.</returns>
        static Assembly TryLoadGeneratedCoreProjectAssembly(string projectPath) {
            if (string.IsNullOrWhiteSpace(projectPath)) {
                throw new InvalidOperationException("Generated-core project paths must not contain empty entries.");
            }

            try {
                return Assembly.Load(new AssemblyName(Path.GetFileNameWithoutExtension(projectPath)));
            } catch (FileNotFoundException) {
                Console.WriteLine($"[build] generated-core project '{projectPath}' has no assembly next to the editor; its runtime module manifests are not discovered.");
                return null;
            }
        }

        /// <summary>
        /// Parses one quoted include directive and returns its included file name when the line declares one.
        /// </summary>
        /// <param name="sourceLine">One generated C++ source line.</param>
        /// <returns>Included file name when the line is a quoted include; otherwise an empty string.</returns>
        static string TryParseQuotedIncludeFileName(string sourceLine) {
            if (string.IsNullOrWhiteSpace(sourceLine)) {
                return string.Empty;
            }

            int includeIndex = sourceLine.IndexOf("#include \"", StringComparison.Ordinal);
            if (includeIndex < 0) {
                return string.Empty;
            }

            int pathStartIndex = includeIndex + "#include \"".Length;
            int pathEndIndex = sourceLine.IndexOf('"', pathStartIndex);
            if (pathEndIndex <= pathStartIndex) {
                return string.Empty;
            }

            return sourceLine.Substring(pathStartIndex, pathEndIndex - pathStartIndex);
        }

        /// <summary>
        /// Emits generated native runtime component deserializers for engine-owned components that use automatic packaged scene persistence.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute generated core output root that should receive the generated native files.</param>
        internal static void EmitGeneratedAutomaticRuntimeComponentDeserializers(
            string generatedCoreRootPath,
            IReadOnlyList<Type> additionalComponentTypes = null,
            PlatformDefinition platformDefinition = null,
            bool useCompactNativeExceptionMessages = false,
            bool useNativeExceptions = true) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }

            Directory.CreateDirectory(generatedCoreRootPath);
            ScriptComponentPlayerDeserializerGenerator generator = new ScriptComponentPlayerDeserializerGenerator(useCompactNativeExceptionMessages, useNativeExceptions);
            ScriptComponentReflectionSchemaBuilder schemaBuilder = new ScriptComponentReflectionSchemaBuilder();
            IReadOnlyList<ScriptComponentReflectionSchema> schemas = DiscoverAutomaticRuntimeComponentSchemas(schemaBuilder, generator, additionalComponentTypes, platformDefinition);
            DeleteGeneratedAutomaticRuntimeComponentDeserializerFiles(generatedCoreRootPath);

            for (int index = 0; index < schemas.Count; index++) {
                ScriptComponentReflectionSchema schema = schemas[index];
                string className = generator.BuildNativeDeserializerClassName(schema);
                File.WriteAllText(
                    Path.Combine(generatedCoreRootPath, className + ".hpp"),
                    generator.GenerateNativeDeserializerHeader(schema));
                File.WriteAllText(
                    Path.Combine(generatedCoreRootPath, className + ".cpp"),
                    generator.GenerateNativeDeserializerSource(schema));
            }

            File.WriteAllText(
                Path.Combine(generatedCoreRootPath, "GeneratedRuntimeComponentDeserializerRegistration.hpp"),
                BuildGeneratedRuntimeComponentDeserializerRegistrationHeader());
            File.WriteAllText(
                Path.Combine(generatedCoreRootPath, "GeneratedRuntimeComponentDeserializerRegistration.cpp"),
                BuildGeneratedRuntimeComponentDeserializerRegistrationSource(schemas, generator));
        }


        /// <summary>
        /// Regenerates automatic native runtime component deserializers for the assembly-qualified scripted component types referenced by cooked scenes.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute generated core output root that should receive the generated native files.</param>
        /// <param name="cookedSceneAssetPaths">Cooked scene asset paths whose serialized component records should drive generated deserializer coverage.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        internal static void EmitCookedSceneAutomaticRuntimeComponentDeserializers(
            string generatedCoreRootPath,
            IReadOnlyList<string> cookedSceneAssetPaths,
            IScriptTypeResolver scriptTypeResolver,
            PlatformDefinition platformDefinition = null,
            bool useCompactNativeExceptionMessages = false,
            bool useNativeExceptions = true, NumericPrecisionPolicy numericPolicy = null) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (cookedSceneAssetPaths == null) {
                throw new ArgumentNullException(nameof(cookedSceneAssetPaths));
            }

            EmitGeneratedAutomaticRuntimeComponentDeserializers(
                generatedCoreRootPath,
                DiscoverAutomaticRuntimeComponentTypesFromCookedScenes(cookedSceneAssetPaths, scriptTypeResolver, numericPolicy),
                platformDefinition,
                useCompactNativeExceptionMessages,
                useNativeExceptions);
        }

        /// <summary>
        /// Resolves whether the selected codegen configuration compiles generated native code with C++ exception unwinding.
        /// Runtimes that disable it receive deserializers without exception recovery.
        /// </summary>
        /// <param name="buildProfile">Selected build profile whose codegen-setting default overrides apply before the shared codegen profile defaults.</param>
        /// <param name="codegenProfile">Selected codegen profile whose default setting values apply when neither the editor nor the active build profile provide an explicit override.</param>
        /// <param name="selectedCodegenOptionValues">Selected codegen option values persisted by the editor for the active build.</param>
        /// <returns>True unless the codegen-use-exceptions option resolves to false.</returns>
        internal static bool UsesNativeExceptions(
            PlatformBuildProfileDefinition buildProfile,
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues) {
            const string useExceptionsSettingId = "codegen-use-exceptions";
            if (selectedCodegenOptionValues != null &&
                selectedCodegenOptionValues.TryGetValue(useExceptionsSettingId, out string selectedValue) &&
                bool.TryParse(selectedValue, out bool parsedSelectedValue)) {
                return parsedSelectedValue;
            }

            string defaultValue = EditorBuildProfileDefaultResolver.ResolveCodegenSettingDefaultValue(
                buildProfile,
                codegenProfile,
                useExceptionsSettingId);
            return !bool.TryParse(defaultValue, out bool parsedDefaultValue) || parsedDefaultValue;
        }

        /// <summary>
        /// Resolves whether generated native runtime deserializer support should emit compact native exception throws for the selected codegen configuration.
        /// </summary>
        /// <param name="buildProfile">Selected build profile whose codegen-setting default overrides apply before the shared codegen profile defaults.</param>
        /// <param name="codegenProfile">Selected codegen profile whose default setting values apply when neither the editor nor the active build profile provide an explicit override.</param>
        /// <param name="selectedCodegenOptionValues">Selected codegen option values persisted by the editor for the active build.</param>
        /// <returns>True when compact native exception messages should be emitted for generated native runtime deserializer support.</returns>
        internal static bool UsesCompactNativeExceptionMessages(
            PlatformBuildProfileDefinition buildProfile,
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues) {
            if (selectedCodegenOptionValues != null &&
                selectedCodegenOptionValues.TryGetValue(PlatformCodegenSettingIds.CompactNativeExceptionMessages, out string selectedValue) &&
                bool.TryParse(selectedValue, out bool parsedSelectedValue)) {
                return parsedSelectedValue;
            }

            string defaultValue = EditorBuildProfileDefaultResolver.ResolveCodegenSettingDefaultValue(
                buildProfile,
                codegenProfile,
                PlatformCodegenSettingIds.CompactNativeExceptionMessages);
            return bool.TryParse(defaultValue, out bool parsedDefaultValue) && parsedDefaultValue;
        }

        /// <summary>
        /// Discovers the component schemas that can participate in generated native runtime deserializer emission.
        /// </summary>
        /// <param name="schemaBuilder">Reflected schema builder used for component discovery.</param>
        /// <param name="generator">Native deserializer generator used to validate supported schemas.</param>
        /// <param name="additionalComponentTypes">Additional scene-referenced scripted component types that must participate in generated native runtime deserializer emission.</param>
        /// <returns>Deterministically ordered schemas eligible for generated native runtime deserializer emission.</returns>
        internal static IReadOnlyList<ScriptComponentReflectionSchema> DiscoverAutomaticRuntimeComponentSchemas(
            ScriptComponentReflectionSchemaBuilder schemaBuilder,
            ScriptComponentPlayerDeserializerGenerator generator,
            IReadOnlyList<Type> additionalComponentTypes,
            PlatformDefinition platformDefinition) {
            if (schemaBuilder == null) {
                throw new ArgumentNullException(nameof(schemaBuilder));
            }
            if (generator == null) {
                throw new ArgumentNullException(nameof(generator));
            }

            PlatformExtendedScriptComponentSchemaBuilder platformExtendedSchemaBuilder = new PlatformExtendedScriptComponentSchemaBuilder();

            HashSet<Type> requiredAdditionalComponentTypes = new HashSet<Type>();
            if (additionalComponentTypes != null) {
                for (int index = 0; index < additionalComponentTypes.Count; index++) {
                    Type additionalComponentType = additionalComponentTypes[index];
                    if (additionalComponentType == null) {
                        continue;
                    }
                    if (!IsEligibleAutomaticRuntimeComponentType(additionalComponentType)) {
                        throw new InvalidOperationException($"Scene-referenced scripted component type '{additionalComponentType.FullName}' is not eligible for automatic native runtime deserializer generation.");
                    }

                    requiredAdditionalComponentTypes.Add(additionalComponentType);
                }
            }

            List<Type> orderedComponentTypes;
            if (additionalComponentTypes == null) {
                orderedComponentTypes = typeof(Component).Assembly
                    .GetTypes()
                    .Where(IsEligibleAutomaticRuntimeComponentType)
                    .OrderBy(type => type.FullName, StringComparer.Ordinal)
                    .ToList();
            } else {
                orderedComponentTypes = requiredAdditionalComponentTypes
                    .OrderBy(type => type.FullName, StringComparer.Ordinal)
                    .ToList();
            }
            List<ScriptComponentReflectionSchema> schemas = new List<ScriptComponentReflectionSchema>(orderedComponentTypes.Count);
            for (int index = 0; index < orderedComponentTypes.Count; index++) {
                Type componentType = orderedComponentTypes[index];
                ScriptComponentReflectionSchema schema = platformExtendedSchemaBuilder.Build(componentType, platformDefinition);
                if (generator.CanGenerateNativeDeserializer(schema)) {
                    schemas.Add(schema);
                    continue;
                }
                if (requiredAdditionalComponentTypes.Contains(componentType)) {
                    throw new InvalidOperationException($"Native runtime deserializer generation does not support scene-referenced scripted component type '{componentType.FullName}'.");
                }
            }

            return schemas;
        }

        /// <summary>
        /// Removes previously emitted generated automatic runtime component deserializer files so reruns cannot compile stale scene-unreferenced sources.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute generated core output root that owns the generated deserializer files.</param>
        static void DeleteGeneratedAutomaticRuntimeComponentDeserializerFiles(string generatedCoreRootPath) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }

            if (!Directory.Exists(generatedCoreRootPath)) {
                return;
            }

            string[] filePaths = Directory.GetFiles(generatedCoreRootPath, "GeneratedRuntime*ComponentDeserializer.*", SearchOption.TopDirectoryOnly);
            for (int index = 0; index < filePaths.Length; index++) {
                File.Delete(filePaths[index]);
            }

            string registrationHeaderPath = Path.Combine(generatedCoreRootPath, "GeneratedRuntimeComponentDeserializerRegistration.hpp");
            if (File.Exists(registrationHeaderPath)) {
                File.Delete(registrationHeaderPath);
            }

            string registrationSourcePath = Path.Combine(generatedCoreRootPath, "GeneratedRuntimeComponentDeserializerRegistration.cpp");
            if (File.Exists(registrationSourcePath)) {
                File.Delete(registrationSourcePath);
            }
        }

        /// <summary>
        /// Discovers the automatic runtime component types referenced by cooked scene payloads when those types still require generated native deserializers.
        /// </summary>
        /// <param name="cookedSceneAssetPaths">Cooked scene asset paths whose serialized component records should be inspected.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        /// <returns>Distinct scene-referenced automatic scripted component runtime types.</returns>
        internal static IReadOnlyList<Type> DiscoverAutomaticRuntimeComponentTypesFromCookedScenes(
            IReadOnlyList<string> cookedSceneAssetPaths,
            IScriptTypeResolver scriptTypeResolver, NumericPrecisionPolicy numericPolicy = null) {
            if (cookedSceneAssetPaths == null) {
                throw new ArgumentNullException(nameof(cookedSceneAssetPaths));
            }

            HashSet<Type> componentTypes = new HashSet<Type>();
            for (int index = 0; index < cookedSceneAssetPaths.Count; index++) {
                string cookedSceneAssetPath = cookedSceneAssetPaths[index];
                if (string.IsNullOrWhiteSpace(cookedSceneAssetPath)) {
                    continue;
                }
                if (!File.Exists(cookedSceneAssetPath)) {
                    throw new FileNotFoundException($"Cooked scene asset '{cookedSceneAssetPath}' was not found.", cookedSceneAssetPath);
                }

                string previousAssetPath = EngineBinaryReadContext.CurrentAssetPath;
                try {
                    EngineBinaryReadContext.CurrentAssetPath = cookedSceneAssetPath;
                    using FileStream stream = File.OpenRead(cookedSceneAssetPath);
                    // Cooked packaged scenes intentionally contain path-only asset references.
                    // Read them with the runtime packaged serializer rather than the strict
                    // editor serializer, which requires authoring asset identities.
                    NumericPrecisionPolicy expectedPolicy = numericPolicy;
                    if (expectedPolicy == null) {
                        // Inspection can examine any explicitly encoded build policy; execution still validates against compiled Real.
                        EngineBinaryHeader header = EngineBinaryHeaderSerializer.Read(stream);
                        if (header.Version != PackagedAssetBinarySerializer.CurrentVersion) {
                            throw new InvalidOperationException("Cooked scene inspection requires the current packaged asset version. Regenerate the package.");
                        }
                        using (EngineBinaryReader policyReader = EngineBinaryReader.Create(stream, header.Endianness)) {
                            expectedPolicy = RealBinaryCodec.ReadPolicy(policyReader);
                        }
                        stream.Position = 0;
                    }
                    Asset asset = PackagedAssetBinarySerializer.Deserialize(stream, expectedPolicy);
                    if (asset is not SceneAsset sceneAsset) {
                        throw new InvalidOperationException($"Cooked scene '{cookedSceneAssetPath}' did not deserialize into a SceneAsset.");
                    }

                    CollectAutomaticRuntimeComponentTypes(sceneAsset.RootEntities ?? Array.Empty<SceneEntityAsset>(), scriptTypeResolver, componentTypes);
                } catch (Exception ex) when (ex is not InvalidOperationException || !ex.Message.Contains(cookedSceneAssetPath, StringComparison.Ordinal)) {
                    throw new InvalidOperationException($"Cooked scene asset '{cookedSceneAssetPath}' could not be deserialized while discovering automatic runtime components.", ex);
                } finally {
                    EngineBinaryReadContext.CurrentAssetPath = previousAssetPath;
                }
            }

            return componentTypes
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>
        /// Discovers the distinct runtime module ids referenced by scripted components in the supplied cooked scenes.
        /// </summary>
        /// <param name="cookedSceneAssetPaths">Cooked scene asset paths whose serialized component records should be inspected.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        /// <returns>Distinct scene-referenced runtime module ids.</returns>
        internal static IReadOnlyList<string> DiscoverReferencedRuntimeModuleIdsFromCookedScenes(
            IReadOnlyList<string> cookedSceneAssetPaths,
            IScriptTypeResolver scriptTypeResolver, NumericPrecisionPolicy numericPolicy = null) {
            IReadOnlyList<Type> componentTypes = DiscoverAutomaticRuntimeComponentTypesFromCookedScenes(
                cookedSceneAssetPaths,
                scriptTypeResolver, numericPolicy);
            SortedSet<string> moduleIds = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int index = 0; index < componentTypes.Count; index++) {
                Type componentType = componentTypes[index];
                string moduleId = componentType.Assembly.GetName().Name ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(moduleId)) {
                    moduleIds.Add(moduleId);
                }
            }

            return [.. moduleIds];
        }

        /// <summary>
        /// Discovers the generated runtime module manifests declared by the supplied assemblies.
        /// </summary>
        /// <param name="assemblies">Assemblies that may contribute generated runtime module manifests.</param>
        /// <returns>Deterministically ordered generated runtime module manifests keyed by module id.</returns>
        internal static IReadOnlyList<GeneratedRuntimeModuleManifestAttribute> DiscoverGeneratedRuntimeModuleManifests(
            IReadOnlyList<Assembly> assemblies) {
            if (assemblies == null) {
                throw new ArgumentNullException(nameof(assemblies));
            }

            Dictionary<string, GeneratedRuntimeModuleManifestAttribute> manifestsById = new Dictionary<string, GeneratedRuntimeModuleManifestAttribute>(StringComparer.Ordinal);
            for (int index = 0; index < assemblies.Count; index++) {
                Assembly assembly = assemblies[index];
                if (assembly == null) {
                    continue;
                }

                GeneratedRuntimeModuleManifestAttribute[] manifests = assembly
                    .GetCustomAttributes<GeneratedRuntimeModuleManifestAttribute>()
                    .ToArray();
                for (int manifestIndex = 0; manifestIndex < manifests.Length; manifestIndex++) {
                    GeneratedRuntimeModuleManifestAttribute manifest = manifests[manifestIndex];
                    if (manifestsById.ContainsKey(manifest.ModuleId)) {
                        throw new InvalidOperationException($"Duplicate generated runtime module id '{manifest.ModuleId}' was declared.");
                    }

                    manifestsById.Add(manifest.ModuleId, manifest);
                }
            }

            return manifestsById.Values
                .OrderBy(manifest => manifest.ModuleId, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>
        /// Filters discovered generated runtime module manifests down to the modules whose activation types participate in the supplied used-type set.
        /// </summary>
        /// <param name="manifests">Generated runtime module manifests discovered from the build closure.</param>
        /// <param name="usedTypes">Runtime types used by the cooked build.</param>
        /// <returns>Deterministically ordered generated runtime module manifests activated by the supplied used-type set.</returns>
        internal static IReadOnlyList<GeneratedRuntimeModuleManifestAttribute> ResolveActiveGeneratedRuntimeModuleManifests(
            IReadOnlyList<GeneratedRuntimeModuleManifestAttribute> manifests,
            IReadOnlyList<Type> usedTypes) {
            if (manifests == null) {
                throw new ArgumentNullException(nameof(manifests));
            } else if (usedTypes == null) {
                throw new ArgumentNullException(nameof(usedTypes));
            }

            HashSet<Type> usedTypeSet = new HashSet<Type>(usedTypes);
            List<GeneratedRuntimeModuleManifestAttribute> activeManifests = new List<GeneratedRuntimeModuleManifestAttribute>();
            for (int index = 0; index < manifests.Count; index++) {
                GeneratedRuntimeModuleManifestAttribute manifest = manifests[index];
                if (manifest.ActivationTypes.Any(usedTypeSet.Contains)) {
                    activeManifests.Add(manifest);
                }
            }

            return activeManifests
                .OrderBy(manifest => manifest.ModuleId, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>
        /// Recursively collects the persisted component types referenced by one entity tree when those types still require generated native runtime deserializers.
        /// </summary>
        /// <param name="entities">Entity tree whose serialized component records should be inspected.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        /// <param name="componentTypes">Set that receives distinct scene-referenced component types.</param>
        static void CollectAutomaticRuntimeComponentTypes(
            IReadOnlyList<SceneEntityAsset> entities,
            IScriptTypeResolver scriptTypeResolver,
            HashSet<Type> componentTypes) {
            if (entities == null) {
                throw new ArgumentNullException(nameof(entities));
            }
            if (componentTypes == null) {
                throw new ArgumentNullException(nameof(componentTypes));
            }

            for (int entityIndex = 0; entityIndex < entities.Count; entityIndex++) {
                SceneEntityAsset entity = entities[entityIndex];
                if (entity == null) {
                    continue;
                }

                SceneComponentAssetRecord[] components = entity.Components ?? Array.Empty<SceneComponentAssetRecord>();
                for (int componentIndex = 0; componentIndex < components.Length; componentIndex++) {
                    SceneComponentAssetRecord componentRecord = components[componentIndex];
                    if (componentRecord == null || string.IsNullOrWhiteSpace(componentRecord.ComponentTypeId)) {
                        continue;
                    }
                    Type componentType = ResolveAutomaticRuntimeComponentType(componentRecord.ComponentTypeId, scriptTypeResolver);
                    if (componentType == null) {
                        continue;
                    }
                    if (!typeof(Component).IsAssignableFrom(componentType)) {
                        throw new InvalidOperationException($"Scene-referenced scripted component type '{componentRecord.ComponentTypeId}' does not derive from Component.");
                    }
                    if (IsEligibleAutomaticRuntimeComponentType(componentType)) {
                        componentTypes.Add(componentType);
                    }
                }

                CollectAutomaticRuntimeComponentTypes(entity.Children ?? Array.Empty<SceneEntityAsset>(), scriptTypeResolver, componentTypes);
            }
        }

        /// <summary>
        /// Resolves one persisted automatic runtime component type id back to the loaded runtime type.
        /// </summary>
        /// <param name="componentTypeId">Persisted component type id.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        /// <returns>Resolved scripted component runtime type, or null when one stable engine identifier does not participate in generated runtime deserializer discovery.</returns>
        static Type ResolveAutomaticRuntimeComponentType(string componentTypeId, IScriptTypeResolver scriptTypeResolver) {
            if (string.IsNullOrWhiteSpace(componentTypeId)) {
                throw new ArgumentException("Component type id must be provided.", nameof(componentTypeId));
            }

            Type componentType = PersistedComponentTypeResolver.TryResolve(componentTypeId);
            if (componentType == null && scriptTypeResolver != null) {
                componentType = scriptTypeResolver.Resolve(componentTypeId);
            }
            if (componentType == null && !componentTypeId.Contains(',', StringComparison.Ordinal)) {
                return null;
            }
            if (componentType == null) {
                throw new InvalidOperationException($"Scene-referenced scripted component type '{componentTypeId}' could not be resolved for native runtime deserializer generation.");
            }

            return componentType;
        }

        /// <summary>
        /// Returns whether one engine-owned component type is eligible for generated native runtime deserializer emission.
        /// </summary>
        /// <param name="componentType">Component type to inspect.</param>
        /// <returns>True when the component type can participate in generated native runtime deserializer emission.</returns>
        static bool IsEligibleAutomaticRuntimeComponentType(Type componentType) {
            if (componentType == null) {
                return false;
            }
            if (componentType == typeof(Component) || componentType == typeof(UpdateComponent)) {
                return false;
            }
            if (!typeof(Component).IsAssignableFrom(componentType)) {
                return false;
            }
            if (!componentType.IsClass || componentType.IsAbstract || componentType.ContainsGenericParameters) {
                return false;
            }
            if (string.IsNullOrWhiteSpace(componentType.FullName)) {
                return false;
            }
            if (HasExplicitRuntimeComponentDeserializer(componentType)) {
                return false;
            }

            return componentType.GetConstructor(Type.EmptyTypes) != null;
        }

        /// <summary>
        /// Returns whether one component type is already covered by one hand-authored runtime component deserializer.
        /// </summary>
        /// <param name="componentType">Component type to inspect.</param>
        /// <returns>True when the component already has one explicit runtime deserializer.</returns>
        static bool HasExplicitRuntimeComponentDeserializer(Type componentType) {
            if (componentType == null) {
                return false;
            }

            IReadOnlyList<string> builtInComponentTypeIds = RuntimeComponentRegistry.GetBuiltInComponentTypeIds();
            for (int index = 0; index < builtInComponentTypeIds.Count; index++) {
                Type explicitRuntimeComponentType = PersistedComponentTypeResolver.TryResolve(builtInComponentTypeIds[index]);
                if (explicitRuntimeComponentType == componentType) {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Builds the generated native registration header used to install all emitted runtime modules.
        /// </summary>
        /// <returns>Generated native runtime module registration header text.</returns>
        static string BuildGeneratedRuntimeModuleRegistrationHeader() {
            return "#pragma once" + Environment.NewLine
                + "#ifdef DrawText" + Environment.NewLine
                + "#undef DrawText" + Environment.NewLine
                + "#endif" + Environment.NewLine
                + "class Core;" + Environment.NewLine + Environment.NewLine
                + "void RegisterGeneratedRuntimeModules(Core* core);" + Environment.NewLine;
        }

        /// <summary>
        /// Builds the generated native registration source used to install all emitted runtime modules.
        /// </summary>
        /// <param name="manifests">Generated runtime module manifests whose registration calls should be emitted.</param>
        /// <returns>Generated native runtime module registration source text.</returns>
        static string BuildGeneratedRuntimeModuleRegistrationSource(IReadOnlyList<GeneratedRuntimeModuleManifestAttribute> manifests) {
            if (manifests == null) {
                throw new ArgumentNullException(nameof(manifests));
            }

            StringBuilder builder = new StringBuilder();
            builder.AppendLine("#ifdef DrawText");
            builder.AppendLine("#undef DrawText");
            builder.AppendLine("#endif");
            builder.AppendLine("#include \"GeneratedRuntimeModuleRegistration.hpp\"");
            builder.AppendLine("#include \"Core.hpp\"");
            builder.AppendLine("#include \"runtime/native_exceptions.hpp\"");
            for (int index = 0; index < manifests.Count; index++) {
                builder.AppendLine($"#include \"{manifests[index].RegistrationType.Name}.hpp\"");
            }

            builder.AppendLine();
            builder.AppendLine("void RegisterGeneratedRuntimeModules(Core* core)");
            builder.AppendLine("{");
            builder.AppendLine("    if (core == nullptr)");
            builder.AppendLine("    {");
            builder.AppendLine("        he_cpp_raise(ArgumentNullException(\"core\"));");
            builder.AppendLine("    }");
            for (int index = 0; index < manifests.Count; index++) {
                builder.AppendLine($"{manifests[index].RegistrationType.Name}::{manifests[index].RegistrationMethodName}(core);");
            }

            builder.AppendLine("}");
            return builder.ToString();
        }

        /// <summary>
        /// Builds the generated native registration header used to install all emitted automatic runtime component deserializers.
        /// </summary>
        /// <returns>Generated native registration header text.</returns>
        static string BuildGeneratedRuntimeComponentDeserializerRegistrationHeader() {
            return "#pragma once" + Environment.NewLine
                + "#ifdef DrawText" + Environment.NewLine
                + "#undef DrawText" + Environment.NewLine
                + "#endif" + Environment.NewLine
                + "class RuntimeComponentRegistry;" + Environment.NewLine + Environment.NewLine
                + "void RegisterGeneratedRuntimeComponentDeserializers(::RuntimeComponentRegistry* registry);" + Environment.NewLine;
        }

        /// <summary>
        /// Builds the generated native registration source used to install all emitted automatic runtime component deserializers.
        /// </summary>
        /// <param name="schemas">Reflected component schemas whose generated deserializers should be registered.</param>
        /// <param name="generator">Native deserializer generator used to resolve generated class names.</param>
        /// <returns>Generated native registration source text.</returns>
        internal static string BuildGeneratedRuntimeComponentDeserializerRegistrationSource(
            IReadOnlyList<ScriptComponentReflectionSchema> schemas,
            ScriptComponentPlayerDeserializerGenerator generator) {
            if (schemas == null) {
                throw new ArgumentNullException(nameof(schemas));
            }
            if (generator == null) {
                throw new ArgumentNullException(nameof(generator));
            }

            StringBuilder builder = new StringBuilder();
            builder.AppendLine("#ifdef DrawText");
            builder.AppendLine("#undef DrawText");
            builder.AppendLine("#endif");
            builder.AppendLine("#include \"GeneratedRuntimeComponentDeserializerRegistration.hpp\"");
            builder.AppendLine("#include \"RuntimeComponentRegistry.hpp\"");
            builder.AppendLine("#include \"runtime/native_exceptions.hpp\"");
            for (int index = 0; index < schemas.Count; index++) {
                builder.AppendLine($"#include \"{generator.BuildNativeDeserializerClassName(schemas[index])}.hpp\"");
            }

            builder.AppendLine();
            builder.AppendLine("void RegisterGeneratedRuntimeComponentDeserializers(::RuntimeComponentRegistry* registry)");
            builder.AppendLine("{");
            builder.AppendLine("    if (registry == nullptr)");
            builder.AppendLine("    {");
            builder.AppendLine("        he_cpp_raise(ArgumentNullException(\"registry\"));");
            builder.AppendLine("    }");
            for (int index = 0; index < schemas.Count; index++) {
                builder.AppendLine($"registry->Register(new ::{generator.BuildNativeDeserializerClassName(schemas[index])}());");
            }

            builder.AppendLine("}");
            return builder.ToString();
        }

        /// <summary>
        /// Writes the final generated-core unity translation unit that includes every generated implementation file once in a stable order.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        internal static void WriteGeneratedCoreTranslationUnit(string generatedCoreRootPath) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }

            if (!Directory.Exists(generatedCoreRootPath)) {
                return;
            }

            string unitySourcePath = Path.Combine(generatedCoreRootPath, "helengine_core_unity.cpp");
            HashSet<string> excludedSourceRelativePaths = CreateExcludedGeneratedCoreSourceRelativePathSet(generatedCoreRootPath);
            string[] sourceFilePaths = Directory.GetFiles(generatedCoreRootPath, "*.cpp", SearchOption.AllDirectories);
            List<string> sourceFiles = new();
            for (int index = 0; index < sourceFilePaths.Length; index++) {
                string sourceFilePath = sourceFilePaths[index];
                if (string.Equals(Path.GetFileName(sourceFilePath), "generated_unity.cpp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetFileName(sourceFilePath), "helengine_core_amalgamated.cpp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetFileName(sourceFilePath), "helengine_core_unity.cpp", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                sourceFiles.Add(sourceFilePath);
            }

            sourceFiles.Sort(CompareAmalgamatedSourcePaths);

            StringBuilder unityBuilder = new();
            unityBuilder.AppendLine("// Generated compile-validation unity translation unit.");
            unityBuilder.AppendLine();
            for (int index = 0; index < sourceFiles.Count; index++) {
                string relativePath = Path.GetRelativePath(generatedCoreRootPath, sourceFiles[index]).Replace('\\', '/');
                if (excludedSourceRelativePaths.Contains(relativePath)) {
                    continue;
                }

                unityBuilder.Append("#include \"");
                unityBuilder.Append(relativePath);
                unityBuilder.AppendLine("\"");
            }

            string unitySourceContents = unityBuilder.ToString();
            if (!File.Exists(unitySourcePath)
                || !string.Equals(File.ReadAllText(unitySourcePath), unitySourceContents, StringComparison.Ordinal)) {
                File.WriteAllText(unitySourcePath, unitySourceContents);
            }
        }

        /// <summary>
        /// Deletes generated editor-only source artifacts that should never survive into the native runtime generated-core root.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute generated-core root that should be scrubbed before native compilation.</param>
        internal static void DeleteEditorOnlyGeneratedSourceFiles(string generatedCoreRootPath) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }

            if (!Directory.Exists(generatedCoreRootPath)) {
                return;
            }

            string[] sourceFilePaths = Directory.GetFiles(generatedCoreRootPath, "*.*", SearchOption.AllDirectories);
            for (int index = 0; index < sourceFilePaths.Length; index++) {
                string sourceFilePath = sourceFilePaths[index];
                string extension = Path.GetExtension(sourceFilePath);
                if (!string.Equals(extension, ".cpp", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(extension, ".hpp", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                string fileName = Path.GetFileName(sourceFilePath);
                if (!IsEditorOnlyGeneratedSourceFile(fileName)) {
                    continue;
                }

                File.Delete(sourceFilePath);
            }
        }

        /// <summary>
        /// Creates the full set of generated source paths that should stay out of the unity translation unit.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        /// <returns>Case-insensitive set of generated source paths that should be excluded from the unity translation unit.</returns>
        static HashSet<string> CreateExcludedGeneratedCoreSourceRelativePathSet(string generatedCoreRootPath) {
            HashSet<string> excludedSourceRelativePaths = new(StringComparer.OrdinalIgnoreCase) {
                "GeneratedRuntimeModuleManifestAttribute.cpp",
                "NativeMigrationRequiredAttribute.cpp",
                "runtime/runtime_startup_manifest.cpp",
                "runtime/runtime_scene_catalog_manifest.cpp",
                "runtime/runtime_code_module_manifest.cpp",
                "runtime/player_settings.cpp"
            };
            AddDisabledFeatureRootSourceExclusions(generatedCoreRootPath, excludedSourceRelativePaths);
            AddUnusedCustomPhysics3DRuntimeSourceExclusions(generatedCoreRootPath, excludedSourceRelativePaths);
            return excludedSourceRelativePaths;
        }

        /// <summary>
        /// Excludes generated source files that only exist to support disabled build features when no emitted source still references their root types.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        /// <param name="excludedSourceRelativePaths">Mutable exclusion set that receives the detected disabled-feature root sources.</param>
        static void AddDisabledFeatureRootSourceExclusions(
            string generatedCoreRootPath,
            HashSet<string> excludedSourceRelativePaths) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (excludedSourceRelativePaths == null) {
                throw new ArgumentNullException(nameof(excludedSourceRelativePaths));
            }

            string conversionReportPath = Path.Combine(generatedCoreRootPath, "cpp-conversion-report.json");
            if (!File.Exists(conversionReportPath)) {
                return;
            }

            JsonObject reportObject = JsonNode.Parse(File.ReadAllText(conversionReportPath)) as JsonObject;
            if (reportObject == null) {
                return;
            }

            JsonObject buildFeatures = reportObject["buildFeatures"] as JsonObject;
            if (buildFeatures == null) {
                return;
            }

            HashSet<string> disabledFeatureIds = BuildDisabledGeneratedFeatureIdSet(buildFeatures);
            if (disabledFeatureIds.Count == 0) {
                return;
            }

            HashSet<string> disabledRootTypeNames = BuildDisabledFeatureRootTypeNameSet(buildFeatures, disabledFeatureIds);
            if (disabledRootTypeNames.Count == 0) {
                return;
            }

            AddUnreferencedGeneratedTypeSourceExclusions(generatedCoreRootPath, disabledRootTypeNames, excludedSourceRelativePaths);
        }

        /// <summary>
        /// Excludes generated custom helengine.physics3d runtime sources when no emitted source outside that cluster references their types.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        /// <param name="excludedSourceRelativePaths">Mutable exclusion set that receives the detected custom-physics runtime source files.</param>
        static void AddUnusedCustomPhysics3DRuntimeSourceExclusions(
            string generatedCoreRootPath,
            HashSet<string> excludedSourceRelativePaths) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (excludedSourceRelativePaths == null) {
                throw new ArgumentNullException(nameof(excludedSourceRelativePaths));
            }

            string physics3DProjectRootPath = ResolvePhysics3DProjectRootPath();
            if (!Directory.Exists(physics3DProjectRootPath)) {
                return;
            }

            HashSet<string> customPhysicsTypeNames = BuildCustomPhysics3DTypeNameSet(physics3DProjectRootPath);
            if (customPhysicsTypeNames.Count == 0) {
                return;
            }
            HashSet<string> customPhysicsReferenceTypeNames = BuildCustomPhysics3DReferenceTypeNameSet();

            HashSet<string> customPhysicsGeneratedSourceRelativePaths = FindGeneratedSourceRelativePaths(generatedCoreRootPath, customPhysicsTypeNames);
            if (customPhysicsGeneratedSourceRelativePaths.Count == 0) {
                return;
            }
            if (GeneratedCoreContainsExternalTypeReferences(generatedCoreRootPath, customPhysicsGeneratedSourceRelativePaths, customPhysicsReferenceTypeNames)) {
                return;
            }

            foreach (string relativePath in customPhysicsGeneratedSourceRelativePaths) {
                excludedSourceRelativePaths.Add(relativePath);
            }
        }

        /// <summary>
        /// Resolves the helengine.physics3d project root used to discover custom runtime source basenames.
        /// </summary>
        /// <returns>Absolute helengine.physics3d project root path.</returns>
        static string ResolvePhysics3DProjectRootPath() {
            EditorSourceBuildWorkspaceLocator locator = new();
            string helEngineRootPath = locator.ResolveHelEngineRootPath();
            return Path.Combine(helEngineRootPath, "engine", "helengine.physics3d");
        }

        /// <summary>
        /// Builds the emitted type-name set owned by the custom helengine.physics3d runtime implementation.
        /// </summary>
        /// <param name="physics3DProjectRootPath">Absolute helengine.physics3d project root path.</param>
        /// <returns>Case-insensitive set of custom physics runtime type names derived from the project source tree.</returns>
        static HashSet<string> BuildCustomPhysics3DTypeNameSet(string physics3DProjectRootPath) {
            if (string.IsNullOrWhiteSpace(physics3DProjectRootPath)) {
                throw new ArgumentException("Physics3D project root path must be provided.", nameof(physics3DProjectRootPath));
            }

            HashSet<string> typeNames = new(StringComparer.OrdinalIgnoreCase);
            AddCustomPhysics3DTypeNamesFromFolder(Path.Combine(physics3DProjectRootPath, "broadphase"), typeNames);
            AddCustomPhysics3DTypeNamesFromFolder(Path.Combine(physics3DProjectRootPath, "collision"), typeNames);
            AddCustomPhysics3DTypeNamesFromFolder(Path.Combine(physics3DProjectRootPath, "runtime"), typeNames);
            AddCustomPhysics3DTypeNameFromFile(Path.Combine(physics3DProjectRootPath, "PhysicsWorld3D.cs"), typeNames);
            AddCustomPhysics3DTypeNameFromFile(Path.Combine(physics3DProjectRootPath, "PhysicsWorld3DProfile.cs"), typeNames);
            AddCustomPhysics3DTypeNameFromFile(Path.Combine(physics3DProjectRootPath, "PhysicsWorld3DSettings.cs"), typeNames);
            return typeNames;
        }

        /// <summary>
        /// Builds the public/root custom-physics type-name set that should keep the custom helengine.physics3d runtime sources alive when other generated code still references them.
        /// </summary>
        /// <returns>Case-insensitive set of custom-physics runtime reference type names.</returns>
        static HashSet<string> BuildCustomPhysics3DReferenceTypeNameSet() {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                "PhysicsWorld3D",
                "PhysicsWorld3DProfile",
                "PhysicsWorld3DSettings",
                "PhysicsSceneFeatureAnalyzer3D",
                "PhysicsSceneFeatureFlags3D",
                "PhysicsSceneFeatureSymbolCatalog3D"
            };
        }

        /// <summary>
        /// Adds custom physics type names from one project folder into the shared candidate set.
        /// </summary>
        /// <param name="folderPath">Absolute source folder to enumerate.</param>
        /// <param name="typeNames">Mutable case-insensitive type-name set.</param>
        static void AddCustomPhysics3DTypeNamesFromFolder(string folderPath, HashSet<string> typeNames) {
            if (string.IsNullOrWhiteSpace(folderPath)) {
                throw new ArgumentException("Folder path must be provided.", nameof(folderPath));
            }
            if (typeNames == null) {
                throw new ArgumentNullException(nameof(typeNames));
            }
            if (!Directory.Exists(folderPath)) {
                return;
            }

            string[] sourceFilePaths = Directory.GetFiles(folderPath, "*.cs", SearchOption.AllDirectories);
            for (int index = 0; index < sourceFilePaths.Length; index++) {
                AddCustomPhysics3DTypeNameFromFile(sourceFilePaths[index], typeNames);
            }
        }

        /// <summary>
        /// Adds one custom physics type name into the shared candidate set when the source file exists.
        /// </summary>
        /// <param name="sourceFilePath">Absolute source file path that maps to one generated C++ basename.</param>
        /// <param name="typeNames">Mutable case-insensitive type-name set.</param>
        static void AddCustomPhysics3DTypeNameFromFile(string sourceFilePath, HashSet<string> typeNames) {
            if (string.IsNullOrWhiteSpace(sourceFilePath)) {
                throw new ArgumentException("Source file path must be provided.", nameof(sourceFilePath));
            }
            if (typeNames == null) {
                throw new ArgumentNullException(nameof(typeNames));
            }
            if (!File.Exists(sourceFilePath)) {
                return;
            }

            string typeName = Path.GetFileNameWithoutExtension(sourceFilePath);
            if (!string.IsNullOrWhiteSpace(typeName)) {
                typeNames.Add(typeName);
            }
        }

        /// <summary>
        /// Builds the set of feature ids that the merged conversion report marked disabled for the current generated-core tree.
        /// </summary>
        /// <param name="buildFeatures">Parsed build-features object from the merged conversion report.</param>
        /// <returns>Case-insensitive set of disabled feature ids.</returns>
        static HashSet<string> BuildDisabledGeneratedFeatureIdSet(JsonObject buildFeatures) {
            if (buildFeatures == null) {
                throw new ArgumentNullException(nameof(buildFeatures));
            }

            HashSet<string> disabledFeatureIds = new(StringComparer.OrdinalIgnoreCase);
            JsonArray decisions = buildFeatures["decisions"] as JsonArray;
            if (decisions == null) {
                return disabledFeatureIds;
            }

            for (int index = 0; index < decisions.Count; index++) {
                JsonObject decisionObject = decisions[index] as JsonObject;
                if (decisionObject == null) {
                    continue;
                }
                if (!TryReadJsonString(decisionObject, "feature", out string featureId) || string.IsNullOrWhiteSpace(featureId)) {
                    continue;
                }
                if (!TryReadJsonBoolean(decisionObject, "enabled", out bool enabled) || enabled) {
                    continue;
                }

                disabledFeatureIds.Add(featureId);
            }

            return disabledFeatureIds;
        }

        /// <summary>
        /// Builds the generated type-name set associated with disabled build-feature roots recorded in the merged conversion report.
        /// </summary>
        /// <param name="buildFeatures">Parsed build-features object from the merged conversion report.</param>
        /// <param name="disabledFeatureIds">Case-insensitive set of disabled feature ids.</param>
        /// <returns>Case-insensitive set of generated type names rooted only by disabled features.</returns>
        static HashSet<string> BuildDisabledFeatureRootTypeNameSet(
            JsonObject buildFeatures,
            HashSet<string> disabledFeatureIds) {
            if (buildFeatures == null) {
                throw new ArgumentNullException(nameof(buildFeatures));
            }
            if (disabledFeatureIds == null) {
                throw new ArgumentNullException(nameof(disabledFeatureIds));
            }

            HashSet<string> typeNames = new(StringComparer.OrdinalIgnoreCase);
            JsonArray detectedRoots = buildFeatures["detectedRoots"] as JsonArray;
            if (detectedRoots == null) {
                return typeNames;
            }

            for (int index = 0; index < detectedRoots.Count; index++) {
                JsonObject rootObject = detectedRoots[index] as JsonObject;
                if (rootObject == null) {
                    continue;
                }
                if (!TryReadJsonString(rootObject, "feature", out string featureId) || string.IsNullOrWhiteSpace(featureId)) {
                    continue;
                }
                if (!disabledFeatureIds.Contains(featureId)) {
                    continue;
                }
                if (!TryReadJsonString(rootObject, "rootId", out string rootId) || string.IsNullOrWhiteSpace(rootId)) {
                    continue;
                }

                string typeName = ExtractGeneratedTypeNameFromRootId(rootId);
                if (!string.IsNullOrWhiteSpace(typeName)) {
                    typeNames.Add(typeName);
                }
            }

            return typeNames;
        }

        /// <summary>
        /// Extracts the generated type basename from one conversion-report root id.
        /// </summary>
        /// <param name="rootId">Stable root id recorded by the conversion report.</param>
        /// <returns>Generated type basename when one can be derived; otherwise an empty string.</returns>
        static string ExtractGeneratedTypeNameFromRootId(string rootId) {
            if (string.IsNullOrWhiteSpace(rootId)) {
                throw new ArgumentException("Root id must be provided.", nameof(rootId));
            }

            string typeName = rootId.Trim();
            int nestedTypeSeparatorIndex = typeName.LastIndexOf('+');
            if (nestedTypeSeparatorIndex >= 0 && nestedTypeSeparatorIndex < typeName.Length - 1) {
                typeName = typeName[(nestedTypeSeparatorIndex + 1)..];
            }

            int namespaceSeparatorIndex = typeName.LastIndexOf('.');
            if (namespaceSeparatorIndex >= 0 && namespaceSeparatorIndex < typeName.Length - 1) {
                typeName = typeName[(namespaceSeparatorIndex + 1)..];
            }

            int genericArityIndex = typeName.IndexOf('`');
            if (genericArityIndex > 0) {
                typeName = typeName[..genericArityIndex];
            }

            return typeName.Trim();
        }

        /// <summary>
        /// Excludes generated sources for one candidate type set when no emitted source outside each type's own file still references that type.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        /// <param name="candidateTypeNames">Case-insensitive set of generated type names that should be pruned when unreferenced.</param>
        /// <param name="excludedSourceRelativePaths">Mutable exclusion set that receives the unreferenced source paths.</param>
        static void AddUnreferencedGeneratedTypeSourceExclusions(
            string generatedCoreRootPath,
            HashSet<string> candidateTypeNames,
            HashSet<string> excludedSourceRelativePaths) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (candidateTypeNames == null) {
                throw new ArgumentNullException(nameof(candidateTypeNames));
            }
            if (excludedSourceRelativePaths == null) {
                throw new ArgumentNullException(nameof(excludedSourceRelativePaths));
            }

            foreach (string candidateTypeName in candidateTypeNames) {
                if (string.IsNullOrWhiteSpace(candidateTypeName)) {
                    continue;
                }

                HashSet<string> typeNameSet = new(StringComparer.OrdinalIgnoreCase) {
                    candidateTypeName
                };
                HashSet<string> candidateSourceRelativePaths = FindGeneratedSourceRelativePaths(generatedCoreRootPath, typeNameSet);
                if (candidateSourceRelativePaths.Count == 0) {
                    continue;
                }
                if (GeneratedCoreContainsExternalTypeReferences(generatedCoreRootPath, candidateSourceRelativePaths, typeNameSet)) {
                    continue;
                }

                foreach (string relativePath in candidateSourceRelativePaths) {
                    excludedSourceRelativePaths.Add(relativePath);
                }
            }
        }

        /// <summary>
        /// Finds the generated custom physics runtime sources that match the discovered helengine.physics3d type-name set.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        /// <param name="customPhysicsTypeNames">Case-insensitive set of custom physics runtime type names.</param>
        /// <returns>Case-insensitive set of generated custom physics runtime source relative paths.</returns>
        static HashSet<string> FindGeneratedSourceRelativePaths(
            string generatedCoreRootPath,
            HashSet<string> candidateTypeNames) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (candidateTypeNames == null) {
                throw new ArgumentNullException(nameof(candidateTypeNames));
            }

            HashSet<string> relativePaths = new(StringComparer.OrdinalIgnoreCase);
            string[] sourceFilePaths = Directory.GetFiles(generatedCoreRootPath, "*.cpp", SearchOption.AllDirectories);
            for (int index = 0; index < sourceFilePaths.Length; index++) {
                string sourceFilePath = sourceFilePaths[index];
                string fileName = Path.GetFileName(sourceFilePath);
                if (string.Equals(fileName, "generated_unity.cpp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(fileName, "helengine_core_amalgamated.cpp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(fileName, "helengine_core_unity.cpp", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                string typeName = Path.GetFileNameWithoutExtension(sourceFilePath);
                if (!candidateTypeNames.Contains(typeName)) {
                    continue;
                }

                relativePaths.Add(Path.GetRelativePath(generatedCoreRootPath, sourceFilePath).Replace('\\', '/'));
            }

            return relativePaths;
        }

        /// <summary>
        /// Determines whether generated source outside the custom physics runtime cluster still references one of that cluster's types.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute path to the generated core output root.</param>
        /// <param name="customPhysicsGeneratedSourceRelativePaths">Case-insensitive set of generated custom physics runtime source relative paths.</param>
        /// <param name="customPhysicsTypeNames">Case-insensitive set of custom physics runtime type names.</param>
        /// <returns>True when one external generated source or header still references the custom physics runtime cluster.</returns>
        static bool GeneratedCoreContainsExternalTypeReferences(
            string generatedCoreRootPath,
            HashSet<string> candidateGeneratedSourceRelativePaths,
            HashSet<string> candidateTypeNames) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (candidateGeneratedSourceRelativePaths == null) {
                throw new ArgumentNullException(nameof(candidateGeneratedSourceRelativePaths));
            }
            if (candidateTypeNames == null) {
                throw new ArgumentNullException(nameof(candidateTypeNames));
            }

            string[] generatedCodePaths = Directory.GetFiles(generatedCoreRootPath, "*.*", SearchOption.AllDirectories);
            for (int index = 0; index < generatedCodePaths.Length; index++) {
                string generatedCodePath = generatedCodePaths[index];
                string extension = Path.GetExtension(generatedCodePath);
                if (!string.Equals(extension, ".cpp", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(extension, ".hpp", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                string relativePath = Path.GetRelativePath(generatedCoreRootPath, generatedCodePath).Replace('\\', '/');
                string fileName = Path.GetFileName(generatedCodePath);
                if (candidateGeneratedSourceRelativePaths.Contains(relativePath)
                    || candidateGeneratedSourceRelativePaths.Contains(Path.ChangeExtension(relativePath, ".cpp"))
                    || string.Equals(fileName, "generated_unity.cpp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(fileName, "helengine_core_amalgamated.cpp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(fileName, "helengine_core_unity.cpp", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                string contents = File.ReadAllText(generatedCodePath);
                foreach (string typeName in candidateTypeNames) {
                    if (Regex.IsMatch(contents, $@"\b{Regex.Escape(typeName)}\b", RegexOptions.CultureInvariant)) {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Attempts to read one string property from a parsed JSON object.
        /// </summary>
        /// <param name="jsonObject">JSON object being read.</param>
        /// <param name="propertyName">Property name to read.</param>
        /// <param name="value">Read string value when available.</param>
        /// <returns>True when the property existed and contained a string value; otherwise false.</returns>
        static bool TryReadJsonString(JsonObject jsonObject, string propertyName, out string value) {
            if (jsonObject == null) {
                throw new ArgumentNullException(nameof(jsonObject));
            }
            if (string.IsNullOrWhiteSpace(propertyName)) {
                throw new ArgumentException("Property name must be provided.", nameof(propertyName));
            }

            value = string.Empty;
            JsonNode propertyNode = jsonObject[propertyName];
            JsonValue propertyValue = propertyNode as JsonValue;
            if (propertyValue == null || !propertyValue.TryGetValue(out string stringValue) || stringValue == null) {
                return false;
            }

            value = stringValue;
            return true;
        }

        /// <summary>
        /// Attempts to read one boolean property from a parsed JSON object.
        /// </summary>
        /// <param name="jsonObject">JSON object being read.</param>
        /// <param name="propertyName">Property name to read.</param>
        /// <param name="value">Read boolean value when available.</param>
        /// <returns>True when the property existed and contained a boolean value; otherwise false.</returns>
        static bool TryReadJsonBoolean(JsonObject jsonObject, string propertyName, out bool value) {
            if (jsonObject == null) {
                throw new ArgumentNullException(nameof(jsonObject));
            }
            if (string.IsNullOrWhiteSpace(propertyName)) {
                throw new ArgumentException("Property name must be provided.", nameof(propertyName));
            }

            value = false;
            JsonNode propertyNode = jsonObject[propertyName];
            JsonValue propertyValue = propertyNode as JsonValue;
            if (propertyValue == null || !propertyValue.TryGetValue(out bool boolValue)) {
                return false;
            }

            value = boolValue;
            return true;
        }

        /// <summary>
        /// Compares two generated source paths so foundational definitions appear before dependent code.
        /// </summary>
        /// <param name="left">Left source path.</param>
        /// <param name="right">Right source path.</param>
        /// <returns>Sort comparison result.</returns>
        static int CompareAmalgamatedSourcePaths(string left, string right) {
            int leftPriority = GetAmalgamatedSourcePriority(left);
            int rightPriority = GetAmalgamatedSourcePriority(right);
            if (leftPriority != rightPriority) {
                return leftPriority.CompareTo(rightPriority);
            }

            return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns the sort priority used by the amalgamated translation unit generator.
        /// </summary>
        /// <param name="sourcePath">Absolute generated source path.</param>
        /// <returns>Lower values sort earlier.</returns>
        static int GetAmalgamatedSourcePriority(string sourcePath) {
            string fileName = Path.GetFileName(sourcePath);
            if (string.Equals(fileName, "ButtonState.cpp", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(fileName, "KeyState.cpp", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(fileName, "Keys.cpp", StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(fileName, "int2.cpp", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(fileName, "float2.cpp", StringComparison.OrdinalIgnoreCase)) return 4;
            if (string.Equals(fileName, "float3.cpp", StringComparison.OrdinalIgnoreCase)) return 5;
            if (string.Equals(fileName, "float4.cpp", StringComparison.OrdinalIgnoreCase)) return 6;
            if (string.Equals(fileName, "float4x4.cpp", StringComparison.OrdinalIgnoreCase)) return 7;
            if (string.Equals(fileName, "Component.cpp", StringComparison.OrdinalIgnoreCase)) return 8;
            if (string.Equals(fileName, "Entity.cpp", StringComparison.OrdinalIgnoreCase)) return 9;
            if (string.Equals(fileName, "IUpdateable.cpp", StringComparison.OrdinalIgnoreCase)) return 10;
            if (string.Equals(fileName, "UpdateComponent.cpp", StringComparison.OrdinalIgnoreCase)) return 11;
            if (string.Equals(fileName, "CoreInitializationOptions.cpp", StringComparison.OrdinalIgnoreCase)) return 12;
            if (string.Equals(fileName, "ObjectManager.cpp", StringComparison.OrdinalIgnoreCase)) return 13;
            if (string.Equals(fileName, "RenderManager2D.cpp", StringComparison.OrdinalIgnoreCase)) return 14;
            if (string.Equals(fileName, "RenderManager3D.cpp", StringComparison.OrdinalIgnoreCase)) return 15;
            if (string.Equals(fileName, "IInputBackend.cpp", StringComparison.OrdinalIgnoreCase)) return 16;
            if (string.Equals(fileName, "InputActionId.cpp", StringComparison.OrdinalIgnoreCase)) return 17;
            if (string.Equals(fileName, "InputActionState.cpp", StringComparison.OrdinalIgnoreCase)) return 18;
            if (string.Equals(fileName, "InputBinding.cpp", StringComparison.OrdinalIgnoreCase)) return 19;
            if (string.Equals(fileName, "InputContextId.cpp", StringComparison.OrdinalIgnoreCase)) return 20;
            if (string.Equals(fileName, "InputControlId.cpp", StringComparison.OrdinalIgnoreCase)) return 21;
            if (string.Equals(fileName, "InputControlKind.cpp", StringComparison.OrdinalIgnoreCase)) return 22;
            if (string.Equals(fileName, "InputDeviceKind.cpp", StringComparison.OrdinalIgnoreCase)) return 23;
            if (string.Equals(fileName, "InputFrameState.cpp", StringComparison.OrdinalIgnoreCase)) return 24;
            if (string.Equals(fileName, "InputGamepadButton.cpp", StringComparison.OrdinalIgnoreCase)) return 25;
            if (string.Equals(fileName, "InputGamepadState.cpp", StringComparison.OrdinalIgnoreCase)) return 26;
            if (string.Equals(fileName, "InputPointerButton.cpp", StringComparison.OrdinalIgnoreCase)) return 27;
            if (string.Equals(fileName, "InputPointerState.cpp", StringComparison.OrdinalIgnoreCase)) return 28;
            if (string.Equals(fileName, "InputTextState.cpp", StringComparison.OrdinalIgnoreCase)) return 29;
            if (string.Equals(fileName, "InputSystem.cpp", StringComparison.OrdinalIgnoreCase)) return 30;
            if (string.Equals(fileName, "PointerInteraction.cpp", StringComparison.OrdinalIgnoreCase)) return 31;
            if (string.Equals(fileName, "PointerCursorKind.cpp", StringComparison.OrdinalIgnoreCase)) return 32;
            if (string.Equals(fileName, "PointerInteractionSystem.cpp", StringComparison.OrdinalIgnoreCase)) return 33;
            if (string.Equals(fileName, "Core.cpp", StringComparison.OrdinalIgnoreCase)) return 34;
            if (string.Equals(fileName, "CollisionBatcher_1.cpp", StringComparison.OrdinalIgnoreCase)) return 35;
            if (string.Equals(fileName, "BatcherContinuations_1.cpp", StringComparison.OrdinalIgnoreCase)) return 36;
            return 1000;
        }

        /// <summary>
        /// Returns whether one generated file should be merged into the combined native output tree.
        /// </summary>
        /// <param name="sourceFilePath">Candidate source file path.</param>
        /// <returns>True when the file is a native source artifact that should be copied.</returns>
        static bool ShouldMergeGeneratedSourceFile(string sourceFilePath) {
            string extension = Path.GetExtension(sourceFilePath);
            if (!string.Equals(extension, ".cpp", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".hpp", StringComparison.OrdinalIgnoreCase)) {
                return false;
            }

            string fileName = Path.GetFileName(sourceFilePath);
            if (string.Equals(fileName, "helcpp_config.hpp", StringComparison.OrdinalIgnoreCase)) {
                return false;
            } else if (IsEditorOnlyGeneratedSourceFile(fileName)) {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Returns whether one generated native source artifact represents editor-only managed metadata that should never be merged into native generated-core.
        /// </summary>
        /// <param name="fileName">File name of the generated source artifact being evaluated.</param>
        /// <returns>True when the generated file models editor-only managed metadata instead of native runtime behavior.</returns>
        static bool IsEditorOnlyGeneratedSourceFile(string fileName) {
            if (string.IsNullOrWhiteSpace(fileName)) {
                throw new ArgumentException("Generated source file name is required.", nameof(fileName));
            }

            if (string.Equals(fileName, "GeneratedRuntimeModuleManifestAttribute.cpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "GeneratedRuntimeModuleManifestAttribute.hpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "NativeMigrationRequiredAttribute.cpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "NativeMigrationRequiredAttribute.hpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "RuntimeFeatureRequirementAttribute.cpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "RuntimeFeatureRequirementAttribute.hpp", StringComparison.OrdinalIgnoreCase)) {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Gets the build-features object from one parsed conversion report, creating an empty object when it does not exist yet.
        /// </summary>
        /// <param name="reportObject">Parsed conversion report object.</param>
        /// <returns>Build-features object used for decision and metadata merging.</returns>
        static JsonObject GetOrCreateBuildFeaturesObject(JsonObject reportObject) {
            if (reportObject == null) {
                throw new ArgumentNullException(nameof(reportObject));
            }

            JsonObject buildFeatures = reportObject["buildFeatures"] as JsonObject;
            if (buildFeatures != null) {
                return buildFeatures;
            }

            buildFeatures = new JsonObject();
            reportObject["buildFeatures"] = buildFeatures;
            return buildFeatures;
        }

        /// <summary>
        /// Merges feature enablement decisions from one generated report into the combined destination report by promoting any feature enabled by a merged project.
        /// </summary>
        /// <param name="destinationBuildFeatures">Destination build-features object that should be updated in place.</param>
        /// <param name="sourceBuildFeatures">Source build-features object that may enable additional features.</param>
        static void MergeFeatureDecisionArray(JsonObject destinationBuildFeatures, JsonObject sourceBuildFeatures) {
            if (destinationBuildFeatures == null) {
                throw new ArgumentNullException(nameof(destinationBuildFeatures));
            }
            if (sourceBuildFeatures == null) {
                throw new ArgumentNullException(nameof(sourceBuildFeatures));
            }

            JsonArray destinationDecisions = GetOrCreateFeatureArray(destinationBuildFeatures, "decisions");
            JsonArray sourceDecisions = GetOrCreateFeatureArray(sourceBuildFeatures, "decisions");
            for (int index = 0; index < sourceDecisions.Count; index++) {
                JsonObject sourceDecision = sourceDecisions[index] as JsonObject;
                if (sourceDecision == null) {
                    continue;
                }

                string featureName = ReadJsonString(sourceDecision, "feature");
                if (string.IsNullOrWhiteSpace(featureName)) {
                    continue;
                }

                int destinationIndex = FindFeatureDecisionIndex(destinationDecisions, featureName);
                if (destinationIndex < 0) {
                    destinationDecisions.Add(sourceDecision.DeepClone());
                    continue;
                }

                JsonObject destinationDecision = destinationDecisions[destinationIndex] as JsonObject;
                if (destinationDecision == null) {
                    destinationDecisions[destinationIndex] = sourceDecision.DeepClone();
                    continue;
                }

                bool sourceEnabled = ReadJsonBoolean(sourceDecision, "enabled");
                bool destinationEnabled = ReadJsonBoolean(destinationDecision, "enabled");
                if (!sourceEnabled || destinationEnabled) {
                    continue;
                }

                destinationDecision["enabled"] = true;
                destinationDecision["origin"] = ReadJsonString(sourceDecision, "origin");
            }
        }

        /// <summary>
        /// Merges one metadata array such as detected roots or conflicts into the destination report while preserving existing entries and appending new unique entries.
        /// </summary>
        /// <param name="destinationBuildFeatures">Destination build-features object that should be updated in place.</param>
        /// <param name="sourceBuildFeatures">Source build-features object that may contribute additional metadata records.</param>
        /// <param name="propertyName">Metadata array property name, such as <c>detectedRoots</c> or <c>conflicts</c>.</param>
        static void MergeFeatureMetadataArray(JsonObject destinationBuildFeatures, JsonObject sourceBuildFeatures, string propertyName) {
            if (destinationBuildFeatures == null) {
                throw new ArgumentNullException(nameof(destinationBuildFeatures));
            }
            if (sourceBuildFeatures == null) {
                throw new ArgumentNullException(nameof(sourceBuildFeatures));
            }
            if (string.IsNullOrWhiteSpace(propertyName)) {
                throw new ArgumentException("Property name must be provided.", nameof(propertyName));
            }

            JsonArray destinationArray = GetOrCreateFeatureArray(destinationBuildFeatures, propertyName);
            JsonArray sourceArray = GetOrCreateFeatureArray(sourceBuildFeatures, propertyName);
            HashSet<string> existingEntries = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < destinationArray.Count; index++) {
                JsonNode destinationNode = destinationArray[index];
                if (destinationNode == null) {
                    continue;
                }

                existingEntries.Add(destinationNode.ToJsonString());
            }

            for (int index = 0; index < sourceArray.Count; index++) {
                JsonNode sourceNode = sourceArray[index];
                if (sourceNode == null) {
                    continue;
                }

                string serializedEntry = sourceNode.ToJsonString();
                if (existingEntries.Contains(serializedEntry)) {
                    continue;
                }

                destinationArray.Add(sourceNode.DeepClone());
                existingEntries.Add(serializedEntry);
            }
        }

        /// <summary>
        /// Gets one JSON array from the supplied object, creating an empty array when the property does not exist yet.
        /// </summary>
        /// <param name="parentObject">Parent JSON object that owns the requested array property.</param>
        /// <param name="propertyName">Array property name to resolve.</param>
        /// <returns>Resolved JSON array instance.</returns>
        static JsonArray GetOrCreateFeatureArray(JsonObject parentObject, string propertyName) {
            if (parentObject == null) {
                throw new ArgumentNullException(nameof(parentObject));
            }
            if (string.IsNullOrWhiteSpace(propertyName)) {
                throw new ArgumentException("Property name must be provided.", nameof(propertyName));
            }

            JsonArray jsonArray = parentObject[propertyName] as JsonArray;
            if (jsonArray != null) {
                return jsonArray;
            }

            jsonArray = new JsonArray();
            parentObject[propertyName] = jsonArray;
            return jsonArray;
        }

        /// <summary>
        /// Finds the zero-based index of one feature-decision record in the supplied decision array.
        /// </summary>
        /// <param name="decisions">Decision array to search.</param>
        /// <param name="featureName">Feature name to match.</param>
        /// <returns>Zero-based index when found; otherwise <c>-1</c>.</returns>
        static int FindFeatureDecisionIndex(JsonArray decisions, string featureName) {
            if (decisions == null) {
                throw new ArgumentNullException(nameof(decisions));
            }
            if (string.IsNullOrWhiteSpace(featureName)) {
                throw new ArgumentException("Feature name must be provided.", nameof(featureName));
            }

            for (int index = 0; index < decisions.Count; index++) {
                JsonObject decisionObject = decisions[index] as JsonObject;
                if (decisionObject == null) {
                    continue;
                }

                if (string.Equals(ReadJsonString(decisionObject, "feature"), featureName, StringComparison.Ordinal)) {
                    return index;
                }
            }

            return -1;
        }

        /// <summary>
        /// Reads one string property from a JSON object and returns an empty string when the property is missing.
        /// </summary>
        /// <param name="jsonObject">JSON object to inspect.</param>
        /// <param name="propertyName">Property name to read.</param>
        /// <returns>Resolved string value, or an empty string when the property is absent.</returns>
        static string ReadJsonString(JsonObject jsonObject, string propertyName) {
            if (jsonObject == null) {
                throw new ArgumentNullException(nameof(jsonObject));
            }
            if (string.IsNullOrWhiteSpace(propertyName)) {
                throw new ArgumentException("Property name must be provided.", nameof(propertyName));
            }

            JsonNode valueNode = jsonObject[propertyName];
            return valueNode?.GetValue<string>() ?? string.Empty;
        }

        /// <summary>
        /// Reads one boolean property from a JSON object and returns false when the property is missing or not a boolean value.
        /// </summary>
        /// <param name="jsonObject">JSON object to inspect.</param>
        /// <param name="propertyName">Property name to read.</param>
        /// <returns>Resolved boolean value when present; otherwise false.</returns>
        static bool ReadJsonBoolean(JsonObject jsonObject, string propertyName) {
            if (jsonObject == null) {
                throw new ArgumentNullException(nameof(jsonObject));
            }
            if (string.IsNullOrWhiteSpace(propertyName)) {
                throw new ArgumentException("Property name must be provided.", nameof(propertyName));
            }

            JsonNode valueNode = jsonObject[propertyName];
            if (valueNode == null) {
                return false;
            }

            try {
                return valueNode.GetValue<bool>();
            } catch (InvalidOperationException) {
                return false;
            } catch (FormatException) {
                return false;
            }
        }

        /// <summary>
        /// Combines the selected codegen option values with the platform feature symbols used by portable input conversion.
        /// </summary>
        /// <param name="selectedCodegenOptionValues">Selected codegen option values persisted by the editor.</param>
        /// <param name="additionalPreprocessorSymbols">Feature symbols injected for portable-input compilation.</param>
        /// <returns>Combined preprocessor symbol string ready for the codegen CLI.</returns>
        static string CombinePreprocessorSymbols(
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            IReadOnlyList<string> additionalPreprocessorSymbols) {
            List<string> symbols = new();
            if (selectedCodegenOptionValues != null
                && selectedCodegenOptionValues.TryGetValue("additional-preprocessor-symbols", out string selectedSymbols)
                && !string.IsNullOrWhiteSpace(selectedSymbols)) {
                symbols.AddRange(selectedSymbols.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }

            for (int index = 0; index < additionalPreprocessorSymbols.Count; index++) {
                string symbol = additionalPreprocessorSymbols[index];
                if (string.IsNullOrWhiteSpace(symbol)) {
                    continue;
                }

                if (!symbols.Contains(symbol, StringComparer.OrdinalIgnoreCase)) {
                    symbols.Add(symbol);
                }
            }

            return symbols.Count > 0 ? string.Join(';', symbols) : string.Empty;
        }

        /// <summary>
        /// Adds unique symbols from one ordered source list into one mutable destination list.
        /// </summary>
        /// <param name="symbols">Destination list receiving unique symbols.</param>
        /// <param name="symbolsToAdd">Ordered source symbols.</param>
        static void AddUniqueSymbols(List<string> symbols, IReadOnlyList<string> symbolsToAdd) {
            if (symbols == null) {
                throw new ArgumentNullException(nameof(symbols));
            }
            if (symbolsToAdd == null) {
                throw new ArgumentNullException(nameof(symbolsToAdd));
            }

            for (int index = 0; index < symbolsToAdd.Count; index++) {
                string symbol = symbolsToAdd[index];
                if (string.IsNullOrWhiteSpace(symbol)) {
                    continue;
                }

                if (!symbols.Contains(symbol, StringComparer.OrdinalIgnoreCase)) {
                    symbols.Add(symbol);
                }
            }
        }

        /// <summary>
        /// Quotes one process argument for display purposes.
        /// </summary>
        static string QuoteArgument(string argument) {
            if (string.IsNullOrEmpty(argument)) {
                return "\"\"";
            }

            if (argument.IndexOfAny([' ', '\t', '"']) < 0) {
                return argument;
            }

            return "\"" + argument.Replace("\"", "\\\"") + "\"";
        }
    }
}

