namespace helengine.editor.tests.managers.project;

/// <summary>Verifies the real generated-core child process evaluates native-runtime project selection even when its caller requests tooling sources.</summary>
public sealed class EditorNativeRuntimeProjectSelectionTests {
    /// <summary>Contains the minimal MSBuild fixture in an explicit reusable test output for the host platform.</summary>
    static readonly string FixtureRoot = OperatingSystem.IsWindows() ? @"C:\temp\helengine\native-project-selection"
        : OperatingSystem.IsMacOS() ? "/private/tmp/helengine/gevo/macos/tests/native-project-selection"
        : "/tmp/helengine/gevo/macos/tests/native-project-selection";

    /// <summary>Runs the real process launcher and MSBuild evaluation instead of asserting implementation text or a fake environment dictionary.</summary>
    [Theory]
    [InlineData("false")]
    [InlineData("inherited-tooling-selection")]
    public void Codegen_process_requires_native_runtime_project_selection(string inherited) {
        Directory.CreateDirectory(FixtureRoot);
        string project = Path.Combine(FixtureRoot, "native-selection.proj");
        File.WriteAllText(project, "<Project><Target Name=\"Check\"><Error Condition=\"'$(HelEngineNativeRuntime)' != 'true'\" Text=\"Native runtime project selection was not required by the generator launcher.\" /></Target></Project>");
        string previous = Environment.GetEnvironmentVariable("HelEngineNativeRuntime");
        try {
            Environment.SetEnvironmentVariable("HelEngineNativeRuntime", inherited);
            System.Reflection.MethodInfo run = typeof(helengine.editor.EditorGeneratedCoreRegenerationService).GetMethod(
                "RunProcess", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The native codegen process launcher is missing.");
            run.Invoke(null, new object[] {
                "dotnet", new[] { "msbuild", project, "-target:Check", "-nologo", "-verbosity:quiet" },
                FixtureRoot, project, Path.Combine(FixtureRoot, "native-selection.log"), CancellationToken.None
            });
        } finally {
            Environment.SetEnvironmentVariable("HelEngineNativeRuntime", previous);
            File.Delete(project);
        }
    }

    /// <summary>Replaces an actual tooling restore graph before native conversion, so Roslyn cannot import stale authoring-only project dependencies.</summary>
    [Fact]
    public void Native_restore_replaces_the_existing_tooling_reference_cache() {
        Directory.CreateDirectory(FixtureRoot);
        string tooling = Path.Combine(FixtureRoot, "tooling");
        Directory.CreateDirectory(tooling);
        string project = Path.Combine(FixtureRoot, "runtime-profile.csproj");
        File.WriteAllText(Path.Combine(tooling, "tooling.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup></Project>");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net9.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><ProjectReference Include=\"tooling/tooling.csproj\" Condition=\"'$(HelEngineNativeRuntime)' != 'true'\" /></ItemGroup></Project>");
        RunToolingRestore(project);
        string assets = Path.Combine(FixtureRoot, "obj", "project.assets.json");
        Assert.Contains("tooling.csproj", File.ReadAllText(assets), StringComparison.Ordinal);
        System.Reflection.MethodInfo restore = typeof(helengine.editor.EditorGeneratedCoreRegenerationService).GetMethod(
            "RestoreRuntimeProject", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Native conversion must refresh its runtime-only project restore graph.");
        restore.Invoke(null, new object[] { project, Path.Combine(FixtureRoot, "runtime-restore.log"), CancellationToken.None });
        Assert.DoesNotContain("tooling.csproj", File.ReadAllText(assets), StringComparison.Ordinal);
    }

    /// <summary>Creates a real stale tooling restore graph without changing the parent process environment or using a fabricated assets file.</summary>
    /// <param name="project">Explicit reusable fixture project whose conditional authoring dependency should initially be restored.</param>
    static void RunToolingRestore(string project) {
        System.Diagnostics.ProcessStartInfo start = new("dotnet") {
            WorkingDirectory = FixtureRoot, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add("restore"); start.ArgumentList.Add(project); start.ArgumentList.Add("--force-evaluate");
        start.ArgumentList.Add("-p:HelEngineNativeRuntime=false");
        start.ArgumentList.Add("--verbosity"); start.ArgumentList.Add("quiet");
        start.Environment["HelEngineNativeRuntime"] = "false";
        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("The SDK did not start the fixture restore process.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output.GetAwaiter().GetResult() + errors.GetAwaiter().GetResult());
    }
}
