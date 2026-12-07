using System.Diagnostics;
using System.Text;
using helengine.baseplatform.Builders;
using helengine.baseplatform.Definitions;
using helengine.baseplatform.Manifest;

namespace helengine.editor {
    /// <summary>
    /// Compiles authored project code modules through the bundled codegen CLI for the shared build graph.
    /// </summary>
    internal sealed class EditorPlatformCodeCookService {
        readonly string ProjectRootPath;
        readonly IEditorCodegenToolRunner CodegenToolRunner;

        public EditorPlatformCodeCookService(string projectRootPath, IEditorCodegenToolRunner codegenToolRunner = null) {
            if (string.IsNullOrWhiteSpace(projectRootPath)) {
                throw new ArgumentException("Project root path must be provided.", nameof(projectRootPath));
            }

            ProjectRootPath = Path.GetFullPath(projectRootPath);
            CodegenToolRunner = codegenToolRunner ?? ProcessEditorCodegenToolRunner.Instance;
        }

        /// <summary>Compiles runtime modules with the platform contract symbols used by generated Core, while keeping managed module projects unchanged.</summary>
        /// <param name="manifestDocument">Authored module boundaries and dependency declarations.</param>
        /// <param name="platformId">Target platform identifier.</param>
        /// <param name="runtimeSpecializationId">Storage profile's runtime specialization.</param>
        /// <param name="codegenToolPath">Bundled converter executable.</param>
        /// <param name="codegenProfile">Selected native conversion profile.</param>
        /// <param name="inferredRootModuleIds">Modules referenced by the cooked scenes.</param>
        /// <param name="selectedOptionValues">Effective native profile options.</param>
        /// <param name="outputRootPath">Generated authored module output directory.</param>
        /// <param name="selectedEnvironmentId">Authored build environment.</param>
        /// <param name="runtimeContractPreprocessorSymbols">Required symbols declared by the platform runtime contract, applied only during native conversion.</param>
        /// <param name="generatedCoreProjectPaths">Engine plugin projects the platform transpiles with generated-core; every engine module a compiled module declares must be one of them.</param>
        /// <returns>Compiled module records for the packaged runtime.</returns>
        public PlatformBuildCodeModule[] CompileModules(
            EditorCodeModuleManifestDocument manifestDocument,
            string platformId,
            string runtimeSpecializationId,
            string codegenToolPath,
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyList<string> inferredRootModuleIds,
            IReadOnlyDictionary<string, string> selectedOptionValues,
            string outputRootPath,
            string selectedEnvironmentId = "",
            IReadOnlyList<string> runtimeContractPreprocessorSymbols = null,
            IReadOnlyList<string> generatedCoreProjectPaths = null) {
            if (manifestDocument == null) {
                throw new ArgumentNullException(nameof(manifestDocument));
            }
            if (string.IsNullOrWhiteSpace(platformId)) {
                throw new ArgumentException("Platform id must be provided.", nameof(platformId));
            }
            if (string.IsNullOrWhiteSpace(runtimeSpecializationId)) {
                throw new ArgumentException("Runtime specialization id must be provided.", nameof(runtimeSpecializationId));
            }
            if (string.IsNullOrWhiteSpace(outputRootPath)) {
                throw new ArgumentException("Output root path must be provided.", nameof(outputRootPath));
            }

            NumericPrecisionPolicy numericPolicy = PlatformNumericPolicyResolver.Read(selectedOptionValues ?? new Dictionary<string, string>(), NumericPrecisionPolicy.Default);
            Directory.CreateDirectory(outputRootPath);
            List<PlatformBuildCodeModule> compiledModules = [];
            EditorCodeModuleManifestEntry[] modulesToCompile = ResolveModulesToCompile(manifestDocument, inferredRootModuleIds);
            Dictionary<string, string> moduleProjectPaths = new(StringComparer.OrdinalIgnoreCase);
            string moduleProjectsRootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputRootPath)) + "-projects";
            for (int index = 0; index < modulesToCompile.Length; index++) {
                EditorCodeModuleManifestEntry moduleEntry = modulesToCompile[index];
                moduleProjectPaths[moduleEntry.ModuleId] = Path.Combine(moduleProjectsRootPath, moduleEntry.ModuleId, moduleEntry.ModuleId + ".csproj");
            }

            for (int index = 0; index < modulesToCompile.Length; index++) {
                EditorCodeModuleManifestEntry moduleEntry = modulesToCompile[index];
                if (!ModuleContainsAnyScripts(moduleEntry)) {
                    continue;
                }
                if (string.IsNullOrWhiteSpace(codegenToolPath)) {
                    throw new InvalidOperationException($"Code module '{moduleEntry.ModuleId}' requires a codegen tool path.");
                }
                if (codegenProfile == null) {
                    throw new InvalidOperationException($"Code module '{moduleEntry.ModuleId}' requires a selected codegen profile.");
                }
                if (codegenProfile.OutputLanguage != PlatformCodegenLanguage.Cpp) {
                    throw new NotSupportedException($"Code module '{moduleEntry.ModuleId}' requested unsupported output language '{codegenProfile.OutputLanguage}'.");
                }
            }

            for (int index = 0; index < modulesToCompile.Length; index++) {
                EditorEngineModuleReferences.ValidateTranspiledByPlatform(modulesToCompile[index], platformId, generatedCoreProjectPaths ?? []);
            }

            for (int index = 0; index < modulesToCompile.Length; index++) {
                EditorCodeModuleManifestEntry moduleEntry = modulesToCompile[index];
                string moduleProjectRootPath = Path.Combine(moduleProjectsRootPath, moduleEntry.ModuleId);
                WriteModuleProjectFile(moduleEntry, moduleProjectRootPath, platformId, moduleProjectPaths, selectedEnvironmentId);
            }

            for (int index = 0; index < modulesToCompile.Length; index++) {
                EditorCodeModuleManifestEntry moduleEntry = modulesToCompile[index];
                if (!ModuleContainsAnyScripts(moduleEntry)) {
                    continue;
                }

                string moduleRootPath = Path.Combine(outputRootPath, moduleEntry.ModuleId);
                string projectFilePath = moduleProjectPaths[moduleEntry.ModuleId];
                IReadOnlyList<string> platformSymbols = EditorGeneratedCoreRegenerationService.CombineAdditionalPreprocessorSymbols(
                    EditorPlatformPreprocessorSymbolService.ResolveGameplaySymbols(platformId, selectedEnvironmentId),
                    runtimeContractPreprocessorSymbols ?? []);
                if (selectedOptionValues != null
                    && selectedOptionValues.TryGetValue("additional-preprocessor-symbols", out string selectedSymbols)
                    && !string.IsNullOrWhiteSpace(selectedSymbols)) {
                    platformSymbols = EditorGeneratedCoreRegenerationService.CombineAdditionalPreprocessorSymbols(
                        platformSymbols,
                        selectedSymbols.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                }
                string languageToken = "cpp";
                string endiannessToken = codegenProfile.Endianness == helengine.baseplatform.Profiles.PlatformSerializationEndianness.BigEndian
                    ? "big"
                    : "little";
                List<string> arguments = [
                    "--cpp",
                    "--project", projectFilePath,
                    "--output", moduleRootPath,
                    "--feature-catalog", EditorGeneratedCoreRegenerationService.ResolveHelengineFeatureCatalogPath(),
                    "--platform", platformId,
                    "--set", $"runtime-specialization={runtimeSpecializationId}",
                    "--set", "include-project-defined-preprocessor-symbols=true",
                    "--language", languageToken,
                    "--endianness", endiannessToken
                ];
                if (platformSymbols.Count > 0) {
                    arguments.Add("--set");
                    arguments.Add($"additional-preprocessor-symbols={string.Join(",", platformSymbols)}");
                }

                if (selectedOptionValues != null) {
                    foreach (KeyValuePair<string, string> selectedOption in selectedOptionValues.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)) {
                        if (string.IsNullOrWhiteSpace(selectedOption.Key)
                            || string.IsNullOrWhiteSpace(selectedOption.Value)
                            || string.Equals(selectedOption.Key, "include-project-defined-preprocessor-symbols", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(selectedOption.Key, "additional-preprocessor-symbols", StringComparison.OrdinalIgnoreCase)) {
                            continue;
                        }

                        arguments.Add("--set");
                        arguments.Add($"{selectedOption.Key}={selectedOption.Value}");
                    }
                }

                CodegenToolRunner.Run(codegenToolPath, arguments, ProjectRootPath);
                compiledModules.Add(new PlatformBuildCodeModule(
                    moduleEntry.ModuleId,
                    NormalizeRelativePath(Path.Combine("code", moduleEntry.ModuleId)),
                    runtimeSpecializationId,
                    moduleEntry.LoadScopes,
                    moduleEntry.DependencyModuleIds, numericPolicy));
            }

            return [.. compiledModules];
        }

        /// <summary>Emits one native feature manifest through the selected converter's official producer after all project reports have been combined.</summary>
        /// <param name="codegenToolPath">Converter selected by the build graph, including its published producer implementation.</param>
        /// <param name="generatedCoreRoot">Official merged native source tree containing the combined conversion report.</param>
        internal void WriteCombinedFeatureManifest(string codegenToolPath, string generatedCoreRoot) {
            CodegenToolRunner.Run(codegenToolPath, [
                "--write-feature-manifest", "--report", Path.Combine(generatedCoreRoot, "cpp-conversion-report.json"),
                "--feature-catalog", EditorGeneratedCoreRegenerationService.ResolveHelengineFeatureCatalogPath(),
                "--output", generatedCoreRoot
            ], ProjectRootPath);
        }

        static HashSet<string> BuildInferredRootModuleIdSet(IReadOnlyList<string> inferredRootModuleIds) {
            HashSet<string> inferredRootModuleIdSet = new(StringComparer.OrdinalIgnoreCase);
            if (inferredRootModuleIds == null) {
                return inferredRootModuleIdSet;
            }

            for (int index = 0; index < inferredRootModuleIds.Count; index++) {
                string inferredRootModuleId = inferredRootModuleIds[index];
                if (!string.IsNullOrWhiteSpace(inferredRootModuleId)) {
                    inferredRootModuleIdSet.Add(inferredRootModuleId);
                }
            }

            return inferredRootModuleIdSet;
        }

        /// <summary>
        /// Returns true when the supplied assembly/module id belongs to the built-in engine runtime rather than an authored project module.
        /// </summary>
        /// <param name="moduleId">Assembly or module id inferred from a cooked scripted component type.</param>
        /// <returns>True when the id belongs to the engine runtime; otherwise false.</returns>
        static bool IsEngineOwnedAssemblyModuleId(string moduleId) {
            if (string.IsNullOrWhiteSpace(moduleId)) {
                return false;
            }

            return moduleId.StartsWith("helengine.", StringComparison.OrdinalIgnoreCase);
        }

        internal static EditorCodeModuleManifestEntry[] ResolveModulesToCompile(
            EditorCodeModuleManifestDocument manifestDocument,
            IReadOnlyList<string> inferredRootModuleIds) {
            if (manifestDocument == null) {
                throw new ArgumentNullException(nameof(manifestDocument));
            }

            Dictionary<string, EditorCodeModuleManifestEntry> modulesById = new(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < manifestDocument.Modules.Length; index++) {
                EditorCodeModuleManifestEntry moduleEntry = manifestDocument.Modules[index];
                modulesById[moduleEntry.ModuleId] = moduleEntry;
            }

            List<EditorCodeModuleManifestEntry> orderedModules = [];
            HashSet<string> visitedModuleIds = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> activeModuleIds = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> inferredRootModuleIdSet = BuildInferredRootModuleIdSet(inferredRootModuleIds);
            if (inferredRootModuleIdSet.Count > 0) {
                List<string> missingInferredRootModuleIds = [];
                foreach (string inferredRootModuleId in inferredRootModuleIdSet) {
                    if (IsEngineOwnedAssemblyModuleId(inferredRootModuleId)) {
                        continue;
                    }

                    if (!modulesById.TryGetValue(inferredRootModuleId, out EditorCodeModuleManifestEntry inferredRootModule)
                        || inferredRootModule.ModuleKind != EditorCodeModuleKind.Runtime) {
                        missingInferredRootModuleIds.Add(inferredRootModuleId);
                    }
                }

                if (missingInferredRootModuleIds.Count > 0) {
                    throw new InvalidOperationException(
                        $"Inferred runtime module id(s) {string.Join(", ", missingInferredRootModuleIds)} were not found in the authored runtime module manifest.");
                }
            }

            if (inferredRootModuleIdSet.Count == 0) {
                return [];
            }

            foreach (string inferredRootModuleId in inferredRootModuleIdSet) {
                if (IsEngineOwnedAssemblyModuleId(inferredRootModuleId)) {
                    continue;
                }

                EditorCodeModuleManifestEntry moduleEntry = modulesById[inferredRootModuleId];
                VisitModule(moduleEntry, modulesById, orderedModules, visitedModuleIds, activeModuleIds);
            }

            return [.. orderedModules];
        }

        static void VisitModule(
            EditorCodeModuleManifestEntry moduleEntry,
            IReadOnlyDictionary<string, EditorCodeModuleManifestEntry> modulesById,
            List<EditorCodeModuleManifestEntry> orderedModules,
            HashSet<string> visitedModuleIds,
            HashSet<string> activeModuleIds) {
            if (moduleEntry == null) {
                return;
            }

            if (visitedModuleIds.Contains(moduleEntry.ModuleId)) {
                return;
            }

            if (!activeModuleIds.Add(moduleEntry.ModuleId)) {
                throw new InvalidOperationException($"Code module dependency cycle detected at '{moduleEntry.ModuleId}'.");
            }

            for (int index = 0; index < moduleEntry.DependencyModuleIds.Length; index++) {
                string dependencyModuleId = moduleEntry.DependencyModuleIds[index];
                if (string.IsNullOrWhiteSpace(dependencyModuleId)) {
                    continue;
                }

                if (!modulesById.TryGetValue(dependencyModuleId, out EditorCodeModuleManifestEntry? dependencyModuleEntry)) {
                    throw new InvalidOperationException(
                        $"Code module '{moduleEntry.ModuleId}' depends on missing module '{dependencyModuleId}'.");
                }

                VisitModule(dependencyModuleEntry, modulesById, orderedModules, visitedModuleIds, activeModuleIds);
            }

            activeModuleIds.Remove(moduleEntry.ModuleId);
            visitedModuleIds.Add(moduleEntry.ModuleId);
            orderedModules.Add(moduleEntry);
        }

        bool ModuleContainsAnyScripts(EditorCodeModuleManifestEntry moduleEntry) {
            return EnumerateModuleScriptFiles(moduleEntry).Any();
        }

        /// <summary>
        /// Writes one synthetic SDK project for a code module and its prepared module-project dependencies.
        /// </summary>
        /// <param name="moduleEntry">Module manifest entry whose source files are compiled by the project.</param>
        /// <param name="moduleProjectRootPath">Build-workspace directory that owns the synthetic project and its intermediate files.</param>
        /// <param name="platformId">Target platform used to select preprocessor symbols.</param>
        /// <param name="moduleProjectPaths">Prepared project paths keyed by module id for the complete selected dependency closure.</param>
        /// <param name="selectedEnvironmentId">Optional environment used to select platform symbols.</param>
        /// <returns>The generated synthetic project file path.</returns>
        string WriteModuleProjectFile(EditorCodeModuleManifestEntry moduleEntry, string moduleProjectRootPath, string platformId, IReadOnlyDictionary<string, string> moduleProjectPaths, string selectedEnvironmentId = "") {
            if (moduleEntry == null) {
                throw new ArgumentNullException(nameof(moduleEntry));
            }
            if (string.IsNullOrWhiteSpace(platformId)) {
                throw new ArgumentException("Platform id must be provided.", nameof(platformId));
            }
            if (string.IsNullOrWhiteSpace(moduleProjectRootPath)) {
                throw new ArgumentException("Module project root path must be provided.", nameof(moduleProjectRootPath));
            }
            if (moduleProjectPaths == null) {
                throw new ArgumentNullException(nameof(moduleProjectPaths));
            }

            string projectRootPath = Path.GetFullPath(moduleProjectRootPath);
            Directory.CreateDirectory(projectRootPath);
            string generatedGlobalUsingsPath = WriteGeneratedGlobalUsingsFile(projectRootPath, moduleEntry);
            string intermediateRootPath = Path.Combine(projectRootPath, "obj");
            string outputPath = Path.Combine(projectRootPath, moduleEntry.ModuleId + ".csproj");
            IReadOnlyList<string> platformSymbols = EditorPlatformPreprocessorSymbolService.ResolveGameplaySymbols(platformId, selectedEnvironmentId);
            StringBuilder projectBuilder = new();
            projectBuilder.AppendLine("<Project Sdk=\"Microsoft.NET.Sdk\">");
            projectBuilder.AppendLine("  <PropertyGroup>");
            projectBuilder.AppendLine("    <TargetFramework>net9.0</TargetFramework>");
            projectBuilder.AppendLine("    <OutputType>Library</OutputType>");
            projectBuilder.AppendLine("    <ImplicitUsings>enable</ImplicitUsings>");
            projectBuilder.AppendLine("    <Nullable>disable</Nullable>");
            projectBuilder.AppendLine("    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>");
            projectBuilder.AppendLine("    <EnableDefaultNoneItems>false</EnableDefaultNoneItems>");
            projectBuilder.AppendLine("    <EnableDefaultContentItems>false</EnableDefaultContentItems>");
            projectBuilder.AppendLine("    <EnableDefaultEmbeddedResourceItems>false</EnableDefaultEmbeddedResourceItems>");
            projectBuilder.AppendLine("    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>");
            projectBuilder.AppendLine("    <GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute>");
            projectBuilder.AppendLine($"    <BaseIntermediateOutputPath>{EscapeXml(intermediateRootPath)}{Path.DirectorySeparatorChar}</BaseIntermediateOutputPath>");
            if (platformSymbols.Count > 0) {
                projectBuilder.AppendLine($"    <DefineConstants>{EscapeXml(string.Join(";", platformSymbols))}</DefineConstants>");
            }
            projectBuilder.AppendLine("  </PropertyGroup>");
            projectBuilder.AppendLine("  <ItemGroup>");
            projectBuilder.AppendLine($"    <Reference Include=\"helengine.core\" HintPath=\"{EscapeXml(typeof(Core).Assembly.Location)}\" />");
            projectBuilder.AppendLine($"    <Reference Include=\"helengine.managed\" HintPath=\"{EscapeXml(typeof(IScriptTypeResolver).Assembly.Location)}\" />");
            projectBuilder.AppendLine($"    <Reference Include=\"helengine.shader\" HintPath=\"{EscapeXml(typeof(ShaderRuntimeMaterial).Assembly.Location)}\" />");
            projectBuilder.AppendLine($"    <Reference Include=\"helengine.vfx\" HintPath=\"{EscapeXml(typeof(helengine.vfx.VfxEffectInstance).Assembly.Location)}\" />");
            projectBuilder.AppendLine($"    <Reference Include=\"helengine.input\" HintPath=\"{EscapeXml(typeof(InputSystem).Assembly.Location)}\" />");
            projectBuilder.AppendLine($"    <Reference Include=\"helengine.nativeownership\" HintPath=\"{EscapeXml(typeof(NativeBorrowedReturnAttribute).Assembly.Location)}\" />");
            projectBuilder.AppendLine($"    <Reference Include=\"helengine.physics\" HintPath=\"{EscapeXml(typeof(RigidBody3DComponent).Assembly.Location)}\" />");
            for (int index = 0; index < moduleEntry.EngineModules.Length; index++) {
                string engineModuleId = moduleEntry.EngineModules[index];
                string engineModuleAssemblyPath = EditorEngineModuleReferences.ResolveAssemblyPath(moduleEntry.ModuleId, engineModuleId);
                projectBuilder.AppendLine($"    <Reference Include=\"{EscapeXml(engineModuleId)}\" HintPath=\"{EscapeXml(engineModuleAssemblyPath)}\" />");
            }
            projectBuilder.AppendLine("  </ItemGroup>");
            foreach (string dependencyModuleId in moduleEntry.DependencyModuleIds
                .Where(dependencyModuleId => !string.IsNullOrWhiteSpace(dependencyModuleId))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(dependencyModuleId => dependencyModuleId, StringComparer.OrdinalIgnoreCase)) {
                if (!moduleProjectPaths.TryGetValue(dependencyModuleId, out string dependencyProjectPath)) {
                    if (IsEngineOwnedAssemblyModuleId(dependencyModuleId)) {
                        continue;
                    }

                    throw new InvalidOperationException(
                        $"Code module '{moduleEntry.ModuleId}' depends on module project '{dependencyModuleId}', but no generated project path was prepared.");
                }

                string relativeDependencyProjectPath = Path.GetRelativePath(projectRootPath, dependencyProjectPath);
                projectBuilder.AppendLine("  <ItemGroup>");
                projectBuilder.AppendLine($"    <ProjectReference Include=\"{EscapeXml(relativeDependencyProjectPath)}\" />");
                projectBuilder.AppendLine("  </ItemGroup>");
            }
            projectBuilder.AppendLine("  <ItemGroup>");
            projectBuilder.AppendLine($"    <Compile Include=\"{EscapeXml(generatedGlobalUsingsPath)}\" />");

            string compileGlob = Path.Combine(ResolveProjectPath(moduleEntry.FolderPath), "**", "*.cs");
            projectBuilder.AppendLine($"    <Compile Include=\"{EscapeXml(compileGlob)}\" />");
            for (int index = 0; index < moduleEntry.NestedModuleFolderPaths.Length; index++) {
                string nestedCompileGlob = Path.Combine(ResolveProjectPath(moduleEntry.NestedModuleFolderPaths[index]), "**", "*.cs");
                projectBuilder.AppendLine($"    <Compile Remove=\"{EscapeXml(nestedCompileGlob)}\" />");
            }
            string testCompileGlob = Path.Combine(ResolveProjectPath(moduleEntry.FolderPath), "**", "*.tests", "**", "*.cs");
            projectBuilder.AppendLine($"    <Compile Remove=\"{EscapeXml(testCompileGlob)}\" />");

            projectBuilder.AppendLine("  </ItemGroup>");
            projectBuilder.AppendLine("</Project>");
            File.WriteAllText(outputPath, projectBuilder.ToString());
            return outputPath;
        }

        /// <summary>
        /// Writes the generated global-usings file required for one synthetic module project so runtime scripts resolve the shared engine namespaces consistently.
        /// </summary>
        /// <param name="projectRootPath">Synthetic module project root that owns generated build inputs.</param>
        /// <param name="moduleEntry">Module entry whose kind determines the required global usings.</param>
        /// <returns>Absolute generated global-usings file path.</returns>
        static string WriteGeneratedGlobalUsingsFile(string projectRootPath, EditorCodeModuleManifestEntry moduleEntry) {
            if (string.IsNullOrWhiteSpace(projectRootPath)) {
                throw new ArgumentException("Project root path must be provided.", nameof(projectRootPath));
            }
            if (moduleEntry == null) {
                throw new ArgumentNullException(nameof(moduleEntry));
            }

            string outputPath = Path.Combine(projectRootPath, "GlobalUsings.g.cs");
            StringBuilder builder = new();
            builder.AppendLine("global using helengine;");
            if (moduleEntry.ModuleKind == EditorCodeModuleKind.Editor) {
                builder.AppendLine("global using helengine.editor;");
            }

            File.WriteAllText(outputPath, builder.ToString());
            return outputPath;
        }

        IEnumerable<string> EnumerateModuleScriptFiles(EditorCodeModuleManifestEntry moduleEntry) {
            string moduleRootPath = ResolveProjectPath(moduleEntry.FolderPath);
            if (!Directory.Exists(moduleRootPath)) {
                yield break;
            }

            HashSet<string> excludedNestedFolderPaths = new(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < moduleEntry.NestedModuleFolderPaths.Length; index++) {
                excludedNestedFolderPaths.Add(ResolveProjectPath(moduleEntry.NestedModuleFolderPaths[index]));
            }

            foreach (string scriptPath in Directory.EnumerateFiles(moduleRootPath, "*.cs", SearchOption.AllDirectories)) {
                bool isInNestedModuleFolder = false;
                foreach (string nestedFolderPath in excludedNestedFolderPaths) {
                    if (scriptPath.StartsWith(nestedFolderPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(Path.GetDirectoryName(scriptPath), nestedFolderPath, StringComparison.OrdinalIgnoreCase)) {
                        isInNestedModuleFolder = true;
                        break;
                    }
                }

                if (!isInNestedModuleFolder) {
                    yield return scriptPath;
                }
            }
        }

        string ResolveProjectPath(string relativeOrAbsolutePath) {
            if (string.IsNullOrWhiteSpace(relativeOrAbsolutePath)) {
                throw new ArgumentException("Module source root must be provided.", nameof(relativeOrAbsolutePath));
            }

            string resolvedPath = Path.IsPathRooted(relativeOrAbsolutePath)
                ? relativeOrAbsolutePath
                : Path.Combine(ProjectRootPath, relativeOrAbsolutePath);
            return Path.GetFullPath(resolvedPath);
        }

        static string NormalizeRelativePath(string relativePath) {
            return relativePath.Replace('\\', '/');
        }

        static string EscapeXml(string value) {
            return System.Security.SecurityElement.Escape(value) ?? string.Empty;
        }

    }

    public interface IEditorCodegenToolRunner {
        void Run(string toolPath, IReadOnlyList<string> arguments, string workingDirectory);
    }

    internal sealed class ProcessEditorCodegenToolRunner : IEditorCodegenToolRunner {
        public static ProcessEditorCodegenToolRunner Instance { get; } = new ProcessEditorCodegenToolRunner();

        public void Run(string toolPath, IReadOnlyList<string> arguments, string workingDirectory) {
            if (string.IsNullOrWhiteSpace(toolPath)) {
                throw new ArgumentException("Codegen tool path must be provided.", nameof(toolPath));
            }

            // Fresh synthetic module projects have no assets file yet. Without restore Roslyn can load
            // engine metadata while missing System.Runtime, which changes external structs into reference types.
            for (int index = 0; index < arguments.Count - 1; index++) {
                if (string.Equals(arguments[index], "--project", StringComparison.Ordinal)) {
                    Run("dotnet", ["restore", arguments[index + 1], "--nologo"], workingDirectory);
                    break;
                }
            }

            ProcessStartInfo startInfo = new() {
                FileName = toolPath,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            for (int index = 0; index < arguments.Count; index++) {
                startInfo.ArgumentList.Add(arguments[index]);
            }

            NativeProcessRunResult result = new NativeProcessRunner().Run(startInfo, CancellationToken.None);
            if (result.ExitCode != 0) {
                throw new InvalidOperationException(
                    $"Codegen tool '{toolPath}' failed with exit code {result.ExitCode}.{Environment.NewLine}{result.StandardOutput}{Environment.NewLine}{result.StandardError}".Trim());
            }
        }
    }
}
