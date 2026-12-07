using System.Reflection;
using helengine.baseplatform.Definitions;
using helengine.baseplatform.Manifest;
using helengine.baseplatform.Profiles;
using Xunit;

namespace helengine.editor.tests.managers.project;

/// <summary>
/// Verifies authored code modules are mapped into shared build-graph module records.
/// </summary>
public sealed class EditorPlatformCodeCookServiceTests : IDisposable {
    readonly string ProjectRootPath;
    readonly string OutputRootPath;

    public EditorPlatformCodeCookServiceTests() {
        ProjectRootPath = Path.Combine(Path.GetTempPath(), "helengine-code-cook-tests", Guid.NewGuid().ToString("N"));
        OutputRootPath = Path.Combine(ProjectRootPath, "Build", "code");
        Directory.CreateDirectory(ProjectRootPath);
        Directory.CreateDirectory(OutputRootPath);
        Directory.CreateDirectory(Path.Combine(ProjectRootPath, "assets", "Scripts"));
        File.WriteAllText(
            Path.Combine(ProjectRootPath, "assets", "Scripts", "PlayerController.cs"),
            "public sealed class PlayerController { }");
    }

    public void Dispose() {
        if (Directory.Exists(ProjectRootPath)) {
            Directory.Delete(ProjectRootPath, true);
        }
    }

    [Fact]
    public void Compile_code_modules_reads_manifest_and_emits_module_records() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);

        PlatformBuildCodeModule[] modules = service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
            []),
            ["gameplay"],
            new Dictionary<string, string> {
                ["write-conversion-report"] = "true"
            },
            OutputRootPath);

        Assert.Single(modules);
        Assert.Equal("gameplay", modules[0].ModuleId);
        Assert.Equal("code/gameplay", modules[0].ArtifactId);
        Assert.Equal("windows-loose-files", modules[0].RuntimeSpecializationId);
        Assert.Single(toolRunner.Invocations);
        Assert.Contains("--platform", toolRunner.Invocations[0].Arguments);
        Assert.Contains("windows", toolRunner.Invocations[0].Arguments);
        Assert.Contains("--set", toolRunner.Invocations[0].Arguments);
        Assert.Contains("runtime-specialization=windows-loose-files", toolRunner.Invocations[0].Arguments);
        Assert.Contains("--endianness", toolRunner.Invocations[0].Arguments);
        Assert.Contains("little", toolRunner.Invocations[0].Arguments);
        int projectArgumentIndex = Array.IndexOf(toolRunner.Invocations[0].Arguments.ToArray(), "--project");
        string generatedProjectContents = File.ReadAllText(toolRunner.Invocations[0].Arguments[projectArgumentIndex + 1]);
        Assert.Contains("Reference Include=\"helengine.nativeownership\"", generatedProjectContents, StringComparison.Ordinal);
        Assert.Contains("Reference Include=\"helengine.physics\"", generatedProjectContents, StringComparison.Ordinal);
        Assert.Contains("Reference Include=\"helengine.managed\"", generatedProjectContents, StringComparison.Ordinal);
        Assert.Contains("Reference Include=\"helengine.vfx\"", generatedProjectContents, StringComparison.Ordinal);
        Assert.Contains(typeof(IScriptTypeResolver).Assembly.Location, generatedProjectContents, StringComparison.Ordinal);
        Assert.Contains("<Compile Remove=", generatedProjectContents, StringComparison.Ordinal);
        Assert.Contains("*.tests", generatedProjectContents, StringComparison.Ordinal);
    }

    /// <summary>
    /// Ensures every selected module project references the complete prepared dependency closure, including modules without source files.
    /// </summary>
    [Fact]
    public void Compile_code_modules_writes_dependency_project_references_for_full_closure() {
        RecordingCodegenToolRunner toolRunner = new() { DeleteOutputAfterRun = true };
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        string dependencyRootPath = Path.Combine(ProjectRootPath, "assets", "DemoDisc");
        string consumerRootPath = Path.Combine(ProjectRootPath, "assets", "TiltPlay");
        string emptyDependencyRootPath = Path.Combine(ProjectRootPath, "assets", "PhysicsShared");
        Directory.CreateDirectory(dependencyRootPath);
        Directory.CreateDirectory(consumerRootPath);
        Directory.CreateDirectory(emptyDependencyRootPath);
        File.WriteAllText(Path.Combine(dependencyRootPath, "DemoDiscGamepadInput.cs"), "namespace DemoDisc.menu { public static class DemoDiscGamepadInput { public static bool IsButtonDown(int value) => value != 0; } }");
        File.WriteAllText(Path.Combine(consumerRootPath, "DemoTiltStageComponent.cs"), "namespace DemoDisc.TiltPlay { public sealed class DemoTiltStageComponent { public bool Poll(int value) => DemoDisc.menu.DemoDiscGamepadInput.IsButtonDown(value); } }");

        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("DemoDisc", "assets/DemoDisc", [], ["always-loaded"]),
            new EditorCodeModuleManifestEntry("PhysicsShared", "assets/PhysicsShared", [], ["always-loaded"]),
            new EditorCodeModuleManifestEntry("TiltPlay", "assets/TiltPlay", ["DemoDisc", "PhysicsShared"], ["always-loaded"])
        ]);

        service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
                []),
            ["TiltPlay"],
            new Dictionary<string, string>(),
            OutputRootPath);

        string tiltPlayProjectPath = Path.Combine(Path.GetFullPath(OutputRootPath) + "-projects", "TiltPlay", "TiltPlay.csproj");
        string demoDiscProjectPath = Path.Combine(Path.GetFullPath(OutputRootPath) + "-projects", "DemoDisc", "DemoDisc.csproj");
        string physicsSharedProjectPath = Path.Combine(Path.GetFullPath(OutputRootPath) + "-projects", "PhysicsShared", "PhysicsShared.csproj");
        Assert.True(File.Exists(demoDiscProjectPath));
        Assert.True(File.Exists(physicsSharedProjectPath));
        string tiltPlayProject = File.ReadAllText(tiltPlayProjectPath);
        string[] dependencyProjectReferences = System.Xml.Linq.XDocument.Parse(tiltPlayProject)
            .Descendants("ProjectReference")
            .Select(element => (string)element.Attribute("Include") ?? string.Empty)
            .ToArray();
        string tiltPlayProjectDirectory = Path.GetDirectoryName(tiltPlayProjectPath) ?? string.Empty;
        Assert.Contains(
            dependencyProjectReferences,
            projectReference => string.Equals(
                Path.GetFullPath(Path.Combine(tiltPlayProjectDirectory, projectReference)),
                Path.GetFullPath(demoDiscProjectPath),
                StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            dependencyProjectReferences,
            projectReference => string.Equals(
                Path.GetFullPath(Path.Combine(tiltPlayProjectDirectory, projectReference)),
                Path.GetFullPath(physicsSharedProjectPath),
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, toolRunner.Invocations.Count);
    }

    [Fact]
    public void Compile_code_modules_respects_selected_module_ids() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"]),
            new EditorCodeModuleManifestEntry("ui", "assets/Scripts/Ui", ["gameplay"], ["scene-loaded"])
        ]);
        Directory.CreateDirectory(Path.Combine(ProjectRootPath, "assets", "Scripts", "Ui"));
        File.WriteAllText(Path.Combine(ProjectRootPath, "assets", "Scripts", "Ui", "Hud.cs"), "public sealed class Hud { }");

        PlatformBuildCodeModule[] modules = service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
                []),
            ["ui"],
            new Dictionary<string, string>(),
            OutputRootPath);

        Assert.Collection(
            modules,
            module => Assert.Equal("gameplay", module.ModuleId),
            module => Assert.Equal("ui", module.ModuleId));
        Assert.Equal(2, toolRunner.Invocations.Count);
        Assert.Equal(ProjectRootPath, toolRunner.Invocations[0].WorkingDirectory);
        Assert.Equal(ProjectRootPath, toolRunner.Invocations[1].WorkingDirectory);
    }

    [Fact]
    public void Compile_code_modules_runs_codegen_outside_module_output_directory() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);

        service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
            []),
            ["gameplay"],
            new Dictionary<string, string>(),
            OutputRootPath);

        Assert.Single(toolRunner.Invocations);
        Assert.Equal(ProjectRootPath, toolRunner.Invocations[0].WorkingDirectory);
        Assert.DoesNotContain(
            Path.Combine("Build", "code", "gameplay"),
            toolRunner.Invocations[0].WorkingDirectory,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Compile_code_modules_passes_desktop_gameplay_symbol_to_windows_authored_runtime_modules() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);

        service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
            []),
            ["gameplay"],
            new Dictionary<string, string>(),
            OutputRootPath);

        Assert.Single(toolRunner.Invocations);
        Assert.Contains(
            toolRunner.Invocations[0].Arguments,
            argument => string.Equals(argument, "additional-preprocessor-symbols=DESKTOP_PLATFORM", StringComparison.Ordinal));
        Assert.DoesNotContain(
            toolRunner.Invocations[0].Arguments,
            argument => argument.Contains("HELENGINE_EDITOR", StringComparison.Ordinal));
    }

    [Fact]
    public void Compile_code_modules_enables_project_defined_preprocessor_symbols_for_authored_runtime_modules() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);

        service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
            []),
            ["gameplay"],
            new Dictionary<string, string> {
                ["include-project-defined-preprocessor-symbols"] = "false",
                ["write-conversion-report"] = "true"
            },
            OutputRootPath);

        Assert.Single(toolRunner.Invocations);
        Assert.Contains("include-project-defined-preprocessor-symbols=true", toolRunner.Invocations[0].Arguments);
        Assert.DoesNotContain("include-project-defined-preprocessor-symbols=false", toolRunner.Invocations[0].Arguments);
    }

    [Fact]
    public void Compile_code_modules_forwards_helengine_feature_catalog_to_codegen() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);

        service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
            []),
            ["gameplay"],
            new Dictionary<string, string>(),
            OutputRootPath);

        Assert.Single(toolRunner.Invocations);
        Assert.Contains("--feature-catalog", toolRunner.Invocations[0].Arguments);
        Assert.Contains(
            toolRunner.Invocations[0].Arguments,
            argument => argument.EndsWith("helengine-feature-catalog.json", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Compile_code_modules_emits_generated_global_usings_for_runtime_scripts() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);

        service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
            []),
            ["gameplay"],
            new Dictionary<string, string>(),
            OutputRootPath);

        string projectRootPath = Path.Combine(Path.GetFullPath(OutputRootPath) + "-projects", "gameplay");
        string globalUsingsPath = Path.Combine(projectRootPath, "GlobalUsings.g.cs");
        string projectFilePath = Path.Combine(projectRootPath, "gameplay.csproj");

        Assert.True(File.Exists(globalUsingsPath));
        Assert.Contains("global using helengine;", File.ReadAllText(globalUsingsPath), StringComparison.Ordinal);
        Assert.Contains("<ImplicitUsings>enable</ImplicitUsings>", File.ReadAllText(projectFilePath), StringComparison.Ordinal);
        Assert.Contains(EscapePathForProjectInclude(globalUsingsPath), File.ReadAllText(projectFilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void Compile_code_modules_throws_when_dependency_module_is_missing() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("ui", "assets/Scripts/Ui", ["gameplay"], ["scene-loaded"])
        ]);
        Directory.CreateDirectory(Path.Combine(ProjectRootPath, "assets", "Scripts", "Ui"));
        File.WriteAllText(Path.Combine(ProjectRootPath, "assets", "Scripts", "Ui", "Hud.cs"), "public sealed class Hud { }");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
                []),
            ["ui"],
            new Dictionary<string, string>(),
            OutputRootPath));

        Assert.Contains("depends on missing module 'gameplay'", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(toolRunner.Invocations);
    }

    [Fact]
    public void Compile_code_modules_throws_when_inferred_root_module_id_is_unknown() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);
        Directory.CreateDirectory(Path.Combine(ProjectRootPath, "assets", "Scripts"));
        File.WriteAllText(Path.Combine(ProjectRootPath, "assets", "Scripts", "PlayerController.cs"), "public sealed class PlayerController { }");

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
                []),
            ["ui"],
            new Dictionary<string, string>(),
            OutputRootPath));

        Assert.Contains("Inferred runtime module id(s) ui were not found", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(toolRunner.Invocations);
    }

    [Fact]
    public void Compile_code_modules_excludes_editor_modules_from_runtime_build_outputs() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        Directory.CreateDirectory(Path.Combine(ProjectRootPath, "assets", "Scripts", "Tools"));
        File.WriteAllText(Path.Combine(ProjectRootPath, "assets", "Scripts", "Tools", "MenuCommand.cs"), "public sealed class MenuCommand { }");
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"], EditorCodeModuleKind.Runtime),
            new EditorCodeModuleManifestEntry("menu.tools", "assets/Scripts/Tools", ["gameplay"], ["always-loaded"], EditorCodeModuleKind.Editor)
        ]);

        PlatformBuildCodeModule[] modules = service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
            []),
            ["gameplay"],
            new Dictionary<string, string>(),
            OutputRootPath);

        Assert.Single(modules);
        Assert.Equal("gameplay", modules[0].ModuleId);
        Assert.DoesNotContain(modules, module => string.Equals(module.ModuleId, "menu.tools", StringComparison.OrdinalIgnoreCase));
        Assert.Single(toolRunner.Invocations);
    }

    [Fact]
    public void EditorPlatformCodeCookService_does_not_define_generated_native_module_normalizer() {
        MethodInfo normalizer = typeof(EditorPlatformCodeCookService).GetMethod(
            "NormalizeGeneratedNativeModuleSources",
            BindingFlags.Static | BindingFlags.NonPublic);

        Assert.Null(normalizer);
    }

    [Fact]
    public void Compile_code_modules_with_no_inferred_runtime_roots_returns_no_modules() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);

        PlatformBuildCodeModule[] modules = service.CompileModules(
            manifestDocument,
            "windows",
            "windows-loose-files",
            "/tmp/fake-codegen.exe",
            new PlatformCodegenProfileDefinition(
                "windows-cpp",
                "Windows C++",
                "Default Windows C++ codegen profile.",
                PlatformCodegenLanguage.Cpp,
                PlatformSerializationEndianness.LittleEndian,
                []),
            [],
            new Dictionary<string, string>(),
            OutputRootPath);

        Assert.Empty(modules);
        Assert.Empty(toolRunner.Invocations);
    }

    [Fact]
    public void ResolveModulesToCompile_with_engine_owned_inferred_root_ignores_engine_module_id() {
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"], EditorCodeModuleKind.Runtime)
        ]);

        EditorCodeModuleManifestEntry[] modules = EditorPlatformCodeCookService.ResolveModulesToCompile(
            manifestDocument,
            ["gameplay", "helengine.core"]);

        Assert.Single(modules);
        Assert.Equal("gameplay", modules[0].ModuleId);
    }

    /// <summary>Requires native module conversion to retain mandatory platform symbols and explicit user symbols without changing the managed project defines.</summary>
    [Fact]
    public void Compile_code_modules_preserves_runtime_contract_symbols_only_for_native_conversion() {
        RecordingCodegenToolRunner toolRunner = new();
        EditorPlatformCodeCookService service = new(ProjectRootPath, toolRunner);
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("gameplay", "assets/Scripts", [], ["always-loaded"])
        ]);

        service.CompileModules(
            manifestDocument,
            "ps1",
            "ps1-embedded-archive",
            "/fake/codegen.exe",
            new PlatformCodegenProfileDefinition("default", "PS1", "Fatal native conversion.", PlatformCodegenLanguage.Cpp, PlatformSerializationEndianness.LittleEndian, []),
            ["gameplay"],
            new Dictionary<string, string> {
                ["codegen-use-exceptions"] = "false",
                ["additional-preprocessor-symbols"] = "AUTHORED_EXTRA;HELENGINE_CODEGEN_FATAL_ONLY"
            },
            OutputRootPath,
            "release",
            ["HELENGINE_CODEGEN_FATAL_ONLY"]);

        IReadOnlyList<string> arguments = Assert.Single(toolRunner.Invocations).Arguments;
        string symbolSetting = Assert.Single(arguments.Where(argument => argument.StartsWith("additional-preprocessor-symbols=", StringComparison.Ordinal)));
        Assert.Equal("additional-preprocessor-symbols=HELENGINE_ENV_RELEASE,HELENGINE_CODEGEN_FATAL_ONLY,AUTHORED_EXTRA", symbolSetting);
        Assert.Contains("codegen-use-exceptions=false", arguments);
        int projectIndex = Array.IndexOf(arguments.ToArray(), "--project");
        string managedProject = File.ReadAllText(arguments[projectIndex + 1]);
        Assert.Contains("<DefineConstants>HELENGINE_ENV_RELEASE</DefineConstants>", managedProject, StringComparison.Ordinal);
        Assert.DoesNotContain("HELENGINE_CODEGEN_FATAL_ONLY", managedProject, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveModulesToCompile_with_editor_only_inferred_root_throws_invalid_operation_exception() {
        EditorCodeModuleManifestDocument manifestDocument = new([
            new EditorCodeModuleManifestEntry("tools", "assets/Scripts/Tools", [], ["always-loaded"], EditorCodeModuleKind.Editor)
        ]);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            EditorPlatformCodeCookService.ResolveModulesToCompile(manifestDocument, ["tools"]));

        Assert.Contains("runtime", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    sealed class RecordingCodegenToolRunner : IEditorCodegenToolRunner {
        public List<(string ToolPath, IReadOnlyList<string> Arguments, string WorkingDirectory)> Invocations { get; } = [];

        /// <summary>
        /// Deletes the simulated converter output after each invocation to model converter cleanup.
        /// </summary>
        public bool DeleteOutputAfterRun { get; set; }

        public string GeneratedRelativePath { get; set; } = "module.generated.cpp";

        public string GeneratedContents { get; set; } = "// generated";

        public void Run(string toolPath, IReadOnlyList<string> arguments, string workingDirectory) {
            Invocations.Add((toolPath, [.. arguments], workingDirectory));
            string outputPath = ResolveOutputPath(arguments);
            Directory.CreateDirectory(outputPath);
            File.WriteAllText(Path.Combine(outputPath, GeneratedRelativePath), GeneratedContents);
            if (DeleteOutputAfterRun) {
                string fullWorkingDirectory = Path.GetFullPath(workingDirectory);
                string fullOutputPath = Path.GetFullPath(outputPath);
                string relativeOutputPath = Path.GetRelativePath(fullWorkingDirectory, fullOutputPath);
                if (Path.IsPathRooted(relativeOutputPath)
                    || string.Equals(relativeOutputPath, "..", StringComparison.Ordinal)
                    || relativeOutputPath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) {
                    throw new InvalidOperationException("Refusing to delete simulated converter output outside the test workspace.");
                }
                Directory.Delete(fullOutputPath, true);
            }
        }

        static string ResolveOutputPath(IReadOnlyList<string> arguments) {
            for (int index = 0; index < arguments.Count - 1; index++) {
                if (string.Equals(arguments[index], "--output", StringComparison.OrdinalIgnoreCase)) {
                    return arguments[index + 1];
                }
            }

            throw new InvalidOperationException("Expected generated module codegen invocation to supply `--output`.");
        }
    }

    static string EscapePathForProjectInclude(string path) {
        return path.Replace("&", "&amp;", StringComparison.Ordinal);
    }
}
