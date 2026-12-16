using helengine.baseplatform.Builders;
using helengine.baseplatform.Definitions;
using helengine.baseplatform.Requests;
using helengine.editor.tests.testing;
using helengine.platforms;

namespace helengine.editor.tests.managers.project;

/// <summary>
/// Verifies full builds for platforms whose codegen options do not enable scene code modules.
/// </summary>
[Collection(EditorBuildCacheEnvironmentCollection.Name)]
public sealed class EditorPlatformBuildGraphRunnerStaticCodeModuleTests : IDisposable {
    /// <summary>
    /// Assembly path under which the test builder loader serves the recording builder.
    /// </summary>
    const string BuilderAssemblyPath = "static-modules-builder.dll";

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
    /// Original workspace root inherited by the test process.
    /// </summary>
    readonly string OriginalWorkspaceRoot = Environment.GetEnvironmentVariable("HELENGINE_BUILD_WORKSPACE_ROOT");

    /// <summary>
    /// Test-owned scratch root holding the authored project and the build workspaces; deleted in <see cref="Dispose"/>.
    /// </summary>
    readonly string RootPath;

    /// <summary>
    /// Authored project root containing the single test scene.
    /// </summary>
    readonly string ProjectRootPath;

    /// <summary>
    /// Creates the scratch project with one material-free scene and routes build workspaces beneath the scratch root.
    /// </summary>
    public EditorPlatformBuildGraphRunnerStaticCodeModuleTests() {
        RootPath = Path.Combine(Path.GetTempPath(), "helengine-build-graph-runner-tests", Guid.NewGuid().ToString("N"));
        ProjectRootPath = Path.Combine(RootPath, "project");
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_CACHE_ROOT", null);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_CONFIGURATION", null);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_PROFILE", null);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_WORKSPACE_ROOT", Path.Combine(RootPath, "workspaces"));
        WriteSceneAsset(ProjectRootPath, "Scenes/MainMenu.helen");
        ShaderBackendRegistry shaderBackendRegistry = new ShaderBackendRegistry();
        shaderBackendRegistry.Register(new helengine.directx11.DirectX11ShaderBackend());
    }

    /// <summary>
    /// Restores the environment and deletes the scratch root.
    /// </summary>
    public void Dispose() {
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_CACHE_ROOT", OriginalCacheRoot);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_CONFIGURATION", OriginalConfiguration);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_PROFILE", OriginalProfile);
        Environment.SetEnvironmentVariable("HELENGINE_BUILD_WORKSPACE_ROOT", OriginalWorkspaceRoot);
        if (Directory.Exists(RootPath)) {
            Directory.Delete(RootPath, true);
        }
    }

    /// <summary>
    /// A platform whose codegen options leave scene code modules off keeps its feature decisions inline in the generated
    /// config, so the full build must pass the code step and package without asking the converter for a combined feature manifest.
    /// The fixed codegen provider points at a non-existent tool, so any combined-manifest request fails the build.
    /// </summary>
    [Fact]
    public void Execute_WhenSceneCodeModulesAreDisabled_PackagesWithoutCombinedFeatureManifest() {
        RecordingPlayPlatformAssetBuilder builder = new(PlatformPlayerCapability.CreateUnsupported());
        Assert.False(builder.Definition.RuntimeGenerationContract.SupportsSceneCodeModules);
        EditorPlatformBuildGraphRunner runner = new(
            ProjectRootPath,
            "1.0.0",
            "project",
            "1.0.0",
            Array.Empty<IAssetImporterRegistration>(),
            new AvailablePlatformDescriptor("windows", "Windows", BuilderAssemblyPath, string.Empty, true, "generated-core"),
            PackagedFontAssetFactory.Create(),
            new TestEditorPlatformAssetBuilderLoader(new Dictionary<string, IPlatformAssetBuilder> {
                [BuilderAssemblyPath] = builder
            }),
            new SkippingGeneratedCoreRegenerationService(),
            null,
            TestGeneratedAssetGraph.CreateShaderLibrary(),
            new FixedCodegenToolProvider());

        EditorBuildExecutionResult result = runner.Execute(new EditorBuildQueueItemDocument {
            QueueItemId = "static-modules",
            PlatformId = "windows",
            OutputDirectoryPath = Path.Combine(RootPath, "output"),
            SelectedSceneIds = ["MainMenu"],
            SelectedBuildProfileId = "debug",
            SelectedBuildOptionValues = new Dictionary<string, string>(),
            SelectedGraphicsOptionValues = new Dictionary<string, string>(),
            SelectedCodegenOptionValues = new Dictionary<string, string> { ["scene-code-modules"] = "false" }
        });

        Assert.True(result.Succeeded, result.Message);
        PlatformBuildRequest request = Assert.Single(builder.Requests);
        Assert.Equal(PlatformBuildExecutionScope.Full, request.ExecutionScope);
    }

    /// <summary>
    /// Writes one material-free authored scene with a single root entity.
    /// </summary>
    /// <param name="projectRootPath">Authored project root.</param>
    /// <param name="sceneRelativePath">Scene path relative to the project's assets folder.</param>
    static void WriteSceneAsset(string projectRootPath, string sceneRelativePath) {
        string scenePath = Path.Combine(projectRootPath, "assets", sceneRelativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(scenePath));
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sceneRelativePath));
        SceneAsset sceneAsset = new() {
            Id = sceneRelativePath,
            AuthoringAssetId = Convert.ToHexString(hash)[..32].ToLowerInvariant(),
            AssetReferences = Array.Empty<SceneAssetReference>(),
            RootEntities = [
                new SceneEntityAsset {
                    Id = 1u,
                    Name = "Root",
                    LocalPosition = float3.Zero,
                    LocalScale = float3.One,
                    LocalOrientation = float4.Identity,
                    Components = Array.Empty<SceneComponentAssetRecord>(),
                    Children = Array.Empty<SceneEntityAsset>()
                }
            ]
        };

        using FileStream stream = new(scenePath, FileMode.Create, FileAccess.Write, FileShare.None);
        AssetSerializer.Serialize(stream, sceneAsset);
    }

    /// <summary>
    /// Regeneration service that leaves the generated-core root empty instead of launching the external converter.
    /// </summary>
    sealed class SkippingGeneratedCoreRegenerationService : EditorGeneratedCoreRegenerationService {
        /// <summary>
        /// Creates the generated-core root without converting any project.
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
            Directory.CreateDirectory(generatedCoreRootPath);
        }
    }
}
