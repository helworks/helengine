using System.Text.Json;

namespace helengine.editor.tests.managers.project;

/// <summary>Verifies ordinary authored module composition keeps one canonical runtime and forwards the combined feature contract.</summary>
public sealed class EditorSharedRuntimeCompositionTests {
    /// <summary>Reuses the approved Mac task slot; other hosts keep fixtures beside their existing managed test artifacts.</summary>
    static readonly string FixtureRoot = OperatingSystem.IsMacOS()
        ? "/tmp/helengine/gevo/macos/tests/shared-runtime-composition"
        : Path.Combine(AppContext.BaseDirectory, "tests", "shared-runtime-composition");

    /// <summary>Transitive authored files share the core runtime files and cannot overwrite the canonical ABI or feature configuration.</summary>
    [Fact]
    public void StageModuleDependencies_PreservesCanonicalRuntimeAndConfiguration() {
        string root = Path.Combine(FixtureRoot, "staging");
        if (Directory.Exists(root)) { Directory.Delete(root, true); }
        string core = Path.Combine(root, "core");
        string module = Path.Combine(root, "module");
        Directory.CreateDirectory(Path.Combine(core, "runtime"));
        Directory.CreateDirectory(Path.Combine(module, "runtime"));
        string canonicalConfig = "#pragma once\n#define HE_CPP_REAL_STORAGE_BITS 32\n#include \"runtime/feature_config.hpp\"\n";
        string canonicalFeatures = "#pragma once\n#define HE_CPP_FEATURE_TEXT2D 1\n";
        string sharedRuntime = "#pragma once\nstruct SharedRuntime { int Value; };\n";
        File.WriteAllText(Path.Combine(core, "helcpp_config.hpp"), canonicalConfig);
        File.WriteAllText(Path.Combine(core, "runtime", "feature_config.hpp"), canonicalFeatures);
        File.WriteAllText(Path.Combine(core, "runtime", "support.hpp"), sharedRuntime);
        File.WriteAllText(Path.Combine(module, "helcpp_config.hpp"), "#error module config must remain unselected");
        File.WriteAllText(Path.Combine(module, "runtime", "feature_config.hpp"), "#error module feature decisions are not canonical");
        File.WriteAllText(Path.Combine(module, "runtime", "support.hpp"), sharedRuntime);
        File.WriteAllText(Path.Combine(module, "Gameplay.hpp"), "#include \"helcpp_config.hpp\"\n#include \"runtime/feature_config.hpp\"\n#include \"runtime/support.hpp\"\n#include \"Helper.hpp\"\n");
        File.WriteAllText(Path.Combine(module, "Gameplay.cpp"), "#include \"Gameplay.hpp\"\n");
        File.WriteAllText(Path.Combine(module, "Helper.hpp"), "#pragma once\nstruct Helper {};\n");

        EditorPlatformBuildGraphRunner.CopyGeneratedModuleDependencySourcesIntoGeneratedCore(module, core, "Gameplay");

        Assert.Equal(canonicalConfig, File.ReadAllText(Path.Combine(core, "helcpp_config.hpp")));
        Assert.Equal(canonicalFeatures, File.ReadAllText(Path.Combine(core, "runtime", "feature_config.hpp")));
        Assert.Equal(sharedRuntime, File.ReadAllText(Path.Combine(core, "runtime", "support.hpp")));
        Assert.True(File.Exists(Path.Combine(core, "Gameplay.hpp")));
        Assert.True(File.Exists(Path.Combine(core, "Gameplay.cpp")));
        Assert.True(File.Exists(Path.Combine(core, "Helper.hpp")));
        Assert.Equal("#error module config must remain unselected", File.ReadAllText(Path.Combine(module, "helcpp_config.hpp")));
    }

    /// <summary>Static module requirements are merged and delivered to the selected producer without needing a dynamic scene-module option.</summary>
    [Fact]
    public void ComposeStaticModuleFeatures_ForwardsTheMergedRequirementsToTheSelectedProducer() {
        string root = Path.Combine(FixtureRoot, "features");
        if (Directory.Exists(root)) { Directory.Delete(root, true); }
        string core = Path.Combine(root, "core");
        string module = Path.Combine(root, "module");
        Directory.CreateDirectory(core);
        Directory.CreateDirectory(module);
        File.WriteAllText(Path.Combine(core, "cpp-conversion-report.json"), """
            { "buildFeatures": { "decisions": [
                { "feature": "shaders", "enabled": false, "origin": "NotIncluded" },
                { "feature": "text2d", "enabled": false, "origin": "NotIncluded" }
            ] } }
            """);
        File.WriteAllText(Path.Combine(module, "cpp-conversion-report.json"), """
            { "buildFeatures": { "decisions": [
                { "feature": "shaders", "enabled": true, "origin": "AutoDetected" },
                { "feature": "text2d", "enabled": true, "origin": "AutoDetected" }
            ] } }
            """);
        EditorGeneratedCoreRegenerationService.MergeGeneratedConversionReport(module, core);
        FeatureManifestRecordingRunner runner = new();
        EditorPlatformCodeCookService service = new(root, runner);

        service.WriteCombinedFeatureManifest("selected-codegen", core);

        Assert.Equal(1, runner.InvocationCount);
        Assert.Equal("selected-codegen", runner.ToolPath);
        using JsonDocument report = JsonDocument.Parse(runner.ReportContents);
        Assert.All(report.RootElement.GetProperty("buildFeatures").GetProperty("decisions").EnumerateArray(),
            decision => Assert.True(decision.GetProperty("enabled").GetBoolean()));
    }
}
