using helengine.baseplatform.Builders;
using helengine.baseplatform.Definitions;
using helengine.baseplatform.Manifest;
using helengine.baseplatform.Profiles;
using helengine.baseplatform.Requests;
using helengine.directx11;
using helengine.editor.tests.testing;
using helengine.platforms;
using System.Reflection;

namespace helengine.editor.tests.managers.project;

/// <summary>
/// Verifies the platform build executor delegates execution to the shared build-graph runner.
/// </summary>
[Collection(EditorBuildCacheEnvironmentCollection.Name)]
public class EditorPlatformBuildGraphRunnerTests : IDisposable {
    /// <summary>
    /// Original stable cache root inherited by the test process.
    /// </summary>
    readonly string OriginalCacheRoot = Environment.GetEnvironmentVariable("HELENGINE_BUILD_CACHE_ROOT");

    /// <summary>
    /// Original stable build configuration inherited by the test process.
    /// </summary>
    readonly string OriginalConfiguration = Environment.GetEnvironmentVariable("HELENGINE_BUILD_CONFIGURATION");

    /// <summary>
    /// Original stable build profile inherited by the test process.
    /// </summary>
    readonly string OriginalProfile = Environment.GetEnvironmentVariable("HELENGINE_BUILD_PROFILE");

    /// <summary>
    /// Original deprecated workspace root inherited by the test process.
    /// </summary>
    readonly string OriginalWorkspaceRoot = Environment.GetEnvironmentVariable("HELENGINE_BUILD_WORKSPACE_ROOT");

    /// <summary>
    /// Configures the shared built-in shader backend registry used by build-path tests that package generated standard materials.
    /// </summary>
    public EditorPlatformBuildGraphRunnerTests() {
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_CACHE_ROOT", null);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_CONFIGURATION", null);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_PROFILE", null);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_WORKSPACE_ROOT", null);
        ShaderBackendRegistry shaderBackendRegistry = new ShaderBackendRegistry();
        shaderBackendRegistry.Register(new DirectX11ShaderBackend());
    }

    /// <summary>
    /// Restores every process environment variable changed by build-graph runner tests.
    /// </summary>
    public void Dispose() {
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_CACHE_ROOT", OriginalCacheRoot);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_CONFIGURATION", OriginalConfiguration);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_PROFILE", OriginalProfile);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_WORKSPACE_ROOT", OriginalWorkspaceRoot);
    }

    /// <summary>
    /// Ensures stable graph reset removes resettable state without deleting persistent native builder state.
    /// </summary>
    [Fact]
    public void ResetExecutionDirectories_WhenNativeRootIsExternal_PreservesNativeState() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-stable-reset-tests", Guid.NewGuid().ToString("N"));
        string executionRootPath = Path.Combine(rootPath, "build-graph");
        string generatedCoreRootPath = Path.Combine(rootPath, "generated-core");
        string nativeRootPath = Path.Combine(rootPath, "native");
        ConstructorInfo workspaceConstructor = typeof(EditorPlatformBuildGraphWorkspace).GetConstructor([
            typeof(string),
            typeof(string),
            typeof(string)
        ]);
        Assert.NotNull(workspaceConstructor);
        EditorPlatformBuildGraphWorkspace workspace = (EditorPlatformBuildGraphWorkspace)workspaceConstructor.Invoke([
            executionRootPath,
            generatedCoreRootPath,
            nativeRootPath
        ]);
        MethodInfo resetMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
            "ResetExecutionDirectories",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(resetMethod);

        try {
            Directory.CreateDirectory(workspace.ExecutionRootPath);
            Directory.CreateDirectory(workspace.GeneratedCoreRootPath);
            Directory.CreateDirectory(workspace.BuilderWorkingRootPath);
            string graphSentinelPath = Path.Combine(workspace.ExecutionRootPath, "stale-graph.txt");
            string generatedCoreSentinelPath = Path.Combine(workspace.GeneratedCoreRootPath, "stale-core.txt");
            string nativeSentinelPath = Path.Combine(workspace.BuilderWorkingRootPath, "native-cache.txt");
            File.WriteAllText(graphSentinelPath, "stale");
            File.WriteAllText(generatedCoreSentinelPath, "stale");
            File.WriteAllText(nativeSentinelPath, "persistent");

            resetMethod.Invoke(null, [
                workspace.ExecutionRootPath,
                workspace.GeneratedCoreRootPath,
                workspace.CookRootPath,
                workspace.PackageRootPath,
                workspace.BuilderWorkingRootPath
            ]);

            Assert.False(File.Exists(graphSentinelPath));
            Assert.False(File.Exists(generatedCoreSentinelPath));
            Assert.True(File.Exists(nativeSentinelPath));
            Assert.True(Directory.Exists(workspace.ExecutionRootPath));
            Assert.True(Directory.Exists(workspace.GeneratedCoreRootPath));
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    [Fact]
    public void Execute_DelegatesToInjectedBuildGraphRunner() {
        FakeEditorPlatformBuildGraphRunner runner = new();
        EditorPlatformBuildExecutor executor = new(
            projectRootPath: Path.GetTempPath(),
            requiredEngineVersion: "1.0.0",
            projectId: "project",
            projectVersion: "1.0.0",
            importers: Array.Empty<IAssetImporterRegistration>(),
            platformDescriptor: new AvailablePlatformDescriptor(
                "windows",
                "Windows",
                "builder.dll",
                string.Empty,
                true,
                "generated-core"),
            defaultFontAsset: null,
            buildGraphRunner: runner,
            scriptTypeResolver: null,
            builtInShaderAssetLibrary: TestGeneratedAssetGraph.CreateShaderLibrary());

        EditorBuildExecutionResult result = executor.Execute(new EditorBuildQueueItemDocument {
            QueueItemId = "queue-item",
            PlatformId = "windows",
            OutputDirectoryPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N")),
            SelectedSceneIds = ["Scenes/Main.helen"]
        });

        Assert.True(result.Succeeded);
        Assert.Equal("queue-item", runner.ExecutedQueueItemId);
    }

    /// <summary>
    /// Verifies the build request uses the per-execution generated core root and resolved storage profile instead of descriptor defaults.
    /// </summary>
    /// <param name="scope">Exercises both normal full and AssetsOnly request construction.</param>
    [Theory]
    [InlineData(PlatformBuildExecutionScope.Full)]
    [InlineData(PlatformBuildExecutionScope.AssetsOnly)]
    public void BuildRequest_uses_workspace_generated_core_root_and_resolved_storage_profile(PlatformBuildExecutionScope scope) {
        string rootPath = OperatingSystem.IsMacOS() ? "/tmp/helengine/gevo/macos/tests/graph-request-staging"
            : Path.Combine(AppContext.BaseDirectory, "tests", "graph-request-staging");
        if (Directory.Exists(rootPath)) Directory.Delete(rootPath, true);
        string stagingRootPath = Path.Combine(rootPath, "package");
        string builderWorkingRootPath = Path.Combine(rootPath, "builder");
        string outputRootPath = Path.Combine(rootPath, "output");
        string generatedCoreRootPath = Path.Combine(rootPath, "generated-core");
        Directory.CreateDirectory(stagingRootPath);
        Directory.CreateDirectory(builderWorkingRootPath);
        Directory.CreateDirectory(outputRootPath);
        Directory.CreateDirectory(generatedCoreRootPath);
        Directory.CreateDirectory(Path.Combine(stagingRootPath, "cooked"));
        Directory.CreateDirectory(Path.Combine(stagingRootPath, "effects", "clock"));
        Directory.CreateDirectory(Path.Combine(stagingRootPath, "code"));
        File.WriteAllText(Path.Combine(stagingRootPath, "cooked", "dummy.txt"), "payload");
        File.WriteAllText(Path.Combine(stagingRootPath, "effects", "clock", "clock-composite-4x.heffect"), "cooked-effect");
        File.WriteAllText(Path.Combine(stagingRootPath, "code", "generated.cpp"), "not-a-runtime-payload");

        try {
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "ps2",
                    "PlayStation 2",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            EditorBuildQueueItemDocument queueItem = new() {
                QueueItemId = "queue-item",
                PlatformId = "ps2",
                OutputDirectoryPath = outputRootPath,
                SelectedSceneIds = ["Scenes/Main.helen"],
                SelectedBuildOptionValues = new Dictionary<string, string>(),
                SelectedGraphicsOptionValues = new Dictionary<string, string>(),
                SelectedCodegenOptionValues = new Dictionary<string, string>()
            };

            PlatformBuildManifest cookedManifest = new(
                1,
                "project",
                "1.0.0",
                "1.0.0",
                "ps2",
                "2026.05.12",
                "Scenes/Main.helen",
                [
                    new PlatformBuildScene(
                        "Scenes/Main.helen",
                        "Main",
                        "cooked/scenes/Main.hasset",
                        [],
                        [])
                ],
                Array.Empty<PlatformBuildAsset>(),
                [new PlatformBuildArtifact("effects/clock/clock-composite-4x.heffect", "effect:clock", "hash", "effect", "shared")],
                Array.Empty<PlatformBuildCodeModule>(),
                Array.Empty<PlatformArtifactPlacement>(),
                new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
                Array.Empty<PlatformCookWorkItem>(),
                PlatformBuildRuntimeFeatureManifest.Empty);

            MethodInfo buildRequestMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "BuildScopedRequest",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(buildRequestMethod);

            PlatformBuildRequest request = (PlatformBuildRequest)buildRequestMethod.Invoke(
                runner,
                [
                    queueItem,
                    cookedManifest,
                    stagingRootPath,
                    builderWorkingRootPath,
                    "ps2-default",
                    "gs-kit",
                    "default",
                    queueItem.SelectedCodegenOptionValues,
                    "ps2-install-tree",
                    generatedCoreRootPath,
                    "disc-layout",
                    Path.Combine(rootPath, "native-object-cache"),
                    scope,
                    new helengine.baseplatform.Builders.PlatformCookContext(queueItem.PlatformId)
                ]);

            Assert.Equal(generatedCoreRootPath, request.GeneratedCoreCppRootPath);
            Assert.Equal("disc-layout", request.SelectedStorageProfileId);
            Assert.Equal(scope, request.ExecutionScope);
            Assert.Single(request.Manifest.CookedArtifacts);
            Assert.Contains(request.Manifest.Scenes[0].PayloadReferences, reference => reference.SourceIdentity == "effects/clock/clock-composite-4x.heffect");
            Assert.DoesNotContain(request.Manifest.Scenes[0].PayloadReferences, reference => reference.SourceIdentity.StartsWith("code/", StringComparison.Ordinal));
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the shared build request advertises the Windows audio family instead of the legacy placeholder value.
    /// </summary>
    [Fact]
    public void BuildRequest_when_windows_platform_is_selected_uses_pcm_streamed_audio_family() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string stagingRootPath = Path.Combine(rootPath, "cooked");
        string builderWorkingRootPath = Path.Combine(rootPath, "builder");
        string outputRootPath = Path.Combine(rootPath, "output");
        string generatedCoreRootPath = Path.Combine(rootPath, "generated-core");
        Directory.CreateDirectory(stagingRootPath);
        Directory.CreateDirectory(builderWorkingRootPath);
        Directory.CreateDirectory(outputRootPath);
        Directory.CreateDirectory(generatedCoreRootPath);
        File.WriteAllText(Path.Combine(stagingRootPath, "dummy.txt"), "payload");

        try {
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            EditorBuildQueueItemDocument queueItem = new() {
                QueueItemId = "queue-item",
                PlatformId = "windows",
                OutputDirectoryPath = outputRootPath,
                SelectedSceneIds = ["Scenes/Main.helen"],
                SelectedBuildOptionValues = new Dictionary<string, string>(),
                SelectedGraphicsOptionValues = new Dictionary<string, string>(),
                SelectedCodegenOptionValues = new Dictionary<string, string>()
            };

            PlatformBuildManifest cookedManifest = new(
                1,
                "project",
                "1.0.0",
                "1.0.0",
                "windows",
                "2026.05.12",
                "Scenes/Main.helen",
                [
                    new PlatformBuildScene(
                        "Scenes/Main.helen",
                        "Main",
                        "cooked/scenes/Main.hasset",
                        [],
                        [])
                ],
                Array.Empty<PlatformBuildAsset>(),
                Array.Empty<PlatformBuildArtifact>(),
                Array.Empty<PlatformBuildCodeModule>(),
                Array.Empty<PlatformArtifactPlacement>(),
                new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
                Array.Empty<PlatformCookWorkItem>(),
                PlatformBuildRuntimeFeatureManifest.Empty);

            MethodInfo buildRequestMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "BuildRequest",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(buildRequestMethod);

            PlatformBuildRequest request = (PlatformBuildRequest)buildRequestMethod.Invoke(
                runner,
                [
                    queueItem,
                    cookedManifest,
                    stagingRootPath,
                    builderWorkingRootPath,
                    "debug",
                    "directx11",
                    "default",
                    queueItem.SelectedCodegenOptionValues,
                    "windows-install-tree",
                    generatedCoreRootPath,
                    "loose",
                    Path.Combine(rootPath, "native-object-cache"),
                    new helengine.baseplatform.Builders.PlatformCookContext(queueItem.PlatformId)
                ]);

            PlatformCookProfile cookProfile = Assert.Single(request.CookProfiles);
            Assert.Equal("pcm-streamed", cookProfile.Capabilities.AudioEncodingFamily);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the shared build request advertises the Wii U streamed PCM family so native playback receives the cooked layout it expects.
    /// </summary>
    [Fact]
    public void BuildRequest_when_wiiu_platform_is_selected_uses_pcm_streamed_audio_family() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string stagingRootPath = Path.Combine(rootPath, "cooked");
        string builderWorkingRootPath = Path.Combine(rootPath, "builder");
        string outputRootPath = Path.Combine(rootPath, "output");
        string generatedCoreRootPath = Path.Combine(rootPath, "generated-core");
        Directory.CreateDirectory(stagingRootPath);
        Directory.CreateDirectory(builderWorkingRootPath);
        Directory.CreateDirectory(outputRootPath);
        Directory.CreateDirectory(generatedCoreRootPath);
        File.WriteAllText(Path.Combine(stagingRootPath, "dummy.txt"), "payload");

        try {
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "wiiu",
                    "Nintendo Wii U",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            EditorBuildQueueItemDocument queueItem = new() {
                QueueItemId = "queue-item",
                PlatformId = "wiiu",
                OutputDirectoryPath = outputRootPath,
                SelectedSceneIds = ["Scenes/Main.helen"],
                SelectedBuildOptionValues = new Dictionary<string, string>(),
                SelectedGraphicsOptionValues = new Dictionary<string, string>(),
                SelectedCodegenOptionValues = new Dictionary<string, string>()
            };

            PlatformBuildManifest cookedManifest = new(
                1,
                "project",
                "1.0.0",
                "1.0.0",
                "wiiu",
                "2026.05.12",
                "Scenes/Main.helen",
                [
                    new PlatformBuildScene(
                        "Scenes/Main.helen",
                        "Main",
                        "cooked/scenes/Main.hasset",
                        [],
                        [])
                ],
                Array.Empty<PlatformBuildAsset>(),
                Array.Empty<PlatformBuildArtifact>(),
                Array.Empty<PlatformBuildCodeModule>(),
                Array.Empty<PlatformArtifactPlacement>(),
                new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
                Array.Empty<PlatformCookWorkItem>(),
                PlatformBuildRuntimeFeatureManifest.Empty);

            MethodInfo buildRequestMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "BuildRequest",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(buildRequestMethod);

            PlatformBuildRequest request = (PlatformBuildRequest)buildRequestMethod.Invoke(
                runner,
                [
                    queueItem,
                    cookedManifest,
                    stagingRootPath,
                    builderWorkingRootPath,
                    "debug",
                    "directx11",
                    "default",
                    queueItem.SelectedCodegenOptionValues,
                    "wiiu-install-tree",
                    generatedCoreRootPath,
                    "loose",
                    Path.Combine(rootPath, "native-object-cache"),
                    new helengine.baseplatform.Builders.PlatformCookContext(queueItem.PlatformId)
                ]);

            PlatformCookProfile cookProfile = Assert.Single(request.CookProfiles);
            Assert.Equal("pcm-streamed", cookProfile.Capabilities.AudioEncodingFamily);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the shared build request advertises the Switch streamed PCM family so native playback receives the cooked layout it expects.
    /// </summary>
    [Fact]
    public void BuildRequest_when_switch_platform_is_selected_uses_pcm_streamed_audio_family() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string stagingRootPath = Path.Combine(rootPath, "cooked");
        string builderWorkingRootPath = Path.Combine(rootPath, "builder");
        string outputRootPath = Path.Combine(rootPath, "output");
        string generatedCoreRootPath = Path.Combine(rootPath, "generated-core");
        Directory.CreateDirectory(stagingRootPath);
        Directory.CreateDirectory(builderWorkingRootPath);
        Directory.CreateDirectory(outputRootPath);
        Directory.CreateDirectory(generatedCoreRootPath);
        File.WriteAllText(Path.Combine(stagingRootPath, "dummy.txt"), "payload");

        try {
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "switch",
                    "Nintendo Switch",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            EditorBuildQueueItemDocument queueItem = new() {
                QueueItemId = "queue-item",
                PlatformId = "switch",
                OutputDirectoryPath = outputRootPath,
                SelectedSceneIds = ["Scenes/Main.helen"],
                SelectedBuildOptionValues = new Dictionary<string, string>(),
                SelectedGraphicsOptionValues = new Dictionary<string, string>(),
                SelectedCodegenOptionValues = new Dictionary<string, string>()
            };

            PlatformBuildManifest cookedManifest = new(
                1,
                "project",
                "1.0.0",
                "1.0.0",
                "switch",
                "2026.05.12",
                "Scenes/Main.helen",
                [
                    new PlatformBuildScene(
                        "Scenes/Main.helen",
                        "Main",
                        "cooked/scenes/Main.hasset",
                        [],
                        [])
                ],
                Array.Empty<PlatformBuildAsset>(),
                Array.Empty<PlatformBuildArtifact>(),
                Array.Empty<PlatformBuildCodeModule>(),
                Array.Empty<PlatformArtifactPlacement>(),
                new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
                Array.Empty<PlatformCookWorkItem>(),
                PlatformBuildRuntimeFeatureManifest.Empty);

            MethodInfo buildRequestMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "BuildRequest",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(buildRequestMethod);

            PlatformBuildRequest request = (PlatformBuildRequest)buildRequestMethod.Invoke(
                runner,
                [
                    queueItem,
                    cookedManifest,
                    stagingRootPath,
                    builderWorkingRootPath,
                    "debug",
                    "switch-default",
                    "default",
                    queueItem.SelectedCodegenOptionValues,
                    "switch-install-tree",
                    generatedCoreRootPath,
                    "loose",
                    Path.Combine(rootPath, "native-object-cache"),
                    new helengine.baseplatform.Builders.PlatformCookContext(queueItem.PlatformId)
                ]);

            PlatformCookProfile cookProfile = Assert.Single(request.CookProfiles);
            Assert.Equal("pcm-streamed", cookProfile.Capabilities.AudioEncodingFamily);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the shared build request advertises the DS buffered ADPCM family so constrained native playback receives the cooked layout it expects.
    /// </summary>
    [Fact]
    public void BuildRequest_when_ds_platform_is_selected_uses_adpcm_buffered_audio_family() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string stagingRootPath = Path.Combine(rootPath, "cooked");
        string builderWorkingRootPath = Path.Combine(rootPath, "builder");
        string outputRootPath = Path.Combine(rootPath, "output");
        string generatedCoreRootPath = Path.Combine(rootPath, "generated-core");
        Directory.CreateDirectory(stagingRootPath);
        Directory.CreateDirectory(builderWorkingRootPath);
        Directory.CreateDirectory(outputRootPath);
        Directory.CreateDirectory(generatedCoreRootPath);
        File.WriteAllText(Path.Combine(stagingRootPath, "dummy.txt"), "payload");

        try {
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "ds",
                    "Nintendo DS",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            EditorBuildQueueItemDocument queueItem = new() {
                QueueItemId = "queue-item",
                PlatformId = "ds",
                OutputDirectoryPath = outputRootPath,
                SelectedSceneIds = ["Scenes/Main.helen"],
                SelectedBuildOptionValues = new Dictionary<string, string>(),
                SelectedGraphicsOptionValues = new Dictionary<string, string>(),
                SelectedCodegenOptionValues = new Dictionary<string, string>()
            };

            PlatformBuildManifest cookedManifest = new(
                1,
                "project",
                "1.0.0",
                "1.0.0",
                "ds",
                "2026.05.12",
                "Scenes/Main.helen",
                [
                    new PlatformBuildScene(
                        "Scenes/Main.helen",
                        "Main",
                        "cooked/scenes/Main.hasset",
                        [],
                        [])
                ],
                Array.Empty<PlatformBuildAsset>(),
                Array.Empty<PlatformBuildArtifact>(),
                Array.Empty<PlatformBuildCodeModule>(),
                Array.Empty<PlatformArtifactPlacement>(),
                new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
                Array.Empty<PlatformCookWorkItem>(),
                PlatformBuildRuntimeFeatureManifest.Empty);

            MethodInfo buildRequestMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "BuildRequest",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(buildRequestMethod);

            PlatformBuildRequest request = (PlatformBuildRequest)buildRequestMethod.Invoke(
                runner,
                [
                    queueItem,
                    cookedManifest,
                    stagingRootPath,
                    builderWorkingRootPath,
                    "debug",
                    "ds-main-2d",
                    "default",
                    queueItem.SelectedCodegenOptionValues,
                    "ds-cartridge",
                    generatedCoreRootPath,
                    "nitrofs-package",
                    Path.Combine(rootPath, "native-object-cache"),
                    new helengine.baseplatform.Builders.PlatformCookContext(queueItem.PlatformId)
                ]);

            PlatformCookProfile cookProfile = Assert.Single(request.CookProfiles);
            Assert.Equal("adpcm-buffered", cookProfile.Capabilities.AudioEncodingFamily);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the cook phase targets the execution-root workspace so scene outputs land beneath the shared cooked tree without duplicating the `cooked` segment.
    /// </summary>
    [Fact]
    public void RunCookAssets_writes_scene_outputs_beneath_workspace_cook_root_without_duplicate_cooked_segment() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string projectRootPath = Path.Combine(rootPath, "project");
        Directory.CreateDirectory(Path.Combine(projectRootPath, "assets", "Scenes"));

        try {
            WriteSceneAssetForBuildGraphRunnerTest(projectRootPath, "Scenes/MainMenu.helen");
            EditorPlatformBuildGraphRunner runner = new(
                projectRootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    "generated-core"),
                PackagedFontAssetFactory.Create(),
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());
            TestPlatformMaterialAssetBuilder builder = new();
            EditorBuildQueueItemDocument queueItem = new() {
                QueueItemId = "queue-item",
                PlatformId = "windows",
                OutputDirectoryPath = Path.Combine(rootPath, "output"),
                SelectedSceneIds = ["MainMenu"],
                SelectedBuildOptionValues = new Dictionary<string, string>(),
                SelectedGraphicsOptionValues = new Dictionary<string, string>(),
                SelectedCodegenOptionValues = new Dictionary<string, string>()
            };
            EditorPlatformBuildGraphWorkspace workspace = new(Path.Combine(rootPath, "workspace"));

            MethodInfo runCookAssetsMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunCookAssets",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(runCookAssetsMethod);

            PlatformBuildManifest manifest = (PlatformBuildManifest)runCookAssetsMethod.Invoke(
                runner,
                [
                    builder,
                    builder.Definition,
                    "debug",
                    "directx11",
                    queueItem,
                    workspace,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                ]);

            Assert.NotNull(manifest);
            Assert.True(File.Exists(Path.Combine(workspace.CookRootPath, "scenes", "MainMenu.hasset")));
            Assert.False(File.Exists(Path.Combine(workspace.CookRootPath, "cooked", "scenes", "MainMenu.hasset")));
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the editor runner stages package content into the builder-owned package-source root before platform packaging begins.
    /// </summary>
    [Fact]
    public void StageBuilderPackageSourceRoot_copies_package_content_into_builder_working_root() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string packageRootPath = Path.Combine(rootPath, "package");
        string builderWorkingRootPath = Path.Combine(rootPath, "builder");
        string staleFilePath = Path.Combine(builderWorkingRootPath, "package-source", "stale.bin");
        string payloadSourcePath = Path.Combine(packageRootPath, "cooked", "scenes", "startup.hasset");
        string payloadDestinationPath = Path.Combine(builderWorkingRootPath, "package-source", "cooked", "scenes", "startup.hasset");

        try {
            Directory.CreateDirectory(Path.GetDirectoryName(payloadSourcePath)
                ?? throw new InvalidOperationException("Unable to resolve the package payload directory."));
            Directory.CreateDirectory(Path.GetDirectoryName(staleFilePath)
                ?? throw new InvalidOperationException("Unable to resolve the builder package-source directory."));
            File.WriteAllText(payloadSourcePath, "scene");
            File.WriteAllText(staleFilePath, "stale");

            MethodInfo stageBuilderPackageSourceRootMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "StageBuilderPackageSourceRoot",
                BindingFlags.Static | BindingFlags.NonPublic);

            Assert.NotNull(stageBuilderPackageSourceRootMethod);

            stageBuilderPackageSourceRootMethod.Invoke(null, [packageRootPath, builderWorkingRootPath]);

            Assert.True(File.Exists(payloadDestinationPath));
            Assert.Equal("scene", File.ReadAllText(payloadDestinationPath));
            Assert.False(File.Exists(staleFilePath));
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>The final package inventory retains explicitly declared effects and cooked files while excluding unlisted generated sources.</summary>
    [Fact]
    public void ResolveStagedRuntimeRelativePaths_includes_declared_effects_without_generated_sources() {
        string root = OperatingSystem.IsMacOS() ? "/tmp/helengine/gevo/macos/tests/graph-runtime-inventory"
            : Path.Combine(AppContext.BaseDirectory, "tests", "graph-runtime-inventory");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        try {
            foreach (string relative in new[] { "cooked/scenes/main.hasset", "effects/clock/clock-composite-4x.heffect", "code/generated.cpp", "unlisted.txt" }) {
                string path = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "selected-runtime-file");
            }
            MethodInfo resolve = typeof(EditorPlatformBuildGraphRunner).GetMethod("ResolveStagedRuntimeRelativePaths", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(resolve);
            PlatformBuildArtifact[] declared = [new("effects/clock/clock-composite-4x.heffect", "effect:clock", "hash", "effect", "shared")];
            string[] paths = (string[])resolve.Invoke(null, [root, declared]);
            Assert.Equal(new[] { "cooked/scenes/main.hasset", "effects/clock/clock-composite-4x.heffect" }, paths);
        } finally {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    /// <summary>Required declared runtime artifacts cannot disappear from a builder request when staging omitted their files.</summary>
    [Fact]
    public void ResolveStagedCookedArtifacts_rejects_missing_required_runtime_artifact() {
        MethodInfo resolve = typeof(EditorPlatformBuildGraphRunner).GetMethod("ResolveStagedCookedArtifacts", BindingFlags.Static | BindingFlags.NonPublic);
        PlatformBuildArtifact[] artifacts = [new("effects/clock/clock-composite-4x.heffect", "effect:clock", "hash", "effect", "shared")];
        TargetInvocationException missing = Assert.Throws<TargetInvocationException>(() =>
            resolve.Invoke(null, [artifacts, new HashSet<string>(StringComparer.Ordinal)]));
        Assert.IsType<FileNotFoundException>(missing.InnerException);
    }

    /// <summary>
    /// Verifies the package phase preserves the `cooked/` runtime-relative prefix when mirroring cooked assets into the staged package root.
    /// </summary>
    /// <param name="supportsSceneCodeModules">Exercises both the static and scene-module runtime layouts.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RunWriteContainers_stages_cooked_tree_beneath_package_root_cooked_directory(bool supportsSceneCodeModules) {
        string rootPath = OperatingSystem.IsMacOS() ? "/tmp/helengine/gevo/macos/tests/graph-runtime-artifacts"
            : Path.Combine(AppContext.BaseDirectory, "tests", "graph-runtime-artifacts");
        if (Directory.Exists(rootPath)) Directory.Delete(rootPath, true);
        string projectRootPath = Path.Combine(rootPath, "project");
        Directory.CreateDirectory(projectRootPath);

        try {
            EditorPlatformBuildGraphRunner runner = new(
                projectRootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    "generated-core"),
                PackagedFontAssetFactory.Create(),
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());
            EditorPlatformBuildGraphWorkspace workspace = new(Path.Combine(rootPath, "workspace"));
            string cookedArtifactPath = Path.Combine(workspace.CookRootPath, "engine", "materials", "standard.hasset");
            string cookedArtifactDirectoryPath = Path.GetDirectoryName(cookedArtifactPath)
                ?? throw new InvalidOperationException("Cooked artifact directory path could not be resolved.");
            Directory.CreateDirectory(cookedArtifactDirectoryPath);
            File.WriteAllText(cookedArtifactPath, "payload");
            string effectPath = Path.Combine(workspace.ExecutionRootPath, "effects", "clock", "clock-composite-4x.heffect");
            Directory.CreateDirectory(Path.GetDirectoryName(effectPath));
            File.WriteAllText(effectPath, "already-cooked-effect");
            PlatformBuildManifest manifest = new(
                1,
                "project",
                "1.0.0",
                "1.0.0",
                "windows",
                "1.0.0",
                "MainMenu",
                Array.Empty<PlatformBuildScene>(),
                Array.Empty<PlatformBuildAsset>(),
                [
                    new PlatformBuildArtifact("cooked/engine/materials/standard.hasset", "engine:material:standard", "hash", "asset", "shared"),
                    new PlatformBuildArtifact("effects/clock/clock-composite-4x.heffect", "effect:clock", "hash", "effect", "shared")
                ],
                Array.Empty<PlatformBuildCodeModule>(),
                Array.Empty<PlatformArtifactPlacement>(),
                new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
                Array.Empty<PlatformCookWorkItem>(),
                PlatformBuildRuntimeFeatureManifest.Empty);
            PlatformStorageProfileDefinition storageProfile = new(
                "default",
                "Default",
                PlatformStorageProfileKind.LooseFiles,
                "storage",
                true);
            PlatformMediaProfileDefinition mediaProfile = new(
                "install",
                "Install",
                PlatformMediaLayoutKind.InstallTree,
                true,
                true);

            MethodInfo runWriteContainersMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunWriteContainers",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(runWriteContainersMethod);

            runWriteContainersMethod.Invoke(
                runner,
                [
                    manifest,
                    storageProfile,
                    mediaProfile,
                    workspace,
                    supportsSceneCodeModules
                ]);

            Assert.True(File.Exists(Path.Combine(workspace.PackageRootPath, "cooked", "engine", "materials", "standard.hasset")));
            string stagedEffect = Path.Combine(workspace.PackageRootPath, "effects", "clock", "clock-composite-4x.heffect");
            Assert.Equal("already-cooked-effect", File.ReadAllText(stagedEffect));
            string outside = Path.Combine(rootPath, "outside");
            string outsideEffect = Path.Combine(outside, "clock", "clock-composite-4x.heffect");
            Directory.CreateDirectory(Path.GetDirectoryName(outsideEffect));
            File.WriteAllText(outsideEffect, "outside-bytes-must-survive");
            File.Delete(effectPath);
            File.CreateSymbolicLink(effectPath, outsideEffect);
            TargetInvocationException sourceLink = Assert.Throws<TargetInvocationException>(() =>
                runWriteContainersMethod.Invoke(runner, [manifest, storageProfile, mediaProfile, workspace, supportsSceneCodeModules]));
            Assert.IsType<InvalidOperationException>(sourceLink.InnerException);
            Assert.Equal("outside-bytes-must-survive", File.ReadAllText(outsideEffect));
            File.Delete(effectPath);
            File.WriteAllText(effectPath, "already-cooked-effect");
            string destinationEffects = Path.Combine(workspace.PackageRootPath, "effects");
            Directory.Delete(destinationEffects, true);
            Directory.CreateSymbolicLink(destinationEffects, outside);
            TargetInvocationException destinationLink = Assert.Throws<TargetInvocationException>(() =>
                runWriteContainersMethod.Invoke(runner, [manifest, storageProfile, mediaProfile, workspace, supportsSceneCodeModules]));
            Assert.IsType<InvalidOperationException>(destinationLink.InnerException);
            Assert.Equal("outside-bytes-must-survive", File.ReadAllText(outsideEffect));
            Directory.Delete(destinationEffects);
            File.Delete(effectPath);
            TargetInvocationException missing = Assert.Throws<TargetInvocationException>(() =>
                runWriteContainersMethod.Invoke(runner, [manifest, storageProfile, mediaProfile, workspace, supportsSceneCodeModules]));
            Assert.IsType<FileNotFoundException>(missing.InnerException);
            manifest.CookedArtifacts[1] = new PlatformBuildArtifact("../escape.heffect", "effect:unsafe", "hash", "effect", "shared");
            TargetInvocationException traversal = Assert.Throws<TargetInvocationException>(() =>
                runWriteContainersMethod.Invoke(runner, [manifest, storageProfile, mediaProfile, workspace, supportsSceneCodeModules]));
            Assert.IsType<InvalidOperationException>(traversal.InnerException);

        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies generated-core scene discovery can resolve cooked scene payloads when the cook workspace retains the runtime-relative <c>cooked/</c> prefix beneath the cook root.
    /// </summary>
    [Fact]
    public void DiscoverReferencedRuntimeModuleIdsFromCookedScenes_whenSceneExistsBeneathCookRootCookedPrefix_resolvesSceneSuccessfully() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string projectRootPath = Path.Combine(rootPath, "project");
        Directory.CreateDirectory(projectRootPath);

        try {
            EditorPlatformBuildGraphRunner runner = new(
                projectRootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    "generated-core"),
                PackagedFontAssetFactory.Create(),
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());
            EditorPlatformBuildGraphWorkspace workspace = new(Path.Combine(rootPath, "workspace"));
            string cookedScenePath = Path.Combine(workspace.CookRootPath, "cooked", "scenes", "MainMenu.hasset");
            WriteCookedSceneAssetForBuildGraphRunnerTest(cookedScenePath, "Scenes/MainMenu.helen");

            PlatformBuildManifest manifest = new(
                1,
                "project",
                "1.0.0",
                "1.0.0",
                "windows",
                "1.0.0",
                "MainMenu",
                [
                    new PlatformBuildScene(
                        "MainMenu",
                        "MainMenu",
                        "cooked/scenes/MainMenu.hasset",
                        [],
                        [
                            new KeyValuePair<string, string>(PlatformBuildSceneMetadataKeys.CookedRelativePath, "cooked/scenes/MainMenu.hasset")
                        ])
                ],
                Array.Empty<PlatformBuildAsset>(),
                Array.Empty<PlatformBuildArtifact>(),
                Array.Empty<PlatformBuildCodeModule>(),
                Array.Empty<PlatformArtifactPlacement>(),
                new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
                Array.Empty<PlatformCookWorkItem>(),
                PlatformBuildRuntimeFeatureManifest.Empty);

            MethodInfo discoverMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "DiscoverReferencedRuntimeModuleIdsFromCookedScenes",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(discoverMethod);

            IReadOnlyList<string> moduleIds = (IReadOnlyList<string>)discoverMethod.Invoke(
                runner,
                [
                    manifest,
                    workspace.CookRootPath
                ]);

            Assert.Empty(moduleIds);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the runner applies aggregated runtime feature requirements to cooked manifests before later clone stages run.
    /// </summary>
    [Fact]
    public void ApplyRuntimeFeatureManifest_replaces_empty_manifest_with_aggregated_requirements() {
        EditorRuntimeFeatureManifestService runtimeFeatureManifestService = new(
            [
                new FakeEditorRuntimeFeatureRequirementCollector(
                    new PlatformBuildRequiredRuntimeFeature(
                        "physics3d.box_box_contact",
                        RuntimeFeatureRequirementSourceKind.Scene,
                        "Scenes/test_scene_dynamic_stack_boxes.helen",
                        "scene serialized rigid-body box collision"))
            ]);

        EditorPlatformBuildGraphRunner runner = (EditorPlatformBuildGraphRunner)Activator.CreateInstance(
            typeof(EditorPlatformBuildGraphRunner),
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            [
                Path.GetTempPath(),
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    "generated-core"),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                runtimeFeatureManifestService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider(),
                null
            ],
            null);
        PlatformBuildManifest inputManifest = new(
            1,
            "project",
            "1.0.0",
            "1.0.0-engine",
            "windows",
            "1.0.0",
            "Scenes/Main.helen",
            Array.Empty<PlatformBuildScene>(),
            Array.Empty<PlatformBuildAsset>(),
            Array.Empty<PlatformBuildArtifact>(),
            Array.Empty<PlatformBuildCodeModule>(),
            Array.Empty<PlatformArtifactPlacement>(),
            new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
            Array.Empty<PlatformCookWorkItem>(),
            PlatformBuildRuntimeFeatureManifest.Empty);

        MethodInfo applyRuntimeFeatureManifestMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
            "ApplyRuntimeFeatureManifest",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.NotNull(applyRuntimeFeatureManifestMethod);

        PlatformBuildManifest outputManifest = (PlatformBuildManifest)applyRuntimeFeatureManifestMethod.Invoke(runner, [inputManifest]);

        Assert.NotSame(inputManifest, outputManifest);
        Assert.Single(outputManifest.RuntimeFeatureManifest.RequiredFeatures);
        Assert.Equal("physics3d.box_box_contact", outputManifest.RuntimeFeatureManifest.RequiredFeatures[0].FeatureId);
    }

    /// <summary>
    /// Verifies the runner fails before packaging when a selected disabled runtime feature is still required by the aggregated manifest.
    /// </summary>
    [Fact]
    public void ValidateAndWriteRuntimeFeatureManifest_whenDisabledRequiredFeatureIsConfigured_throws() {
        EditorRuntimeFeatureManifestService runtimeFeatureManifestService = new(
            [
                new FakeEditorRuntimeFeatureRequirementCollector(
                    new PlatformBuildRequiredRuntimeFeature(
                        "physics3d.box_box_contact",
                        RuntimeFeatureRequirementSourceKind.Scene,
                        "PhysicsScene",
                        "Scene requires box contact."))
            ]);
        EditorPlatformBuildGraphRunner runner = (EditorPlatformBuildGraphRunner)Activator.CreateInstance(
            typeof(EditorPlatformBuildGraphRunner),
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            [
                Path.GetTempPath(),
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    "generated-core"),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                runtimeFeatureManifestService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider(),
                null
            ],
            null);
        PlatformBuildManifest manifest = new(
            1,
            "project",
            "1.0.0",
            "1.0.0-engine",
            "windows",
            "1.0.0",
            "Main",
            Array.Empty<PlatformBuildScene>(),
            Array.Empty<PlatformBuildAsset>(),
            Array.Empty<PlatformBuildArtifact>(),
            Array.Empty<PlatformBuildCodeModule>(),
            Array.Empty<PlatformArtifactPlacement>(),
            new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
            Array.Empty<PlatformCookWorkItem>(),
            new PlatformBuildRuntimeFeatureManifest(
                [
                    new PlatformBuildRequiredRuntimeFeature(
                        "physics3d.box_box_contact",
                        RuntimeFeatureRequirementSourceKind.Scene,
                        "PhysicsScene",
                        "Scene requires box contact.")
                ]));
        EditorBuildQueueItemDocument queueItem = new() {
            QueueItemId = "queue-item",
            PlatformId = "windows",
            OutputDirectoryPath = Path.Combine(Path.GetTempPath(), "helengine-runtime-feature-runner-tests", Guid.NewGuid().ToString("N")),
            SelectedSceneIds = ["Main"],
            SelectedCodegenOptionValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                [PlatformCodegenSettingIds.ForcedDisabledFeatures] = "physics3d.box_box_contact"
            }
        };
        EditorPlatformBuildGraphWorkspace workspace = new(Path.Combine(Path.GetTempPath(), "helengine-runtime-feature-runner-workspace", Guid.NewGuid().ToString("N")));
        MethodInfo validateMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
            "ValidateAndWriteRuntimeFeatureManifest",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.NotNull(validateMethod);

        TargetInvocationException exception = Assert.Throws<TargetInvocationException>(() => validateMethod.Invoke(runner, [manifest, queueItem.SelectedCodegenOptionValues, workspace]));

        Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Contains("physics3d.box_box_contact", exception.InnerException.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies scene-driven runtime component deserializer emission refreshes the generated-core unity translation unit so the emitted deserializer implementation files are compiled into native player builds.
    /// </summary>
    [Fact]
    public void EmitGeneratedRuntimeComponentDeserializersForCookedScenes_refreshes_generated_core_unity_translation_unit() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string projectRootPath = Path.Combine(rootPath, "project");
        Directory.CreateDirectory(projectRootPath);

        try {
            string componentTypeId = AutomaticScriptComponentPersistenceDescriptor.BuildComponentTypeId(typeof(TestAxisRotationScriptComponent));
            string cookedScenePath = Path.Combine(rootPath, "workspace", "cooked", "scenes", "AxisScene.hasset");
            WriteCookedSceneAssetForBuildGraphRunnerTest(cookedScenePath, "Scenes/AxisScene.helen", componentTypeId);

            DictionaryScriptTypeResolver scriptTypeResolver = new DictionaryScriptTypeResolver();
            scriptTypeResolver.Register(componentTypeId, typeof(TestAxisRotationScriptComponent));

            EditorPlatformBuildGraphRunner runner = new(
                projectRootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    typeof(FakePlatformBuilder).Assembly.Location,
                    string.Empty,
                    true,
                    "generated-core"),
                PackagedFontAssetFactory.Create(),
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                scriptTypeResolver,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());
            string generatedCoreRootPath = Path.Combine(rootPath, "generated-core");
            Directory.CreateDirectory(generatedCoreRootPath);
            File.WriteAllText(Path.Combine(generatedCoreRootPath, "Component.cpp"), "void TouchComponentUnity() {}\n");
            EditorGeneratedCoreRegenerationService.WriteGeneratedCoreTranslationUnit(generatedCoreRootPath);

            PlatformBuildManifest manifest = new(
                1,
                "project",
                "1.0.0",
                "1.0.0",
                "windows",
                "1.0.0",
                "Scenes/AxisScene.helen",
                [
                    new PlatformBuildScene(
                        "Scenes/AxisScene.helen",
                        "AxisScene",
                        "cooked/scenes/AxisScene.hasset",
                        [],
                        [])
                ],
                Array.Empty<PlatformBuildAsset>(),
                Array.Empty<PlatformBuildArtifact>(),
                Array.Empty<PlatformBuildCodeModule>(),
                Array.Empty<PlatformArtifactPlacement>(),
                new PlatformContainerWritePlan(string.Empty, Array.Empty<PlatformContainerArtifact>()),
                Array.Empty<PlatformCookWorkItem>(),
                PlatformBuildRuntimeFeatureManifest.Empty);

            MethodInfo emitMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "EmitGeneratedRuntimeComponentDeserializersForCookedScenes",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(emitMethod);

            emitMethod.Invoke(
                runner,
                [
                    manifest,
                    generatedCoreRootPath,
                    Path.Combine(rootPath, "workspace"),
                    new TestPlatformMaterialAssetBuilder().Definition,
                    new PlatformBuildProfileDefinition("debug", "Debug", "Debug profile", "directx11", "default", []),
                    new PlatformCodegenProfileDefinition(
                        "default",
                        "Default",
                        "Default codegen profile",
                        PlatformCodegenLanguage.Cpp,
                        PlatformSerializationEndianness.LittleEndian,
                        []),
                    new Dictionary<string, string>(StringComparer.Ordinal)
                ]);

            string unitySource = File.ReadAllText(Path.Combine(generatedCoreRootPath, "helengine_core_unity.cpp"));
            Assert.Contains("GeneratedRuntimeTestAxisRotationScriptComponentDeserializer.cpp", unitySource, StringComparison.Ordinal);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the generic editor build-graph runner no longer owns runtime graphics renderer manifest emission.
    /// </summary>
    [Fact]
    public void Run_does_not_emit_runtime_graphics_renderer_manifest_source() {
        MethodInfo writeMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
            "WriteRuntimeGraphicsRendererManifestSource",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.Null(writeMethod);
    }

    /// <summary>
    /// Verifies the generic editor build-graph runner no longer owns platform-specific repository-root environment overrides.
    /// </summary>
    [Fact]
    public void Run_does_not_set_platform_specific_repository_root_environment_variables() {
        MethodInfo applyMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
            "ApplyBuilderEnvironmentOverrides",
            BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo restoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
            "RestoreBuilderEnvironmentOverrides",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.Null(applyMethod);
        Assert.Null(restoreMethod);
    }

    /// <summary>
    /// Verifies the generic editor build-graph runner no longer owns a generated-core finalization pass.
    /// </summary>
    [Fact]
    public void GeneratedCoreFinalizationPass_is_not_part_of_the_editor_build_graph_runner() {
        string removedMethodName = "FinalizeGeneratedCore" + "Sources";
        MethodInfo finalizeMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
            removedMethodName,
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.Null(finalizeMethod);
    }

    /// <summary>
    /// Verifies the build-graph runner branches into host-debug finalization after a successful package result.
    /// </summary>
    [Fact]
    public void FinalizeBuildExecution_WhenHostDebugModeIsSelected_LaunchesHostDebugRunner() {
        RecordingHostDebugBuildGraphRunner runner = new();
        EditorPlatformBuildSelectionModel selectionModel = EditorPlatformBuildSelectionModel.From(new HostDebugPlatformBuilder().Definition);
        EditorBuildQueueItemDocument queueItem = new() {
            QueueItemId = "queue-item",
            PlatformId = "ps2",
            OutputDirectoryPath = Path.Combine(Path.GetTempPath(), "helengine-host-debug-finalize-tests", Guid.NewGuid().ToString("N")),
            SelectedSceneIds = ["Scenes/Main.helen"],
            ExecutionMode = EditorBuildExecutionMode.HostDebug
        };
        EditorBuildExecutionResult packageResult = EditorBuildExecutionResult.Success("Packaged.");

        EditorBuildExecutionResult result = runner.InvokeFinalizeBuildExecution(selectionModel, queueItem, packageResult);

        Assert.True(result.Succeeded);
        Assert.True(runner.HostDebugRunnerLaunched);
    }

    /// <summary>
    /// Verifies the host-debug launch path resolves the published PS2 runner and passes the packaged output root.
    /// </summary>
    [Fact]
    public void LaunchHostDebugRunner_WhenPs2HostDebugIsSelected_LaunchesThePublishedRunnerAgainstPackagedOutput() {
        string repositoryRootPath = Path.Combine(Path.GetTempPath(), "helengine-host-debug-runner-tests", Guid.NewGuid().ToString("N"));
        string runnerExecutablePath = Path.Combine(repositoryRootPath, "tools", "ps2-host-debugger", "bin", OperatingSystem.IsWindows() ? "ps2-host-debugger.exe" : "ps2-host-debugger");
        Directory.CreateDirectory(Path.GetDirectoryName(runnerExecutablePath)
            ?? throw new InvalidOperationException("Runner directory path could not be resolved."));
        File.WriteAllText(runnerExecutablePath, "host debug runner");

        try {
            RecordingHostDebugLaunchBuildGraphRunner runner = new(repositoryRootPath);
            EditorPlatformBuildSelectionModel selectionModel = EditorPlatformBuildSelectionModel.From(new HostDebugPlatformBuilder().Definition);
            string outputDirectoryPath = Path.Combine(Path.GetTempPath(), "helengine-host-debug-output", Guid.NewGuid().ToString("N"));
            EditorBuildQueueItemDocument queueItem = new() {
                QueueItemId = "queue-item",
                PlatformId = "ps2",
                OutputDirectoryPath = outputDirectoryPath,
                SelectedSceneIds = ["Scenes/Main.helen"],
                ExecutionMode = EditorBuildExecutionMode.HostDebug
            };

            EditorBuildExecutionResult result = runner.InvokeLaunchHostDebugRunner(
                selectionModel,
                queueItem,
                outputDirectoryPath,
                EditorBuildExecutionResult.Success("Packaged."));

            Assert.True(result.Succeeded);
            Assert.Equal(runnerExecutablePath, runner.LaunchedExecutablePath);
            Assert.Contains("--export-root", runner.LaunchedArguments);
            Assert.Contains(Path.GetFullPath(outputDirectoryPath), runner.LaunchedArguments);
            Assert.Contains("--mode load-only", runner.LaunchedArguments);
        } finally {
            if (Directory.Exists(repositoryRootPath)) {
                Directory.Delete(repositoryRootPath, true);
            }
        }
    }

    /// Verifies the build runner can summarize detected runtime features from the generated conversion report.
    /// </summary>
    [Fact]
    public void BuildDetectedFeatureSummary_when_conversion_report_exists_lists_enabled_and_disabled_features() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(rootPath);

        try {
            File.WriteAllText(
                Path.Combine(rootPath, "cpp-conversion-report.json"),
                "{\n"
                + "  \"buildFeatures\": {\n"
                + "    \"decisions\": [\n"
                + "      { \"feature\": \"DebugOverlay\", \"enabled\": false, \"origin\": \"NotIncluded\" },\n"
                + "      { \"feature\": \"Render2D\", \"enabled\": true, \"origin\": \"AutoDetected\" },\n"
                + "      { \"feature\": \"Text2D\", \"enabled\": true, \"origin\": \"AutoDetected\" }\n"
                + "    ]\n"
                + "  }\n"
                + "}\n");

            MethodInfo summaryMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "BuildDetectedFeatureSummary",
                BindingFlags.Static | BindingFlags.NonPublic);

            Assert.NotNull(summaryMethod);

            string summary = (string)summaryMethod.Invoke(null, [rootPath]);

            Assert.Contains("Enabled runtime features: Render2D (AutoDetected), Text2D (AutoDetected).", summary);
            Assert.Contains("Disabled runtime features: DebugOverlay (NotIncluded).", summary);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies source-scene 3D physics usage forwards the physics scene-feature stripping symbol into generated-core regeneration.
    /// </summary>
    [Fact]
    public void RunRegenerateCore_ForwardsPhysicsSceneFeatureSymbolsFromSelectedSourceScenes() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootPath, "assets", "Scenes"));

        try {
            string scenePath = Path.Combine(rootPath, "assets", "Scenes", "PhysicsScene.helen");
            using (FileStream stream = new(scenePath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                AssetSerializer.Serialize(
                    stream,
                    new SceneAsset {
                        Id = "Scenes/PhysicsScene.helen",
                        RootEntities = [
                            new SceneEntityAsset {
                                Id = 1u,
                                Name = "Ground",
                                LocalPosition = float3.Zero,
                                LocalScale = float3.One,
                                LocalOrientation = float4.Identity,
                                Components = [
                                    CreateRigidBodyRecord(BodyKind3D.Static, false),
                                    CreateBoxColliderRecord(new float3(8f, 1f, 8f), false)
                                ],
                                Children = Array.Empty<SceneEntityAsset>()
                            },
                            new SceneEntityAsset {
                                Id = 2u,
                                Name = "DynamicBox",
                                LocalPosition = new float3(0f, 2f, 0f),
                                LocalScale = float3.One,
                                LocalOrientation = float4.Identity,
                                Components = [
                                    CreateRigidBodyRecord(BodyKind3D.Dynamic, true),
                                    CreateBoxColliderRecord(new float3(1f, 1f, 1f), false)
                                ],
                                Children = Array.Empty<SceneEntityAsset>()
                            },
                            new SceneEntityAsset {
                                Id = 3u,
                                Name = "Trigger",
                                LocalPosition = new float3(0f, 1f, 2f),
                                LocalScale = float3.One,
                                LocalOrientation = float4.Identity,
                                Components = [
                                    CreateRigidBodyRecord(BodyKind3D.Static, false),
                                    CreateBoxColliderRecord(new float3(2f, 2f, 2f), true)
                                ],
                                Children = Array.Empty<SceneEntityAsset>()
                            }
                        ]
                    });
            }
            Dictionary<string, string> selectedCodegenOptionValues = new Dictionary<string, string>();
            RecordingGeneratedCoreRegenerationService regenerationService = new RecordingGeneratedCoreRegenerationService();
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    "builder.dll",
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                regenerationService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            MethodInfo runRegenerateCoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunRegenerateCore",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(runRegenerateCoreMethod);

            runRegenerateCoreMethod.Invoke(
                runner,
                [
                    CreatePlatformDefinition("windows", "Windows"),
                    CreateCodegenProfile(),
                    selectedCodegenOptionValues,
                    new EditorBuildQueueItemDocument {
                        QueueItemId = "queue-item",
                        PlatformId = "windows",
                        OutputDirectoryPath = Path.Combine(rootPath, "output"),
                        SelectedSceneIds = ["PhysicsScene"],
                        SelectedCodegenOptionValues = selectedCodegenOptionValues
                    },
                    new EditorPlatformBuildGraphWorkspace(Path.Combine(rootPath, "workspace"))
                ]);

            Assert.NotNull(regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(PhysicsSceneFeatureSymbolCatalog3D.SceneFeatureStrippingSymbol, regenerationService.AdditionalPreprocessorSymbols);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies a generated boot scene id is excluded from authored-scene physics discovery while remaining selected for downstream build phases.
    /// </summary>
    [Fact]
    public void RunRegenerateCore_WhenGeneratedBootSceneIsSelected_ExcludesItFromPhysicsScan() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootPath, "assets", "Scenes"));

        try {
            WriteSceneAssetForBuildGraphRunnerTest(
                rootPath,
                "Scenes/PhysicsScene.helen",
                CreateRigidBodyRecord(BodyKind3D.Static, false),
                CreateBoxColliderRecord(new float3(8f, 1f, 8f), true));
            Dictionary<string, string> selectedCodegenOptionValues = new Dictionary<string, string>();
            RecordingGeneratedCoreRegenerationService regenerationService = new RecordingGeneratedCoreRegenerationService();
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    "builder.dll",
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                regenerationService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());
            EditorBuildQueueItemDocument queueItem = new() {
                QueueItemId = "queue-item",
                PlatformId = "windows",
                OutputDirectoryPath = Path.Combine(rootPath, "output"),
                SelectedSceneIds = [EngineSceneIdentifiers.GeneratedBootSceneId, "PhysicsScene"],
                SelectedCodegenOptionValues = selectedCodegenOptionValues
            };

            MethodInfo runRegenerateCoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunRegenerateCore",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(runRegenerateCoreMethod);

            runRegenerateCoreMethod.Invoke(
                runner,
                [
                    CreatePlatformDefinition("windows", "Windows"),
                    CreateCodegenProfile(),
                    selectedCodegenOptionValues,
                    queueItem,
                    new EditorPlatformBuildGraphWorkspace(Path.Combine(rootPath, "workspace"))
                ]);

            Assert.NotNull(regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(PhysicsSceneFeatureSymbolCatalog3D.SceneFeatureStrippingSymbol, regenerationService.AdditionalPreprocessorSymbols);
            Assert.Equal(
                [EngineSceneIdentifiers.GeneratedBootSceneId, "PhysicsScene"],
                queueItem.SelectedSceneIds);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies selected source scenes without 3D physics components do not request any physics generated-core support.
    /// </summary>
    [Fact]
    public void RunRegenerateCore_WhenSelectedSourceScenesDoNotUsePhysics_DoesNotForwardPhysicsSceneFeatureSymbols() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootPath, "assets", "Scenes"));

        try {
            WriteSceneAssetForBuildGraphRunnerTest(rootPath, "Scenes/VisualScene.helen");
            Dictionary<string, string> selectedCodegenOptionValues = new Dictionary<string, string>();
            RecordingGeneratedCoreRegenerationService regenerationService = new RecordingGeneratedCoreRegenerationService();
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    "builder.dll",
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                regenerationService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            MethodInfo runRegenerateCoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunRegenerateCore",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(runRegenerateCoreMethod);

            runRegenerateCoreMethod.Invoke(
                runner,
                [
                    CreatePlatformDefinition("windows", "Windows"),
                    CreateCodegenProfile(),
                    selectedCodegenOptionValues,
                    new EditorBuildQueueItemDocument {
                        QueueItemId = "queue-item",
                        PlatformId = "windows",
                        OutputDirectoryPath = Path.Combine(rootPath, "output"),
                        SelectedSceneIds = ["VisualScene"],
                        SelectedCodegenOptionValues = selectedCodegenOptionValues
                    },
                    new EditorPlatformBuildGraphWorkspace(Path.Combine(rootPath, "workspace"))
                ]);

            Assert.NotNull(regenerationService.AdditionalPreprocessorSymbols);
            Assert.DoesNotContain(PhysicsSceneFeatureSymbolCatalog3D.SceneFeatureStrippingSymbol, regenerationService.AdditionalPreprocessorSymbols);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies forced-disabled runtime features are forwarded into generated-core regeneration as stable preprocessor symbols.
    /// </summary>
    [Fact]
    public void RunRegenerateCore_WhenCodegenDisablesRuntimeFeatures_ForwardsDisabledFeatureSymbols() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootPath, "assets", "Scenes"));

        try {
            WriteSceneAssetForBuildGraphRunnerTest(rootPath, "Scenes/VisualScene.helen");
            Dictionary<string, string> selectedCodegenOptionValues = new Dictionary<string, string> {
                [PlatformCodegenSettingIds.ForcedDisabledFeatures] = "debug_overlay"
            };
            RecordingGeneratedCoreRegenerationService regenerationService = new RecordingGeneratedCoreRegenerationService();
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    "builder.dll",
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                regenerationService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            MethodInfo runRegenerateCoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunRegenerateCore",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(runRegenerateCoreMethod);

            runRegenerateCoreMethod.Invoke(
                runner,
                [
                    CreatePlatformDefinition("windows", "Windows"),
                    CreateCodegenProfile(),
                    selectedCodegenOptionValues,
                    new EditorBuildQueueItemDocument {
                        QueueItemId = "queue-item",
                        PlatformId = "windows",
                        OutputDirectoryPath = Path.Combine(rootPath, "output"),
                        SelectedSceneIds = ["VisualScene"],
                        SelectedCodegenOptionValues = selectedCodegenOptionValues
                    },
                    new EditorPlatformBuildGraphWorkspace(Path.Combine(rootPath, "workspace"))
                ]);

            Assert.NotNull(regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(
                EditorPlatformPreprocessorSymbolService.BuildDisabledFeatureSymbol("debug_overlay"),
                regenerationService.AdditionalPreprocessorSymbols);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies ordinary generated-runtime builds explicitly exclude the generic runtime profiler.
    /// </summary>
    [Fact]
    public void RunRegenerateCore_WhenRuntimeProfilerIsNotEnabled_ForwardsProfilerDisabledSymbol() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootPath, "assets", "Scenes"));

        try {
            WriteSceneAssetForBuildGraphRunnerTest(rootPath, "Scenes/VisualScene.helen");
            Dictionary<string, string> selectedCodegenOptionValues = new Dictionary<string, string>();
            RecordingGeneratedCoreRegenerationService regenerationService = new RecordingGeneratedCoreRegenerationService();
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    "builder.dll",
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                regenerationService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            MethodInfo runRegenerateCoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunRegenerateCore",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(runRegenerateCoreMethod);

            runRegenerateCoreMethod.Invoke(
                runner,
                [
                    CreatePlatformDefinition("windows", "Windows"),
                    CreateCodegenProfile(),
                    selectedCodegenOptionValues,
                    new EditorBuildQueueItemDocument {
                        QueueItemId = "queue-item",
                        PlatformId = "windows",
                        OutputDirectoryPath = Path.Combine(rootPath, "output"),
                        SelectedSceneIds = ["VisualScene"],
                        SelectedCodegenOptionValues = selectedCodegenOptionValues
                    },
                    new EditorPlatformBuildGraphWorkspace(Path.Combine(rootPath, "workspace"))
                ]);

            Assert.NotNull(regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(
                EditorPlatformPreprocessorSymbolService.RuntimeProfilerDisabledSymbol,
                regenerationService.AdditionalPreprocessorSymbols);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies an explicit profiling codegen profile keeps the generic runtime profiler in generated output.
    /// </summary>
    [Fact]
    public void RunRegenerateCore_WhenRuntimeProfilerIsEnabled_DoesNotForwardProfilerDisabledSymbol() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootPath, "assets", "Scenes"));

        try {
            WriteSceneAssetForBuildGraphRunnerTest(rootPath, "Scenes/VisualScene.helen");
            Dictionary<string, string> selectedCodegenOptionValues = new Dictionary<string, string>();
            RecordingGeneratedCoreRegenerationService regenerationService = new RecordingGeneratedCoreRegenerationService();
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "windows",
                    "Windows",
                    "builder.dll",
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                regenerationService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            MethodInfo runRegenerateCoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunRegenerateCore",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(runRegenerateCoreMethod);

            runRegenerateCoreMethod.Invoke(
                runner,
                [
                    CreatePlatformDefinition("windows", "Windows"),
                    CreateCodegenProfile(true),
                    selectedCodegenOptionValues,
                    new EditorBuildQueueItemDocument {
                        QueueItemId = "queue-item",
                        PlatformId = "windows",
                        OutputDirectoryPath = Path.Combine(rootPath, "output"),
                        SelectedSceneIds = ["VisualScene"],
                        SelectedCodegenOptionValues = selectedCodegenOptionValues
                    },
                    new EditorPlatformBuildGraphWorkspace(Path.Combine(rootPath, "workspace"))
                ]);

            Assert.NotNull(regenerationService.AdditionalPreprocessorSymbols);
            Assert.DoesNotContain(
                EditorPlatformPreprocessorSymbolService.RuntimeProfilerDisabledSymbol,
                regenerationService.AdditionalPreprocessorSymbols);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies generated-core regeneration forwards platform-owned runtime asset resolution symbols from the platform runtime-generation contract.
    /// </summary>
    [Fact]
    public void RunRegenerateCore_WhenPlatformUsesCookedPlatformOwnedRuntime_ForwardsPlatformRuntimeSymbols() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootPath, "assets", "Scenes"));

        try {
            SceneAsset sceneAsset = new SceneAsset {
                Id = "Scenes/VisualScene.helen",
                RootEntities = new[] {
                    new SceneEntityAsset {
                        Id = 1u,
                        Name = "Camera",
                        LocalPosition = float3.Zero,
                        LocalScale = float3.One,
                        LocalOrientation = float4.Identity,
                        Components = Array.Empty<SceneComponentAssetRecord>(),
                        Children = Array.Empty<SceneEntityAsset>()
                    }
                }
            };
            using (FileStream sceneStream = File.Create(Path.Combine(rootPath, "assets", "Scenes", "VisualScene.helen"))) {
                AssetSerializer.Serialize(sceneStream, sceneAsset);
            }

            Dictionary<string, string> selectedCodegenOptionValues = new Dictionary<string, string>();
            RecordingGeneratedCoreRegenerationService regenerationService = new RecordingGeneratedCoreRegenerationService();
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "wii",
                    "Wii",
                    "builder.dll",
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core")),
                null,
                new EditorPlatformAssetBuilderLoader(),
                regenerationService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            MethodInfo runRegenerateCoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunRegenerateCore",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(runRegenerateCoreMethod);

            runRegenerateCoreMethod.Invoke(
                runner,
                [
                    CreatePlatformDefinition(
                        "wii",
                        "Wii",
                        new RuntimeGenerationContract(
                            RuntimeMaterialResolutionMode.CookedPlatformOwned,
                            true,
                            PackagedPathPolicy.RootedOrContentRelative)),
                    CreateCodegenProfile(),
                    selectedCodegenOptionValues,
                    new EditorBuildQueueItemDocument {
                        QueueItemId = "queue-item",
                        PlatformId = "wii",
                        OutputDirectoryPath = Path.Combine(rootPath, "output"),
                        SelectedSceneIds = ["VisualScene"],
                        SelectedCodegenOptionValues = selectedCodegenOptionValues
                    },
                    new EditorPlatformBuildGraphWorkspace(Path.Combine(rootPath, "workspace"))
                ]);

            Assert.NotNull(regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(EditorPlatformPreprocessorSymbolService.RuntimeMaterialResolutionCookedPlatformOwnedSymbol, regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(EditorPlatformPreprocessorSymbolService.RuntimeTextureResolutionCookedPlatformOwnedSymbol, regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(EditorPlatformPreprocessorSymbolService.RuntimeModelResolutionCookedPlatformOwnedSymbol, regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(EditorPlatformPreprocessorSymbolService.RuntimeAllowRootedPackagedPathsSymbol, regenerationService.AdditionalPreprocessorSymbols);
            Assert.Contains(EditorPlatformPreprocessorSymbolService.RuntimeSupportsRenderManager2DTextureReleaseFlushSymbol, regenerationService.AdditionalPreprocessorSymbols);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies external platform-managed generated-core project paths are forwarded into regeneration.
    /// </summary>
    [Fact]
    public void RunRegenerateCore_ForwardsExternalGeneratedCoreProjectPaths() {
        string rootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootPath, "assets", "Scenes"));

        try {
            SceneAsset sceneAsset = new SceneAsset {
                Id = "Scenes/VisualScene.helen",
                RootEntities = new[] {
                    new SceneEntityAsset {
                        Id = 1u,
                        Name = "Camera",
                        LocalPosition = float3.Zero,
                        LocalScale = float3.One,
                        LocalOrientation = float4.Identity,
                        Components = Array.Empty<SceneComponentAssetRecord>(),
                        Children = Array.Empty<SceneEntityAsset>()
                    }
                }
            };
            using (FileStream sceneStream = File.Create(Path.Combine(rootPath, "assets", "Scenes", "VisualScene.helen"))) {
                AssetSerializer.Serialize(sceneStream, sceneAsset);
            }

            string externalProjectPath = Path.Combine(rootPath, "external", "helengine.ps2.csproj");
            Directory.CreateDirectory(Path.GetDirectoryName(externalProjectPath)
                ?? throw new InvalidOperationException("Unable to resolve the external generated-core project directory."));
            File.WriteAllText(externalProjectPath, "<Project />");

            Dictionary<string, string> selectedCodegenOptionValues = new Dictionary<string, string>();
            RecordingGeneratedCoreRegenerationService regenerationService = new RecordingGeneratedCoreRegenerationService();
            EditorPlatformBuildGraphRunner runner = new(
                rootPath,
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor(
                    "ps2",
                    "PlayStation 2",
                    "builder.dll",
                    string.Empty,
                    true,
                    Path.Combine(rootPath, "descriptor-generated-core"),
                    [externalProjectPath]),
                null,
                new EditorPlatformAssetBuilderLoader(),
                regenerationService,
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            MethodInfo runRegenerateCoreMethod = typeof(EditorPlatformBuildGraphRunner).GetMethod(
                "RunRegenerateCore",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(runRegenerateCoreMethod);

            runRegenerateCoreMethod.Invoke(
                runner,
                [
                    CreatePlatformDefinition("ps2", "PlayStation 2"),
                    CreateCodegenProfile(),
                    selectedCodegenOptionValues,
                    new EditorBuildQueueItemDocument {
                        QueueItemId = "queue-item",
                        PlatformId = "ps2",
                        OutputDirectoryPath = Path.Combine(rootPath, "output"),
                        SelectedSceneIds = ["VisualScene"],
                        SelectedCodegenOptionValues = selectedCodegenOptionValues
                    },
                    new EditorPlatformBuildGraphWorkspace(Path.Combine(rootPath, "workspace"))
                ]);

            Assert.NotNull(regenerationService.GeneratedCoreProjectPaths);
            Assert.Single(regenerationService.GeneratedCoreProjectPaths);
            Assert.Equal(externalProjectPath, regenerationService.GeneratedCoreProjectPaths[0]);
            Assert.Equal("provider-codegen.exe", regenerationService.CodegenToolPath);
        } finally {
            if (Directory.Exists(rootPath)) {
                Directory.Delete(rootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the shared Windows build graph can export the committed point-shadow smoke scene from a copied project workspace.
    /// </summary>
    [InstalledTestProjectPlatformFact("windows")]
    public void Execute_WhenBuildingCommittedPointShadowSceneForWindows_Succeeds() {
        string repositoryRootPath = TestSourceRepositoryLocator.ResolveHelEngineRootPath();
        string sourceProjectRootPath = Path.Combine(repositoryRootPath, "test-project");
        string workspaceRootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string projectRootPath = Path.Combine(workspaceRootPath, "project");
        string outputRootPath = Path.Combine(workspaceRootPath, "output");

        try {
            CopyDirectory(sourceProjectRootPath, projectRootPath);
            using Core core = new Core(new CoreInitializationOptions {
                ContentStreamSource = new HostFileSystemContentStreamSource(projectRootPath)
            });
            ConfigureWindowsBuildForCommittedPointShadowScene(projectRootPath, outputRootPath);

            EditorProjectBootstrapContext bootstrap = EditorProjectBootstrapper.Create(Path.Combine(projectRootPath, "project.heproj"));
            EditorBuildPlatformConfigDocument platformConfig = FindPlatformConfig(
                bootstrap.BuildConfigService.TryLoadExisting(),
                "windows");
            EditorPlatformBuildSelectionModel selectionModel = bootstrap.ResolveSelectionModel("windows");
            EditorBuildQueueItemDocument queueItem = EditorBuildQueueItemDocument.Create(
                bootstrap.SceneCatalogService,
                platformConfig,
                selectionModel,
                outputRootPath);
            queueItem.SelectedSceneIds = ["point-shadow"];
            AvailablePlatformDescriptor platformDescriptor = bootstrap.ResolvePlatformDescriptor("windows");
            EditorPlatformBuildGraphRunner runner = new(
                bootstrap.ProjectRootPath,
                bootstrap.RequiredEngineVersion,
                bootstrap.ProjectName,
                bootstrap.ProjectVersion,
                Array.Empty<IAssetImporterRegistration>(),
                platformDescriptor,
                PackagedFontAssetFactory.Create(),
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider());

            EditorBuildExecutionResult result = runner.Execute(queueItem);

            Assert.True(result.Succeeded, result.Message);
        } finally {
            if (Directory.Exists(workspaceRootPath)) {
                Directory.Delete(workspaceRootPath, true);
            }
        }
    }

    /// <summary>
    /// Verifies the shared Windows build graph still succeeds when generated core includes the expanded 2D clip command stream types.
    /// </summary>
    [InstalledTestProjectPlatformFact("windows")]
    public void Execute_WhenBuildingCommittedPointShadowSceneForWindows_WithClipCommandsInGeneratedCore_Succeeds() {
        Execute_WhenBuildingCommittedPointShadowSceneForWindows_Succeeds();
    }

    /// <summary>
    /// Verifies the shared Windows build graph still succeeds after the native rounded-rect path moves to the SDF renderer.
    /// </summary>
    [InstalledTestProjectPlatformFact("windows")]
    public void Execute_WhenBuildingCommittedPointShadowSceneForWindows_WithRoundedRectSdfParity_Succeeds() {
        Execute_WhenBuildingCommittedPointShadowSceneForWindows_Succeeds();
    }

    /// <summary>
    /// Verifies project bootstrap can still resolve the installed Windows selection model when the editor runs from a git worktree copy.
    /// </summary>
    [InstalledTestProjectPlatformFact("windows")]
    public void Bootstrap_WhenRunningFromWorktreeCopy_ResolvesWindowsSelectionModel() {
        string repositoryRootPath = TestSourceRepositoryLocator.ResolveHelEngineRootPath();
        string sourceProjectRootPath = Path.Combine(repositoryRootPath, "test-project");
        string workspaceRootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        string projectRootPath = Path.Combine(workspaceRootPath, "project");

        try {
            CopyDirectory(sourceProjectRootPath, projectRootPath);

            EditorProjectBootstrapContext bootstrap = EditorProjectBootstrapper.Create(Path.Combine(projectRootPath, "project.heproj"));

            EditorPlatformBuildSelectionModel selectionModel = bootstrap.ResolveSelectionModel("windows");

            Assert.NotNull(selectionModel);
            Assert.NotEmpty(selectionModel.MaterialSchemas);
            Assert.Equal("standard-shader", selectionModel.MaterialSchemas[0].SchemaId);
            Assert.Contains(
                selectionModel.MaterialSchemas[0].Fields,
                field => field.FieldId == "use-custom-shader"
                    && field.FieldKind == PlatformMaterialFieldKind.Boolean
                    && field.DefaultValue == "false");
            Assert.DoesNotContain(
                selectionModel.MaterialSchemas[0].Fields,
                field => field.FieldId == "variant");
            Assert.Contains(
                selectionModel.MaterialSchemas[0].Fields,
                field => field.FieldId == "base-color"
                    && field.FieldKind == PlatformMaterialFieldKind.Color
                    && field.DefaultValue == "#ffffff");
        } finally {
            if (Directory.Exists(workspaceRootPath)) {
                Directory.Delete(workspaceRootPath, true);
            }
        }
    }

    /// <summary>
    /// Creates one minimal platform definition for test-only build-graph execution.
    /// </summary>
    /// <param name="platformId">Stable platform identifier.</param>
    /// <param name="platformName">Display platform name.</param>
    /// <returns>Platform definition used by the focused build-graph tests.</returns>
    static PlatformDefinition CreatePlatformDefinition(
        string platformId,
        string platformName,
        RuntimeGenerationContract runtimeGenerationContract = null) {
        return new PlatformDefinition(
            platformId,
            platformName,
            Array.Empty<PlatformBuildProfileDefinition>(),
            Array.Empty<PlatformGraphicsProfileDefinition>(),
            Array.Empty<PlatformAssetRequirementDefinition>(),
            Array.Empty<PlatformMaterialSchemaDefinition>(),
            Array.Empty<PlatformComponentSupportRule>(),
            Array.Empty<PlatformCodegenProfileDefinition>(),
            Array.Empty<PlatformStorageProfileDefinition>(),
            Array.Empty<PlatformMediaProfileDefinition>(),
            runtimeGenerationContract: runtimeGenerationContract);
    }

    /// <summary>
    /// Creates one minimal codegen profile for test-only regeneration forwarding.
    /// </summary>
    /// <param name="enableRuntimeProfiler">Whether the profile explicitly includes generic runtime profiling.</param>
    /// <returns>Codegen profile used by the focused build-graph tests.</returns>
    static PlatformCodegenProfileDefinition CreateCodegenProfile(bool enableRuntimeProfiler = false) {
        return new PlatformCodegenProfileDefinition(
            "default",
            "Default",
            "Default codegen profile",
            PlatformCodegenLanguage.Cpp,
            PlatformSerializationEndianness.LittleEndian,
            enableRuntimeProfiler
                ? [
                    new PlatformSettingDefinition(
                        PlatformCodegenSettingIds.EnabledFeatures,
                        "Enabled Runtime Features",
                        PlatformSettingKind.Text,
                        "runtime_profiler",
                        true,
                        [])
                ]
                : []);
    }

    /// <summary>
    /// Creates one serialized rigid-body component record.
    /// </summary>
    /// <param name="bodyKind">Rigid-body participation mode to encode.</param>
    /// <param name="useGravity">True when gravity should be enabled.</param>
    /// <returns>Serialized rigid-body scene record.</returns>
    static SceneComponentAssetRecord CreateRigidBodyRecord(BodyKind3D bodyKind, bool useGravity) {
        using MemoryStream stream = new MemoryStream();
        using EngineBinaryWriter writer = EngineBinaryWriter.Create(stream, EngineBinaryEndianness.LittleEndian);
        writer.WriteByte(1);
        writer.WriteInt32(8);
        writer.WriteFloat3(float3.Zero);
        writer.WriteInt32((int)bodyKind);
        writer.WriteDouble(1.0);
        writer.WriteFloat3(float3.Zero);
        writer.WriteDouble(1.0);
        writer.WriteByte(useGravity ? (byte)1 : (byte)0);
        writer.WriteDouble(0.5);
        writer.WriteInt32(10);

        return new SceneComponentAssetRecord {
            ComponentTypeId = "helengine.RigidBody3DComponent",
            ComponentIndex = 0,
            Payload = stream.ToArray()
        };
    }

    /// <summary>
    /// Creates one serialized box-collider component record.
    /// </summary>
    /// <param name="size">Full collider size to encode.</param>
    /// <param name="isTrigger">True when the collider should be encoded as a trigger.</param>
    /// <returns>Serialized box-collider scene record.</returns>
    static SceneComponentAssetRecord CreateBoxColliderRecord(float3 size, bool isTrigger) {
        using MemoryStream stream = new MemoryStream();
        using EngineBinaryWriter writer = EngineBinaryWriter.Create(stream, EngineBinaryEndianness.LittleEndian);
        writer.WriteByte(1);
        writer.WriteInt32(7);
        writer.WriteUInt16(1);
        writer.WriteUInt16(ushort.MaxValue);
        writer.WriteDouble(0.5);
        writer.WriteByte(isTrigger ? (byte)1 : (byte)0);
        writer.WriteDouble(0.0);
        writer.WriteFloat3(size);
        writer.WriteDouble(0.5);

        return new SceneComponentAssetRecord {
            ComponentTypeId = "helengine.BoxCollider3DComponent",
            ComponentIndex = 1,
            Payload = stream.ToArray()
        };
    }

    /// <summary>
    /// Finds the persisted build configuration entry for one platform id.
    /// </summary>
    /// <param name="buildConfig">Persisted build configuration document.</param>
    /// <param name="platformId">Target platform identifier.</param>
    /// <returns>Matching platform configuration when present; otherwise null.</returns>
    static EditorBuildPlatformConfigDocument FindPlatformConfig(EditorBuildConfigDocument buildConfig, string platformId) {
        if (buildConfig == null) {
            throw new ArgumentNullException(nameof(buildConfig));
        }
        if (string.IsNullOrWhiteSpace(platformId)) {
            throw new ArgumentException("Platform id must be provided.", nameof(platformId));
        }

        for (int index = 0; index < buildConfig.Platforms.Count; index++) {
            EditorBuildPlatformConfigDocument platform = buildConfig.Platforms[index];
            if (platform != null && string.Equals(platform.PlatformId, platformId, StringComparison.OrdinalIgnoreCase)) {
                return platform;
            }
        }

        throw new InvalidOperationException($"Build configuration did not define platform '{platformId}'.");
    }

    /// <summary>
    /// Rewrites the copied test-project build configuration so Windows exports only the committed point-shadow smoke scene.
    /// </summary>
    /// <param name="projectRootPath">Copied project workspace root.</param>
    /// <param name="outputRootPath">Requested build output root.</param>
    static void ConfigureWindowsBuildForCommittedPointShadowScene(string projectRootPath, string outputRootPath) {
        EditorBuildConfigService buildConfigService = new EditorBuildConfigService(projectRootPath);
        EditorBuildConfigDocument buildConfig = buildConfigService.TryLoadExisting()
            ?? throw new InvalidOperationException($"Copied project at '{projectRootPath}' did not provide a build configuration.");

        for (int index = 0; index < buildConfig.Platforms.Count; index++) {
            EditorBuildPlatformConfigDocument platform = buildConfig.Platforms[index];
            if (platform == null || !string.Equals(platform.PlatformId, "windows", StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            platform.SelectedSceneIds = ["point-shadow"];
            platform.OutputDirectoryPath = outputRootPath.Replace('\\', '/');
        }

        buildConfigService.Save(buildConfig);
    }

    /// <summary>
    /// Copies one directory tree into a target workspace while preserving the relative layout.
    /// </summary>
    /// <param name="sourceRootPath">Source directory tree to copy.</param>
    /// <param name="destinationRootPath">Destination directory tree that will receive the copy.</param>
    static void CopyDirectory(string sourceRootPath, string destinationRootPath) {
        Directory.CreateDirectory(destinationRootPath);
        string[] sourceFilePaths = Directory.GetFiles(sourceRootPath, "*", SearchOption.AllDirectories);
        Array.Sort(sourceFilePaths, StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < sourceFilePaths.Length; index++) {
            string sourceFilePath = sourceFilePaths[index];
            string relativePath = Path.GetRelativePath(sourceRootPath, sourceFilePath);
            string destinationPath = Path.Combine(destinationRootPath, relativePath);
            string destinationDirectoryPath = Path.GetDirectoryName(destinationPath)
                ?? throw new InvalidOperationException($"Unable to resolve destination directory for '{destinationPath}'.");
            Directory.CreateDirectory(destinationDirectoryPath);
            File.Copy(sourceFilePath, destinationPath, true);
        }
    }

    /// <summary>
    /// Provider that returns a fixed tool path so runner tests never touch the real submodule.
    /// </summary>
    sealed class FakeCodegenToolProvider : IEngineCodegenToolProvider {
        public string Resolve() {
            return "provider-codegen.exe";
        }
    }

    /// <summary>
    /// Captures the additional preprocessor symbols supplied to generated-core regeneration.
    /// </summary>
    sealed class RecordingGeneratedCoreRegenerationService : EditorGeneratedCoreRegenerationService {
        /// <summary>
        /// Gets the additional preprocessor symbols supplied by the build graph.
        /// </summary>
        public IReadOnlyList<string> AdditionalPreprocessorSymbols { get; private set; }

        public IReadOnlyList<string> GeneratedCoreProjectPaths { get; private set; }

        /// <summary>
        /// Gets the codegen tool path the build graph resolved through its codegen tool provider.
        /// </summary>
        public string CodegenToolPath { get; private set; }

        /// <summary>
        /// Captures regeneration inputs without launching the external codegen tool.
        /// </summary>
        public override void Regenerate(
            PlatformDefinition platformDefinition,
            PlatformCodegenProfileDefinition codegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            string generatedCoreRootPath,
            string codegenToolPath,
            IReadOnlyList<string> generatedCoreProjectPaths,
            IReadOnlyList<string> additionalPreprocessorSymbols,
            CancellationToken cancellationToken,
            string cacheRootPath = null) {
            GeneratedCoreProjectPaths = generatedCoreProjectPaths;
            AdditionalPreprocessorSymbols = additionalPreprocessorSymbols;
            CodegenToolPath = codegenToolPath;
        }
    }

    sealed class FakeEditorPlatformBuildGraphRunner : EditorPlatformBuildGraphRunner {
        public FakeEditorPlatformBuildGraphRunner()
            : base(
                Path.GetTempPath(),
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor("windows", "Windows", "builder.dll", string.Empty, true, "generated-core"),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider()) {
        }

        public string ExecutedQueueItemId { get; private set; }

        public override EditorBuildExecutionResult Execute(EditorBuildQueueItemDocument queueItem) {
            ExecutedQueueItemId = queueItem.QueueItemId;
            return EditorBuildExecutionResult.Success("Executed.");
        }
    }

    sealed class RecordingHostDebugBuildGraphRunner : EditorPlatformBuildGraphRunner {
        public RecordingHostDebugBuildGraphRunner()
            : base(
                Path.GetTempPath(),
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor("ps2", "PlayStation 2", "builder.dll", string.Empty, true, "generated-core"),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider()) {
        }

        public bool HostDebugRunnerLaunched { get; private set; }

        public EditorBuildExecutionResult InvokeFinalizeBuildExecution(
            EditorPlatformBuildSelectionModel selectionModel,
            EditorBuildQueueItemDocument queueItem,
            EditorBuildExecutionResult packageResult) {
            return FinalizeBuildExecution(selectionModel, queueItem, packageResult);
        }

        protected override EditorBuildExecutionResult LaunchHostDebugRunner(
            EditorPlatformBuildSelectionModel selectionModel,
            EditorBuildQueueItemDocument queueItem,
            string outputDirectoryPath,
            EditorBuildExecutionResult packageResult) {
            HostDebugRunnerLaunched = true;
            return EditorBuildExecutionResult.Success("Host-debug launched.");
        }
    }

    sealed class RecordingHostDebugLaunchBuildGraphRunner : EditorPlatformBuildGraphRunner {
        public RecordingHostDebugLaunchBuildGraphRunner(string nativeRepositoryRootPath)
            : base(
                Path.GetTempPath(),
                "1.0.0",
                "project",
                "1.0.0",
                Array.Empty<IAssetImporterRegistration>(),
                new AvailablePlatformDescriptor("ps2", "PlayStation 2", "builder.dll", nativeRepositoryRootPath, true, "generated-core"),
                null,
                new EditorPlatformAssetBuilderLoader(),
                new EditorGeneratedCoreRegenerationService(),
                null,
                TestGeneratedAssetGraph.CreateShaderLibrary(),
                new FakeCodegenToolProvider()) {
        }

        public string LaunchedExecutablePath { get; private set; }

        public string LaunchedArguments { get; private set; }

        public EditorBuildExecutionResult InvokeLaunchHostDebugRunner(
            EditorPlatformBuildSelectionModel selectionModel,
            EditorBuildQueueItemDocument queueItem,
            string outputDirectoryPath,
            EditorBuildExecutionResult packageResult) {
            return LaunchHostDebugRunner(selectionModel, queueItem, outputDirectoryPath, packageResult);
        }

        protected override void StartHostDebugProcess(string executablePath, string arguments) {
            LaunchedExecutablePath = executablePath;
            LaunchedArguments = arguments;
        }
    }

    /// <summary>
    /// Provides one minimal PS2 builder definition for request-construction tests.
    /// </summary>
    sealed class FakePlatformBuilder : IPlatformAssetBuilder {
        /// <summary>
        /// Initializes the fake PS2 builder metadata.
        /// </summary>
        public FakePlatformBuilder() {
            Descriptor = new(
                "test.ps2.builder",
                "1.0.0",
                "ps2",
                new("1.0.0", "999.0.0"),
                new(1, 3),
                ["ps2"],
                ["ps2"]);
            Definition = new(
                "ps2",
                "PlayStation 2",
                Array.Empty<helengine.baseplatform.Definitions.PlatformBuildProfileDefinition>(),
                Array.Empty<helengine.baseplatform.Definitions.PlatformGraphicsProfileDefinition>(),
                Array.Empty<helengine.baseplatform.Definitions.PlatformAssetRequirementDefinition>(),
                Array.Empty<helengine.baseplatform.Definitions.PlatformMaterialSchemaDefinition>(),
                Array.Empty<helengine.baseplatform.Definitions.PlatformComponentSupportRule>(),
                Array.Empty<helengine.baseplatform.Definitions.PlatformCodegenProfileDefinition>(),
                [
                    new(
                        "disc-layout",
                        "Disc Layout",
                        helengine.baseplatform.Definitions.PlatformStorageProfileKind.DiscLayout,
                        "ps2-disc-layout",
                        true)
                ],
                [
                    new(
                        "ps2-install-tree",
                        "PS2 Install Tree",
                        helengine.baseplatform.Definitions.PlatformMediaLayoutKind.InstallTree,
                        true,
                        true)
                ]);
        }

        /// <summary>
        /// Gets the fake builder descriptor returned to the loader.
        /// </summary>
        public helengine.baseplatform.Descriptors.PlatformBuilderDescriptor Descriptor { get; }

        /// <summary>
        /// Gets the fake PS2 platform definition used by the test.
        /// </summary>
        public helengine.baseplatform.Definitions.PlatformDefinition Definition { get; }

        /// <summary>
        /// Material cooking is not used by this test-only builder.
        /// </summary>
        /// <param name="request">Material translation request that is unsupported in this test.</param>
        /// <returns>This method always throws because the request-construction tests never cook materials.</returns>
        public helengine.baseplatform.Results.PlatformMaterialCookResult CookMaterial(helengine.baseplatform.Requests.PlatformMaterialCookRequest request) {
            throw new NotSupportedException("Material cooking is not used by this test builder.");
        }

        /// <summary>
        /// Returns a successful build report without mutating the request.
        /// </summary>
        public Task<helengine.baseplatform.Reporting.PlatformBuildReport> BuildAsync(
            PlatformBuildRequest request,
            helengine.baseplatform.Builders.IPlatformBuildProgressReporter progressReporter,
            helengine.baseplatform.Builders.IPlatformBuildDiagnosticReporter diagnosticReporter,
            CancellationToken cancellationToken) {
            return Task.FromResult(new helengine.baseplatform.Reporting.PlatformBuildReport(true, [], [], []));
        }
    }

    /// <summary>
    /// Writes one minimal authored scene asset for the build-graph cook regression.
    /// </summary>
    /// <param name="projectRootPath">Temporary project root path that owns the authored asset tree.</param>
    /// <param name="sceneRelativePath">Project-relative authored scene path to write.</param>
    static void WriteSceneAssetForBuildGraphRunnerTest(string projectRootPath, string sceneRelativePath, params SceneComponentAssetRecord[] components) {
        if (string.IsNullOrWhiteSpace(projectRootPath)) {
            throw new ArgumentException("Project root path must be provided.", nameof(projectRootPath));
        }
        if (string.IsNullOrWhiteSpace(sceneRelativePath)) {
            throw new ArgumentException("Scene relative path must be provided.", nameof(sceneRelativePath));
        }

        string scenePath = Path.Combine(projectRootPath, "assets", sceneRelativePath.Replace('/', Path.DirectorySeparatorChar));
        string sceneDirectoryPath = Path.GetDirectoryName(scenePath)
            ?? throw new InvalidOperationException("Scene directory path could not be resolved.");
        Directory.CreateDirectory(sceneDirectoryPath);

        SceneAsset sceneAsset = new() {
            Id = sceneRelativePath,
            AuthoringAssetId = BuildTestAuthoringAssetId(sceneRelativePath),
            AssetReferences = Array.Empty<SceneAssetReference>(),
            RootEntities = [
                new SceneEntityAsset {
                    Id = 1u,
                    Name = "Root",
                    LocalPosition = float3.Zero,
                    LocalScale = float3.One,
                    LocalOrientation = float4.Identity,
                    Components = components ?? Array.Empty<SceneComponentAssetRecord>(),
                    Children = Array.Empty<SceneEntityAsset>()
                }
            ]
        };

        using FileStream stream = new(scenePath, FileMode.Create, FileAccess.Write, FileShare.None);
        AssetSerializer.Serialize(stream, sceneAsset);
    }

    /// <summary>
    /// Builds the deterministic lowercase embedded identity used by current-format native scene fixtures.
    /// </summary>
    /// <param name="relativePath">Stable project-relative fixture path.</param>
    /// <returns>Lowercase 32-character identity derived from the fixture path.</returns>
    static string BuildTestAuthoringAssetId(string relativePath) {
        byte[] hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(relativePath));
        return Convert.ToHexString(hash)[..32].ToLowerInvariant();
    }

    /// <summary>
    /// Writes one minimal cooked scene asset to the supplied absolute output path for scene-discovery path regressions.
    /// </summary>
    /// <param name="cookedScenePath">Absolute cooked scene asset path to create.</param>
    /// <param name="sceneId">Stable scene id stamped into the serialized asset.</param>
    static void WriteCookedSceneAssetForBuildGraphRunnerTest(string cookedScenePath, string sceneId, params string[] componentTypeIds) {
        if (string.IsNullOrWhiteSpace(cookedScenePath)) {
            throw new ArgumentException("Cooked scene path must be provided.", nameof(cookedScenePath));
        }
        if (string.IsNullOrWhiteSpace(sceneId)) {
            throw new ArgumentException("Scene id must be provided.", nameof(sceneId));
        }

        string sceneDirectoryPath = Path.GetDirectoryName(cookedScenePath)
            ?? throw new InvalidOperationException("Cooked scene directory path could not be resolved.");
        Directory.CreateDirectory(sceneDirectoryPath);

        List<SceneComponentAssetRecord> componentRecords = new List<SceneComponentAssetRecord>();
        if (componentTypeIds != null) {
            for (int index = 0; index < componentTypeIds.Length; index++) {
                string componentTypeId = componentTypeIds[index];
                if (string.IsNullOrWhiteSpace(componentTypeId)) {
                    continue;
                }

                componentRecords.Add(new SceneComponentAssetRecord {
                    ComponentTypeId = componentTypeId,
                    ComponentIndex = (ushort)index,
                    Payload = Array.Empty<byte>()
                });
            }
        }

        SceneAsset sceneAsset = new() {
            Id = sceneId,
            AssetReferences = Array.Empty<SceneAssetReference>(),
            RootEntities = [
                new SceneEntityAsset {
                    Id = 1u,
                    Name = "Root",
                    LocalPosition = float3.Zero,
                    LocalScale = float3.One,
                    LocalOrientation = float4.Identity,
                    Components = componentRecords.ToArray(),
                    Children = Array.Empty<SceneEntityAsset>()
                }
            ]
        };

        using FileStream stream = new(cookedScenePath, FileMode.Create, FileAccess.Write, FileShare.None);
        AssetSerializer.Serialize(stream, sceneAsset);
    }

    /// <summary>
    /// Ensures targeted shader-backend registration only loads the requested platform builder instead of every installed builder.
    /// </summary>
    [Fact]
    public void RegisterShaderBackends_for_target_platform_loads_only_requested_builder() {
        TestEditorPlatformAssetBuilderLoader builderLoader = new(new Dictionary<string, IPlatformAssetBuilder> {
            ["ds.builder.dll"] = new TestShaderBackendContributorPlatformAssetBuilder("ds", ShaderCompileTarget.Vulkan),
            ["gamecube.builder.dll"] = new TestShaderBackendContributorPlatformAssetBuilder("gamecube", ShaderCompileTarget.Metal)
        });
        EditorPlatformCatalogService catalogService = new(
            [
                new AvailablePlatformDescriptor("ds", "Nintendo DS", "ds.builder.dll"),
                new AvailablePlatformDescriptor("gamecube", "Nintendo GameCube", "gamecube.builder.dll")
            ],
            builderLoader);
        ShaderBackendRegistry shaderBackendRegistry = new();

        catalogService.RegisterShaderBackends(shaderBackendRegistry, "gamecube");

        Assert.Equal(["gamecube.builder.dll"], builderLoader.LoadedAssemblyPaths);
        Assert.True(shaderBackendRegistry.ContainsTarget(ShaderCompileTarget.Metal));
        Assert.False(shaderBackendRegistry.ContainsTarget(ShaderCompileTarget.Vulkan));
    }

    sealed class HostDebugPlatformBuilder : IPlatformAssetBuilder {
        public HostDebugPlatformBuilder() {
            Descriptor = new(
                "test.ps2.hostdebug.builder",
                "1.0.0",
                "ps2",
                new("1.0.0", "999.0.0"),
                new(1, 3),
                ["ps2"],
                ["ps2"]);
            Definition = new(
                "ps2",
                "PlayStation 2",
                Array.Empty<PlatformBuildProfileDefinition>(),
                Array.Empty<PlatformGraphicsProfileDefinition>(),
                Array.Empty<PlatformAssetRequirementDefinition>(),
                Array.Empty<PlatformMaterialSchemaDefinition>(),
                Array.Empty<PlatformComponentSupportRule>(),
                Array.Empty<PlatformCodegenProfileDefinition>(),
                Array.Empty<PlatformStorageProfileDefinition>(),
                Array.Empty<PlatformMediaProfileDefinition>(),
                null,
                new PlatformHostDebugCapability(
                    true,
                    PlatformHostDebugRunnerKind.NativeExecutable,
                    true,
                    true,
                    false,
                    "ps2-host-debugger"));
        }

        public helengine.baseplatform.Descriptors.PlatformBuilderDescriptor Descriptor { get; }

        public PlatformDefinition Definition { get; }

        public helengine.baseplatform.Results.PlatformMaterialCookResult CookMaterial(PlatformMaterialCookRequest request) {
            throw new NotSupportedException("Material cooking is not used by this test builder.");
        }

        public Task<helengine.baseplatform.Reporting.PlatformBuildReport> BuildAsync(
            PlatformBuildRequest request,
            IPlatformBuildProgressReporter progressReporter,
            IPlatformBuildDiagnosticReporter diagnosticReporter,
            CancellationToken cancellationToken) {
            return Task.FromResult(new helengine.baseplatform.Reporting.PlatformBuildReport(true, [], [], []));
        }
    }

    /// <summary>
    /// Provides one minimal PS2 builder definition for manifest-resolution tests.
    /// </summary>
    sealed class FakePs2PlatformBuilder : IPlatformAssetBuilder {
        /// <summary>
        /// Initializes the fake PS2 builder metadata.
        /// </summary>
        public FakePs2PlatformBuilder() {
            Descriptor = new(
                "test.ps2.builder",
                "1.0.0",
                "ps2",
                new("1.0.0", "999.0.0"),
                new(1, 3),
                ["ps2"],
                ["ps2"]);
            Definition = new(
                "ps2",
                "PlayStation 2",
                [
                    new PlatformBuildProfileDefinition(
                        "ps2-default",
                        "PS2 Default",
                        "PS2 player build",
                        "ps2-standard-forward",
                        "default",
                        [
                            new PlatformSettingDefinition(
                                "texture-scale-percent",
                                "Texture scale %",
                                PlatformSettingKind.Text,
                                "100",
                                true,
                                [])
                        ])
                ],
                [
                    new PlatformGraphicsProfileDefinition(
                        "ps2-standard-forward",
                        "PS2 Standard Forward",
                        "Default PS2 forward renderer",
                        [
                            new PlatformSettingDefinition(
                                "default-width",
                                "Default width",
                                PlatformSettingKind.Text,
                                "640",
                                true,
                                []),
                            new PlatformSettingDefinition(
                                "default-height",
                                "Default height",
                                PlatformSettingKind.Text,
                                "448",
                                true,
                                []),
                            new PlatformSettingDefinition(
                                "vsync-enabled",
                                "VSync",
                                PlatformSettingKind.Boolean,
                                "true",
                                true,
                                []),
                            new PlatformSettingDefinition(
                                "fullscreen-enabled",
                                "Fullscreen",
                                PlatformSettingKind.Boolean,
                                "false",
                                true,
                                []),
                            new PlatformSettingDefinition(
                                "depth-handler-mode",
                                "Depth Handler Mode",
                                PlatformSettingKind.Choice,
                                "hardware",
                                true,
                                ["hardware", "software"])
                        ])
                ],
                [],
                [],
                [
                    new PlatformCodegenProfileDefinition(
                        "default",
                        "Default",
                        "Default codegen profile",
                        PlatformCodegenLanguage.Cpp,
                        PlatformSerializationEndianness.LittleEndian,
                        [
                            new PlatformSettingDefinition(
                                "write-conversion-report",
                                "Write Conversion Report",
                                PlatformSettingKind.Boolean,
                                "true",
                                true,
                                [])
                        ])
                ],
                [
                    new PlatformStorageProfileDefinition(
                        "disc-layout",
                        "Disc Layout",
                        PlatformStorageProfileKind.DiscLayout,
                        "ps2-disc-layout",
                        true)
                ],
                [
                    new PlatformMediaProfileDefinition(
                        "ps2-install-tree",
                        "PS2 Install Tree",
                        PlatformMediaLayoutKind.InstallTree,
                        true,
                        true)
                ]);
        }

        /// <summary>
        /// Gets the fake builder descriptor returned to the loader.
        /// </summary>
        public helengine.baseplatform.Descriptors.PlatformBuilderDescriptor Descriptor { get; }

        /// <summary>
        /// Gets the fake PS2 platform definition used by the test.
        /// </summary>
        public PlatformDefinition Definition { get; }

        /// <summary>
        /// Material cooking is not used by this test-only builder.
        /// </summary>
        /// <param name="request">Material translation request that is unsupported in this test.</param>
        /// <returns>This method always throws because the request-construction tests never cook materials.</returns>
        public helengine.baseplatform.Results.PlatformMaterialCookResult CookMaterial(helengine.baseplatform.Requests.PlatformMaterialCookRequest request) {
            throw new NotSupportedException("Material cooking is not used by this test builder.");
        }

        /// <summary>
        /// Returns a successful build report without mutating the request.
        /// </summary>
        public Task<helengine.baseplatform.Reporting.PlatformBuildReport> BuildAsync(
            PlatformBuildRequest request,
            helengine.baseplatform.Builders.IPlatformBuildProgressReporter progressReporter,
            helengine.baseplatform.Builders.IPlatformBuildDiagnosticReporter diagnosticReporter,
            CancellationToken cancellationToken) {
            return Task.FromResult(new helengine.baseplatform.Reporting.PlatformBuildReport(true, [], [], []));
        }
    }
}

