using helengine;
using helengine.baseplatform.Builders;
using helengine.baseplatform.Definitions;
using helengine.baseplatform.Descriptors;
using helengine.baseplatform.Manifest;
using helengine.baseplatform.Paths;
using helengine.baseplatform.Profiles;
using helengine.baseplatform.Reporting;
using helengine.baseplatform.Requests;
using helengine.baseplatform.Targets;
using helengine.files;
using helengine.platforms;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace helengine.editor {
    /// <summary>
    /// Executes the shared editor-owned build graph for one queued platform build item.
    /// </summary>
    public class EditorPlatformBuildGraphRunner {
        readonly string ProjectRootPath;
        readonly string RequiredEngineVersion;
        readonly string ProjectId;
        readonly string ProjectVersion;
        readonly IReadOnlyList<IAssetImporterRegistration> Importers;
        readonly AvailablePlatformDescriptor PlatformDescriptor;
        readonly FontAsset DefaultFontAsset;
        readonly EditorPlatformAssetBuilderLoader BuilderLoader;
        readonly EditorGeneratedCoreRegenerationService GeneratedCoreRegenerationService;
        readonly EditorGeneratedBootScenePreparationService GeneratedBootScenePreparationService;
        readonly EditorPlatformBuildGraphWorkspaceFactory WorkspaceFactory;
        readonly EditorPlatformAssetCookService AssetCookService;
        readonly EditorPhysics3DCodegenFeatureSymbolService Physics3DCodegenFeatureSymbolService;
        readonly EditorRuntimeFeatureManifestService RuntimeFeatureManifestService;
        readonly EditorRuntimeFeatureManifestValidationService RuntimeFeatureManifestValidationService;
        readonly EditorRuntimeFeatureManifestReportWriter RuntimeFeatureManifestReportWriter;
        readonly EditorCodeModuleManifestService CodeModuleManifestService;
        readonly EditorPlatformCodeCookService CodeCookService;
        readonly EditorPlatformLayoutPlanService LayoutPlanService;
        readonly EditorPlatformContainerWriter ContainerWriter;
        readonly EditorPlatformArtifactVariantResolver ArtifactVariantResolver;
        readonly IScriptTypeResolver ScriptTypeResolver;
        readonly EditorBuiltInShaderAssetLibrary BuiltInShaderAssetLibrary;
        /// <summary>Retains the CLI's pre-registration SDK snapshot; direct graph callers capture at execution entry.</summary>
        readonly PlatformCookContext InitialCookContext;

        /// <summary>
        /// Resolves the engine's own codegen executable for core regeneration and project module compilation.
        /// </summary>
        readonly IEngineCodegenToolProvider CodegenToolProvider;

        /// <summary>
        /// Constant queue item id for editor Play cooks; together with the stable-execution-root workspace it keeps every
        /// Play cook for one platform and profile in the same workspace, so builder fingerprints and staged content persist.
        /// </summary>
        const string PlayWorkspaceQueueItemId = "play";

        /// <summary>
        /// Initializes one build-graph runner for the supplied project and platform descriptor.
        /// </summary>
        /// <param name="projectRootPath">Absolute or relative source project root path.</param>
        /// <param name="requiredEngineVersion">Exact engine version required by the current project build.</param>
        /// <param name="projectId">Stable project identifier reported to builders.</param>
        /// <param name="projectVersion">Human-visible project version reported to builders.</param>
        /// <param name="importers">Importer registrations supplied by the editor host.</param>
        /// <param name="platformDescriptor">Installed platform descriptor selected for execution.</param>
        /// <param name="defaultFontAsset">Default font asset packaged for player builds.</param>
        /// <param name="builderLoader">Builder loader used to hydrate platform asset builders.</param>
        /// <param name="generatedCoreRegenerationService">Generated-core regeneration service used during codegen.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        /// <param name="codegenToolProvider">Provider that resolves the engine's own codegen executable.</param>
        public EditorPlatformBuildGraphRunner(
            string projectRootPath,
            string requiredEngineVersion,
            string projectId,
            string projectVersion,
            IReadOnlyList<IAssetImporterRegistration> importers,
            AvailablePlatformDescriptor platformDescriptor,
            FontAsset defaultFontAsset,
            EditorPlatformAssetBuilderLoader builderLoader,
            EditorGeneratedCoreRegenerationService generatedCoreRegenerationService,
            IScriptTypeResolver scriptTypeResolver,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary,
            IEngineCodegenToolProvider codegenToolProvider,
            PlatformCookContext cookContext = null)
            : this(
                projectRootPath,
                requiredEngineVersion,
                projectId,
                projectVersion,
                importers,
                platformDescriptor,
                defaultFontAsset,
                builderLoader,
                generatedCoreRegenerationService,
                null,
                null,
                scriptTypeResolver,
                builtInShaderAssetLibrary,
                codegenToolProvider,
                cookContext) {
        }

        internal EditorPlatformBuildGraphRunner(
            string projectRootPath,
            string requiredEngineVersion,
            string projectId,
            string projectVersion,
            IReadOnlyList<IAssetImporterRegistration> importers,
            AvailablePlatformDescriptor platformDescriptor,
            FontAsset defaultFontAsset,
            EditorPlatformAssetBuilderLoader builderLoader,
            EditorGeneratedCoreRegenerationService generatedCoreRegenerationService,
            EditorPlatformBuildGraphWorkspaceFactory workspaceFactory,
            EditorRuntimeFeatureManifestService runtimeFeatureManifestService,
            IScriptTypeResolver scriptTypeResolver,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary,
            IEngineCodegenToolProvider codegenToolProvider,
            PlatformCookContext cookContext = null) {
            ProjectRootPath = projectRootPath ?? throw new ArgumentNullException(nameof(projectRootPath));
            RequiredEngineVersion = requiredEngineVersion ?? throw new ArgumentNullException(nameof(requiredEngineVersion));
            ProjectId = projectId ?? throw new ArgumentNullException(nameof(projectId));
            ProjectVersion = projectVersion ?? throw new ArgumentNullException(nameof(projectVersion));
            Importers = importers ?? throw new ArgumentNullException(nameof(importers));
            PlatformDescriptor = platformDescriptor ?? throw new ArgumentNullException(nameof(platformDescriptor));
            DefaultFontAsset = defaultFontAsset;
            BuilderLoader = builderLoader ?? throw new ArgumentNullException(nameof(builderLoader));
            GeneratedCoreRegenerationService = generatedCoreRegenerationService ?? throw new ArgumentNullException(nameof(generatedCoreRegenerationService));
            GeneratedBootScenePreparationService = new EditorGeneratedBootScenePreparationService(ProjectRootPath);
            WorkspaceFactory = workspaceFactory ?? new EditorPlatformBuildGraphWorkspaceFactory(ProjectRootPath);
            AssetCookService = new EditorPlatformAssetCookService(
                ProjectRootPath,
                RequiredEngineVersion,
                ProjectId,
                ProjectVersion,
                Importers,
                DefaultFontAsset,
                scriptTypeResolver,
                null,
                builtInShaderAssetLibrary);
            Physics3DCodegenFeatureSymbolService = new EditorPhysics3DCodegenFeatureSymbolService(ProjectRootPath);
            RuntimeFeatureManifestService = runtimeFeatureManifestService ?? new EditorRuntimeFeatureManifestService([
                new EditorPhysics3DRuntimeFeatureRequirementCollector(ProjectRootPath),
                new EditorRuntimeFeatureCodeRequirementDiscoveryService(scriptTypeResolver)
            ]);
            RuntimeFeatureManifestValidationService = new EditorRuntimeFeatureManifestValidationService();
            RuntimeFeatureManifestReportWriter = new EditorRuntimeFeatureManifestReportWriter();
            CodeModuleManifestService = new EditorCodeModuleManifestService(ProjectRootPath);
            CodeCookService = new EditorPlatformCodeCookService(ProjectRootPath);
            LayoutPlanService = new EditorPlatformLayoutPlanService();
            ContainerWriter = new EditorPlatformContainerWriter();
            ArtifactVariantResolver = new EditorPlatformArtifactVariantResolver();
            ScriptTypeResolver = scriptTypeResolver;
            BuiltInShaderAssetLibrary = builtInShaderAssetLibrary ?? throw new ArgumentNullException(nameof(builtInShaderAssetLibrary));
            CodegenToolProvider = codegenToolProvider ?? throw new ArgumentNullException(nameof(codegenToolProvider));
            InitialCookContext = cookContext;
        }

        /// <summary>
        /// Executes the shared build graph for one queue item.
        /// </summary>
        public virtual EditorBuildExecutionResult Execute(EditorBuildQueueItemDocument queueItem) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }

            IPlatformAssetBuilder builder = BuilderLoader.Load(PlatformDescriptor.BuilderAssemblyPath);
            using EditorPlatformCookSession cookSession = EditorPlatformCookSession.Create(builder, BuiltInShaderAssetLibrary, InitialCookContext);
            PlatformSettingsConfiguration runtimeSettings = EditorRuntimeSettingsAuthoringService.Load(ProjectRootPath, builder.Definition);
            queueItem.RuntimeSettingsFingerprint = Convert.ToHexString(SHA256.HashData(PlatformSettingsSerializer.WriteBytes(runtimeSettings)));
            EditorPlatformBuildSelectionModel selectionModel = EditorPlatformBuildSelectionModel.From(builder.Definition);
            PlatformBuildProfileDefinition previousBuildProfile = selectionModel.TryResolveBuildProfileExact(queueItem.SelectedBuildProfileId);
            PlatformBuildProfileDefinition selectedBuildProfile = EditorBuildProfileDefaultResolver.ResolveBuildProfile(
                selectionModel,
                queueItem.SelectedBuildProfileId,
                queueItem.DebugBuild);
            string selectedBuildProfileId = selectedBuildProfile?.ProfileId ?? ResolveSelectedBuildProfileId(queueItem, selectionModel);
            string selectedGraphicsProfileId = ResolveSelectedGraphicsProfileId(queueItem, selectedBuildProfileId, selectionModel);
            string selectedCodegenProfileId = ResolveSelectedCodegenProfileId(queueItem, selectedBuildProfileId, selectionModel);
            string selectedStorageProfileId = ResolveSelectedStorageProfileId(queueItem, selectionModel);
            string selectedMediaProfileId = ResolveSelectedMediaProfileId(queueItem, selectionModel);
            PlatformStorageProfileDefinition selectedStorageProfile = selectionModel.ResolveStorageProfile(selectedStorageProfileId);
            PlatformMediaProfileDefinition selectedMediaProfile = selectionModel.ResolveMediaProfile(selectedMediaProfileId);
            PlatformCodegenProfileDefinition selectedCodegenProfile = selectionModel.ResolveCodegenProfile(selectedCodegenProfileId);
            Dictionary<string, string> effectiveCodegenOptionValues = EditorBuildProfileDefaultResolver.CreateEffectiveCodegenOptionValues(
                queueItem.SelectedCodegenOptionValues,
                selectedCodegenProfile,
                previousBuildProfile,
                selectedBuildProfile);
            EditorBuildNumericPolicyResolver.Apply(queueItem, selectedCodegenProfile, effectiveCodegenOptionValues);
            EditorPlatformBuildGraphWorkspace workspace = WorkspaceFactory.Create(
                PlatformDescriptor.Id,
                selectedBuildProfileId,
                queueItem.QueueItemId);

            ResetExecutionDirectories(
                workspace.ExecutionRootPath,
                workspace.GeneratedCoreRootPath,
                workspace.CookRootPath,
                workspace.PackageRootPath,
                workspace.BuilderWorkingRootPath);
            Directory.CreateDirectory(workspace.CodeRootPath);
            Directory.CreateDirectory(workspace.VariantRootPath);
            Directory.CreateDirectory(workspace.LayoutRootPath);
            Directory.CreateDirectory(workspace.LogsRootPath);
            WritePhaseMarker(workspace, "workspace-ready");

            Dictionary<string, string> temporaryGeneratedScenePathOverrides = PrepareTemporaryGeneratedScenePathOverrides(queueItem);
            WritePhaseMarker(workspace, "boot-scene-prepared");
            bool sceneCodeModules = builder.Definition.RuntimeGenerationContract.SupportsSceneCodeModules &&
                effectiveCodegenOptionValues.TryGetValue("scene-code-modules", out string sceneModulesOption) &&
                bool.TryParse(sceneModulesOption, out bool sceneModulesEnabled) && sceneModulesEnabled;
            if (sceneCodeModules) EditorSceneCodeModuleSourcePlanWriter.ValidateCodegenPolicy(effectiveCodegenOptionValues);
            RunRegenerateCore(builder.Definition, selectedCodegenProfile, effectiveCodegenOptionValues, queueItem, workspace);
            WritePhaseMarker(workspace, "generated-core-ready");
            PlatformBuildManifest cookedManifest;
            try {
                cookedManifest = RunCookAssets(
                    builder,
                    builder.Definition,
                    selectedBuildProfileId,
                    selectedGraphicsProfileId,
                    queueItem,
                    workspace,
                    temporaryGeneratedScenePathOverrides,
                    cookSession);
            } finally {
                DeleteTemporaryGeneratedSceneOverrides(temporaryGeneratedScenePathOverrides);
            }
            WritePhaseMarker(workspace, "assets-cooked");
            PlatformBuildCodeModule[] codeModules = RunCompileCode(cookedManifest, builder.Definition, selectedCodegenProfile, selectedStorageProfile, effectiveCodegenOptionValues, queueItem, workspace);
            WritePhaseMarker(workspace, "code-compiled");
            CopySceneReferencedRuntimeModuleSourcesIntoGeneratedCore(cookedManifest, codeModules, workspace.GeneratedCoreRootPath, workspace.CodeRootPath, workspace.ExecutionRootPath);
            EmitGeneratedRuntimeComponentDeserializersForCookedScenes(
                cookedManifest,
                workspace.GeneratedCoreRootPath,
                workspace.ExecutionRootPath,
                builder.Definition,
                selectedBuildProfile,
                selectedCodegenProfile,
                effectiveCodegenOptionValues);
            if (sceneCodeModules) {
                WriteSceneCodeModuleSourcePlan(
                    cookedManifest, workspace.GeneratedCoreRootPath, workspace.CodeRootPath, workspace.ExecutionRootPath,
                    codeModules.Select(module => module.ModuleId).ToArray(), builder.Definition,
                    EditorGeneratedCoreRegenerationService.UsesCompactNativeExceptionMessages(selectedBuildProfile, selectedCodegenProfile, effectiveCodegenOptionValues),
                    EditorGeneratedCoreRegenerationService.UsesNativeExceptions(selectedBuildProfile, selectedCodegenProfile, effectiveCodegenOptionValues));
            }
            // Only the scene-code-modules generated config keeps feature definitions in a separate header the combined producer
            // can rewrite; every other config carries its feature defines inline and the producer rejects it.
            if (sceneCodeModules) CodeCookService.WriteCombinedFeatureManifest(CodegenToolProvider.Resolve(), workspace.GeneratedCoreRootPath);
            EditorGeneratedCoreRegenerationService.WriteGeneratedCoreTranslationUnit(workspace.GeneratedCoreRootPath);
            cookedManifest = ReplaceCodeModules(cookedManifest, codeModules);
            cookedManifest = ApplyRuntimeFeatureManifest(cookedManifest);
            ValidateAndWriteRuntimeFeatureManifest(cookedManifest, effectiveCodegenOptionValues, workspace);
            WritePhaseMarker(workspace, "generated-core-finalized");
            cookedManifest = RunResolveVariants(cookedManifest, workspace);
            WritePhaseMarker(workspace, "variants-resolved");
            cookedManifest = RunLayoutMedia(cookedManifest, selectedStorageProfile, selectedMediaProfile, workspace);
            WritePhaseMarker(workspace, "media-laid-out");
            cookedManifest.PlatformSettingsConfiguration = runtimeSettings;
            PlatformSettingsState initialSettings = runtimeSettings.GetPreset(runtimeSettings.InitialPresetId).Values;
            cookedManifest.ShadowsEnabled = !initialSettings.Contains(CommonPlatformRuntimeSettings.ShadowsEnabled)
                || initialSettings.GetValue(CommonPlatformRuntimeSettings.ShadowsEnabled).Boolean;
            WriteRuntimeNativeManifestSources(cookedManifest, workspace.GeneratedCoreRootPath);
            RunWriteContainers(cookedManifest, selectedStorageProfile, selectedMediaProfile, workspace,
                builder.Definition.RuntimeGenerationContract.SupportsSceneCodeModules);
            WritePhaseMarker(workspace, "containers-written");

            EditorBuildExecutionResult packageResult = RunPackagePlatform(
                builder,
                queueItem,
                workspace,
                cookedManifest,
                builder.Definition,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                selectedCodegenProfileId,
                effectiveCodegenOptionValues,
                selectedMediaProfileId,
                selectedStorageProfileId,
                cookSession.Context);
            WritePhaseMarker(workspace, "platform-packaged");
            return FinalizeBuildExecution(selectionModel, queueItem, packageResult);
        }

        /// <summary>
        /// Cooks the queue item's scenes for editor Play: assets only, with no core regeneration, code compilation or native build.
        /// The cook runs in a stable per-platform/profile workspace whose builder working root (fingerprints and staged content)
        /// survives between Play sessions, and the platform builder is asked to package with
        /// <see cref="PlatformBuildExecutionScope.AssetsOnly"/>.
        /// </summary>
        /// <param name="queueItem">Queued build item describing the scenes and profiles to cook.</param>
        /// <returns>
        /// The staged content root and startup scene for the desktop player, or a failure when the platform does not support
        /// Play or the builder reports a failed package.
        /// </returns>
        public virtual EditorPlayCookResult ExecuteAssetsOnly(EditorBuildQueueItemDocument queueItem) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }

            IPlatformAssetBuilder builder = BuilderLoader.Load(PlatformDescriptor.BuilderAssemblyPath);
            using EditorPlatformCookSession cookSession = EditorPlatformCookSession.Create(builder, BuiltInShaderAssetLibrary, InitialCookContext);
            PlatformSettingsConfiguration runtimeSettings = EditorRuntimeSettingsAuthoringService.Load(ProjectRootPath, builder.Definition);
            queueItem.RuntimeSettingsFingerprint = Convert.ToHexString(SHA256.HashData(PlatformSettingsSerializer.WriteBytes(runtimeSettings)));
            PlatformPlayerCapability playerCapability = builder.Definition.PlayerCapability;
            if (!playerCapability.SupportsPlay) {
                return EditorPlayCookResult.Failure($"Platform '{PlatformDescriptor.Id}' does not support Play.");
            }

            EditorPlatformBuildSelectionModel selectionModel = EditorPlatformBuildSelectionModel.From(builder.Definition);
            PlatformBuildProfileDefinition previousBuildProfile = selectionModel.TryResolveBuildProfileExact(queueItem.SelectedBuildProfileId);
            PlatformBuildProfileDefinition selectedBuildProfile = EditorBuildProfileDefaultResolver.ResolveBuildProfile(
                selectionModel,
                queueItem.SelectedBuildProfileId,
                queueItem.DebugBuild);
            string selectedBuildProfileId = selectedBuildProfile?.ProfileId ?? ResolveSelectedBuildProfileId(queueItem, selectionModel);
            string selectedGraphicsProfileId = ResolveSelectedGraphicsProfileId(queueItem, selectedBuildProfileId, selectionModel);
            string selectedCodegenProfileId = ResolveSelectedCodegenProfileId(queueItem, selectedBuildProfileId, selectionModel);
            string selectedStorageProfileId = ResolveSelectedStorageProfileId(queueItem, selectionModel);
            string selectedMediaProfileId = ResolveSelectedMediaProfileId(queueItem, selectionModel);
            PlatformStorageProfileDefinition selectedStorageProfile = selectionModel.ResolveStorageProfile(selectedStorageProfileId);
            PlatformMediaProfileDefinition selectedMediaProfile = selectionModel.ResolveMediaProfile(selectedMediaProfileId);
            PlatformCodegenProfileDefinition selectedCodegenProfile = selectionModel.ResolveCodegenProfile(selectedCodegenProfileId);
            Dictionary<string, string> effectiveCodegenOptionValues = EditorBuildProfileDefaultResolver.CreateEffectiveCodegenOptionValues(
                queueItem.SelectedCodegenOptionValues,
                selectedCodegenProfile,
                previousBuildProfile,
                selectedBuildProfile);
            EditorBuildNumericPolicyResolver.Apply(queueItem, selectedCodegenProfile, effectiveCodegenOptionValues);
            EditorPlatformBuildGraphWorkspace workspace = WorkspaceFactory.Create(
                PlatformDescriptor.Id,
                selectedBuildProfileId,
                PlayWorkspaceQueueItemId,
                true);

            ResetPlayExecutionDirectories(workspace);
            WritePhaseMarker(workspace, "play-workspace-ready");

            Dictionary<string, string> temporaryGeneratedScenePathOverrides = PrepareTemporaryGeneratedScenePathOverrides(queueItem);
            PlatformBuildManifest cookedManifest;
            try {
                cookedManifest = RunCookAssets(
                    builder,
                    builder.Definition,
                    selectedBuildProfileId,
                    selectedGraphicsProfileId,
                    queueItem,
                    workspace,
                    temporaryGeneratedScenePathOverrides,
                    cookSession);
            } finally {
                DeleteTemporaryGeneratedSceneOverrides(temporaryGeneratedScenePathOverrides);
            }
            WritePhaseMarker(workspace, "assets-cooked");
            cookedManifest = RunResolveVariants(cookedManifest, workspace);
            WritePhaseMarker(workspace, "variants-resolved");
            cookedManifest = RunLayoutMedia(cookedManifest, selectedStorageProfile, selectedMediaProfile, workspace);
            WritePhaseMarker(workspace, "media-laid-out");
            cookedManifest.PlatformSettingsConfiguration = runtimeSettings;
            PlatformSettingsState initialSettings = runtimeSettings.GetPreset(runtimeSettings.InitialPresetId).Values;
            cookedManifest.ShadowsEnabled = !initialSettings.Contains(CommonPlatformRuntimeSettings.ShadowsEnabled)
                || initialSettings.GetValue(CommonPlatformRuntimeSettings.ShadowsEnabled).Boolean;
            RunWriteContainers(cookedManifest, selectedStorageProfile, selectedMediaProfile, workspace, false);
            WritePhaseMarker(workspace, "containers-written");

            EditorBuildExecutionResult packageResult = RunPackagePlatform(
                builder,
                queueItem,
                workspace,
                cookedManifest,
                builder.Definition,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                selectedCodegenProfileId,
                effectiveCodegenOptionValues,
                selectedMediaProfileId,
                selectedStorageProfileId,
                cookSession.Context,
                PlatformBuildExecutionScope.AssetsOnly);
            WritePhaseMarker(workspace, "platform-packaged");
            if (!packageResult.Succeeded) {
                return EditorPlayCookResult.Failure(packageResult.Message);
            }

            string settingsPath = Path.Combine(workspace.BuilderWorkingRootPath, "runtime-platform-settings.bin");
            File.WriteAllBytes(settingsPath, PlatformSettingsSerializer.WriteBytes(runtimeSettings));
            string playerContentRoot = Path.Combine(workspace.BuilderWorkingRootPath, playerCapability.ContentRootRelativePath);
            EditorPlayHvidAssets.Stage(ProjectRootPath, playerContentRoot);
            return new EditorPlayCookResult(
                true,
                packageResult.Message,
                playerContentRoot,
                cookedManifest.StartupSceneId,
                ResolveStartupSceneCookedRelativePath(cookedManifest),
                queueItem.SelectedGraphicsOptionValues,
                cookedManifest.ShadowsEnabled,
                settingsPath);
        }

        /// <summary>
        /// Resolves the cooked relative path of the manifest's startup scene, normalized to forward slashes, so the
        /// desktop player can open the startup scene directly from the staged content root.
        /// </summary>
        /// <param name="cookedManifest">Cooked manifest whose startup scene is resolved.</param>
        /// <returns>Forward-slash cooked relative path of the startup scene.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the startup scene is missing or has no cooked relative path.</exception>
        static string ResolveStartupSceneCookedRelativePath(PlatformBuildManifest cookedManifest) {
            if (cookedManifest == null) {
                throw new ArgumentNullException(nameof(cookedManifest));
            }

            for (int sceneIndex = 0; sceneIndex < cookedManifest.Scenes.Length; sceneIndex++) {
                PlatformBuildScene scene = cookedManifest.Scenes[sceneIndex];
                if (!string.Equals(scene.SceneId, cookedManifest.StartupSceneId, StringComparison.Ordinal)) {
                    continue;
                }

                for (int metadataIndex = 0; metadataIndex < scene.ResolvedMetadata.Length; metadataIndex++) {
                    KeyValuePair<string, string> metadata = scene.ResolvedMetadata[metadataIndex];
                    if (string.Equals(metadata.Key, PlatformBuildSceneMetadataKeys.CookedRelativePath, StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(metadata.Value)) {
                        return metadata.Value.Replace('\\', '/');
                    }
                }
            }

            throw new InvalidOperationException($"Startup scene '{cookedManifest.StartupSceneId}' did not define a cooked relative path.");
        }

        /// <summary>
        /// Applies the aggregated runtime feature manifest to the supplied cooked manifest.
        /// </summary>
        /// <param name="manifest">Cooked manifest that should receive the aggregated runtime feature requirements.</param>
        /// <returns>Updated manifest carrying the aggregated runtime feature requirements.</returns>
        PlatformBuildManifest ApplyRuntimeFeatureManifest(PlatformBuildManifest manifest) {
            if (manifest == null) {
                throw new ArgumentNullException(nameof(manifest));
            }

            PlatformBuildRuntimeFeatureManifest runtimeFeatureManifest = RuntimeFeatureManifestService.Build(manifest);
            PlatformBuildManifest updatedManifest = new(
                manifest.ManifestVersion,
                manifest.ProjectId,
                manifest.ProjectVersion,
                manifest.RequiredEngineVersion,
                manifest.PlatformName,
                manifest.PlatformVersion,
                manifest.StartupSceneId,
                manifest.Scenes,
                manifest.LooseAssets,
                manifest.CookedArtifacts,
                manifest.CodeModules,
                manifest.ArtifactPlacements,
                manifest.ContainerWritePlan,
                manifest.PlatformCookWorkItems,
                runtimeFeatureManifest, manifest.NumericPolicy);
            updatedManifest.StandardPlatformInputConfiguration = manifest.StandardPlatformInputConfiguration;
            updatedManifest.CookContext = manifest.CookContext;
            return updatedManifest;
        }

        /// <summary>
        /// Writes the resolved runtime feature report and validates that no required feature was disabled by user settings.
        /// </summary>
        /// <param name="manifest">Build manifest carrying the resolved runtime feature requirements.</param>
        /// <param name="selectedCodegenOptionValues">Effective selected codegen option values that may disable runtime features through codegen settings.</param>
        /// <param name="workspace">Workspace that owns the build logs directory.</param>
        void ValidateAndWriteRuntimeFeatureManifest(
            PlatformBuildManifest manifest,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            EditorPlatformBuildGraphWorkspace workspace) {
            if (manifest == null) {
                throw new ArgumentNullException(nameof(manifest));
            } else if (selectedCodegenOptionValues == null) {
                throw new ArgumentNullException(nameof(selectedCodegenOptionValues));
            } else if (workspace == null) {
                throw new ArgumentNullException(nameof(workspace));
            }

            string[] disabledFeatureIds = ResolveDisabledRuntimeFeatureIds(selectedCodegenOptionValues);
            RuntimeFeatureManifestReportWriter.Write(workspace.LogsRootPath, manifest.RuntimeFeatureManifest, disabledFeatureIds);
            RuntimeFeatureManifestValidationService.Validate(manifest.RuntimeFeatureManifest, disabledFeatureIds);
        }

        /// <summary>
        /// Resolves the normalized forced-disabled runtime feature identifiers from the queue item's selected codegen options.
        /// </summary>
        /// <param name="selectedCodegenOptionValues">Effective selected codegen option values that may carry forced-disabled runtime feature settings.</param>
        /// <returns>Normalized forced-disabled runtime feature identifiers.</returns>
        static string[] ResolveDisabledRuntimeFeatureIds(IReadOnlyDictionary<string, string> selectedCodegenOptionValues) {
            if (selectedCodegenOptionValues == null
                || !selectedCodegenOptionValues.TryGetValue(PlatformCodegenSettingIds.ForcedDisabledFeatures, out string disabledFeatureValue)
                || string.IsNullOrWhiteSpace(disabledFeatureValue)) {
                return [];
            }

            return disabledFeatureValue.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        /// <summary>
        /// Appends one durable phase marker to the active build workspace so headless build failures can be localized after process termination.
        /// </summary>
        /// <param name="workspace">Workspace that owns the phase log.</param>
        /// <param name="phaseName">Human-readable phase marker name.</param>
        static void WritePhaseMarker(EditorPlatformBuildGraphWorkspace workspace, string phaseName) {
            if (workspace == null) {
                throw new ArgumentNullException(nameof(workspace));
            }
            if (string.IsNullOrWhiteSpace(phaseName)) {
                throw new ArgumentException("Phase name must be provided.", nameof(phaseName));
            }

            string phaseLogPath = Path.Combine(workspace.LogsRootPath, "build-phases.log");
            DateTime now = DateTime.UtcNow;
            if (File.Exists(phaseLogPath)) {
                string previousLine = File.ReadLines(phaseLogPath).LastOrDefault();
                int separatorIndex = previousLine?.IndexOf(' ') ?? -1;
                if (separatorIndex > 0
                    && DateTime.TryParseExact(
                        previousLine.Substring(0, separatorIndex),
                        "O",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.RoundtripKind,
                        out DateTime previousTime)) {
                    string durationLogPath = Path.Combine(workspace.LogsRootPath, "build-phase-durations.csv");
                    if (!File.Exists(durationLogPath)) {
                        File.WriteAllText(durationLogPath, "phase,duration_ms" + Environment.NewLine);
                    }
                    double durationMilliseconds = (now - previousTime).TotalMilliseconds;
                    File.AppendAllText(durationLogPath,
                        phaseName + "," + durationMilliseconds.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine);
                }
            }
            string line = now.ToString("O") + " " + phaseName + Environment.NewLine;
            File.AppendAllText(phaseLogPath, line);
            Console.WriteLine($"[build] {phaseName}");
        }

        /// <summary>
        /// Finalizes one build-graph execution after the packaged output has been produced.
        /// </summary>
        /// <param name="selectionModel">Resolved builder metadata for the active platform.</param>
        /// <param name="workspace">Workspace that owns the packaged outputs.</param>
        /// <param name="queueItem">Queued build item being executed.</param>
        /// <param name="packageResult">Result returned by the normal package/build phase.</param>
        /// <returns>Final build execution result for the queue item.</returns>
        protected virtual EditorBuildExecutionResult FinalizeBuildExecution(
            EditorPlatformBuildSelectionModel selectionModel,
            EditorBuildQueueItemDocument queueItem,
            EditorBuildExecutionResult packageResult) {
            if (selectionModel == null) {
                throw new ArgumentNullException(nameof(selectionModel));
            }
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }
            if (packageResult == null) {
                throw new ArgumentNullException(nameof(packageResult));
            }

            if (!packageResult.Succeeded || queueItem.ExecutionMode != EditorBuildExecutionMode.HostDebug) {
                return packageResult;
            }

            return LaunchHostDebugRunner(selectionModel, queueItem, queueItem.OutputDirectoryPath, packageResult);
        }

        /// <summary>
        /// Launches one platform host-debug runner after the normal packaged output has been produced.
        /// </summary>
        /// <param name="selectionModel">Resolved builder metadata for the active platform.</param>
        /// <param name="workspace">Workspace that owns the packaged outputs.</param>
        /// <param name="queueItem">Queued build item being executed.</param>
        /// <param name="packageResult">Successful package/build result that produced the packaged runtime output.</param>
        /// <returns>Final build execution result for the queue item.</returns>
        protected virtual EditorBuildExecutionResult LaunchHostDebugRunner(
            EditorPlatformBuildSelectionModel selectionModel,
            EditorBuildQueueItemDocument queueItem,
            string outputDirectoryPath,
            EditorBuildExecutionResult packageResult) {
            if (selectionModel == null) {
                throw new ArgumentNullException(nameof(selectionModel));
            }
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }
            if (string.IsNullOrWhiteSpace(outputDirectoryPath)) {
                throw new ArgumentException("Output directory path must be provided.", nameof(outputDirectoryPath));
            }
            if (packageResult == null) {
                throw new ArgumentNullException(nameof(packageResult));
            }

            PlatformHostDebugCapability capability = selectionModel.HostDebugCapability;
            if (capability == null || !capability.SupportsHostDebug) {
                return EditorBuildExecutionResult.Failure($"Platform '{selectionModel.PlatformId}' does not support host-debug.");
            }
            if (!capability.RequiresPackagedExportArtifacts) {
                return EditorBuildExecutionResult.Failure($"Platform '{selectionModel.PlatformId}' host-debug requires packaged export artifacts.");
            }
            if (capability.RunnerKind != PlatformHostDebugRunnerKind.NativeExecutable) {
                return EditorBuildExecutionResult.Failure($"Platform '{selectionModel.PlatformId}' host-debug runner kind '{capability.RunnerKind}' is not supported.");
            }

            string executablePath = ResolveHostDebugRunnerExecutablePath(capability);
            if (!File.Exists(executablePath)) {
                return EditorBuildExecutionResult.Failure($"Host-debug runner '{executablePath}' was not found.");
            }

            string arguments = BuildHostDebugRunnerArguments(outputDirectoryPath);
            StartHostDebugProcess(executablePath, arguments);
            return EditorBuildExecutionResult.Success(packageResult.Message + " Host-debug runner launched.");
        }

        /// <summary>
        /// Resolves the published host-debug runner executable path for the active platform.
        /// </summary>
        /// <param name="capability">Host-debug capability metadata published by the platform builder.</param>
        /// <returns>Absolute executable path for the published host-debug runner.</returns>
        protected virtual string ResolveHostDebugRunnerExecutablePath(PlatformHostDebugCapability capability) {
            if (capability == null) {
                throw new ArgumentNullException(nameof(capability));
            }

            string nativeRepositoryRootPath = PlatformDescriptor.PlayerSourceRootPath;
            if (string.IsNullOrWhiteSpace(nativeRepositoryRootPath)) {
                string builderAssemblyDirectoryPath = Path.GetDirectoryName(PlatformDescriptor.BuilderAssemblyPath)
                    ?? throw new InvalidOperationException("Builder assembly directory could not be resolved.");
                nativeRepositoryRootPath = Path.GetFullPath(Path.Combine(builderAssemblyDirectoryPath, "..", "..", "..", ".."));
            }

            string runnerFileName = capability.RunnerId + (OperatingSystem.IsWindows() ? ".exe" : string.Empty);
            return Path.Combine(
                Path.GetFullPath(nativeRepositoryRootPath),
                "tools",
                capability.RunnerId,
                "bin",
                runnerFileName);
        }

        /// <summary>
        /// Builds the command-line arguments for one host-debug runner invocation.
        /// </summary>
        /// <param name="outputDirectoryPath">Packaged platform output root produced by the normal build phase.</param>
        /// <returns>Command-line arguments passed to the published host-debug runner.</returns>
        protected virtual string BuildHostDebugRunnerArguments(string outputDirectoryPath) {
            if (string.IsNullOrWhiteSpace(outputDirectoryPath)) {
                throw new ArgumentException("Output directory path must be provided.", nameof(outputDirectoryPath));
            }

            return $"--export-root \"{Path.GetFullPath(outputDirectoryPath)}\" --mode load-only";
        }

        /// <summary>
        /// Starts one published host-debug runner process.
        /// </summary>
        /// <param name="executablePath">Absolute runner executable path.</param>
        /// <param name="arguments">Command-line arguments passed to the runner.</param>
        protected virtual void StartHostDebugProcess(string executablePath, string arguments) {
            if (string.IsNullOrWhiteSpace(executablePath)) {
                throw new ArgumentException("Executable path must be provided.", nameof(executablePath));
            }

            string workingDirectoryPath = Path.GetDirectoryName(executablePath)
                ?? throw new InvalidOperationException("Host-debug runner working directory could not be resolved.");
            Process.Start(new ProcessStartInfo(executablePath, arguments) {
                UseShellExecute = false,
                WorkingDirectory = workingDirectoryPath
            });
        }

        /// <summary>
        /// Executes the generated-core regeneration phase.
        /// </summary>
        void RunRegenerateCore(
            PlatformDefinition builderDefinition,
            PlatformCodegenProfileDefinition selectedCodegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            EditorBuildQueueItemDocument queueItem,
            EditorPlatformBuildGraphWorkspace workspace) {
            IReadOnlyList<string> platformCodegenSymbols = EditorGeneratedCoreRegenerationService.ResolvePortableInputPreprocessorSymbols(builderDefinition);
            platformCodegenSymbols = EditorPlatformPreprocessorSymbolService.CombineEnvironmentSymbols(
                platformCodegenSymbols,
                queueItem.SelectedEnvironmentId);
            List<string> authoredSceneIdsForPhysics = new List<string>();
            if (queueItem.SelectedSceneIds != null) {
                for (int index = 0; index < queueItem.SelectedSceneIds.Count; index++) {
                    string sceneId = queueItem.SelectedSceneIds[index];
                    if (!string.Equals(sceneId, EngineSceneIdentifiers.GeneratedBootSceneId, StringComparison.Ordinal)) {
                        authoredSceneIdsForPhysics.Add(sceneId);
                    }
                }
            }

            PhysicsSceneFeatureFlags3D physics3DFeatureFlags = Physics3DCodegenFeatureSymbolService.ResolveFeatureFlags(authoredSceneIdsForPhysics);
            IReadOnlyList<string> physics3DCodegenSymbols = physics3DFeatureFlags == PhysicsSceneFeatureFlags3D.None
                ? []
                : PhysicsSceneFeatureSymbolCatalog3D.BuildSymbols(physics3DFeatureFlags);
            IReadOnlyList<string> disabledFeatureSymbols = EditorPlatformPreprocessorSymbolService.ResolveDisabledFeatureSymbols(selectedCodegenOptionValues);
            IReadOnlyList<string> defaultDisabledFeatureSymbols = EditorPlatformPreprocessorSymbolService.ResolveDefaultDisabledFeatureSymbols(
                selectedCodegenProfile,
                selectedCodegenOptionValues);
            IReadOnlyList<string> additionalPreprocessorSymbols = EditorGeneratedCoreRegenerationService.CombineAdditionalPreprocessorSymbols(
                platformCodegenSymbols,
                physics3DCodegenSymbols);
            additionalPreprocessorSymbols = EditorGeneratedCoreRegenerationService.CombineAdditionalPreprocessorSymbols(
                additionalPreprocessorSymbols,
                defaultDisabledFeatureSymbols);
            additionalPreprocessorSymbols = EditorGeneratedCoreRegenerationService.CombineAdditionalPreprocessorSymbols(
                additionalPreprocessorSymbols,
                disabledFeatureSymbols);
            GeneratedCoreRegenerationService.Regenerate(
                builderDefinition,
                selectedCodegenProfile,
                selectedCodegenOptionValues,
                workspace.GeneratedCoreRootPath,
                CodegenToolProvider.Resolve(),
                PlatformDescriptor.GeneratedCoreProjectPaths,
                additionalPreprocessorSymbols,
                CancellationToken.None,
                string.IsNullOrWhiteSpace(workspace.NativeObjectCacheRootPath) ? null
                    : Path.Combine(Path.GetDirectoryName(workspace.NativeObjectCacheRootPath), "engine-codegen"));
        }

        /// <summary>
        /// Executes the content-cooking phase using the current scene packager.
        /// </summary>
        PlatformBuildManifest RunCookAssets(
            IPlatformAssetBuilder builder,
            PlatformDefinition builderDefinition,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            EditorBuildQueueItemDocument queueItem,
            EditorPlatformBuildGraphWorkspace workspace,
            IReadOnlyDictionary<string, string> scenePathOverrides,
            EditorPlatformCookSession cookSession) {
            return AssetCookService.Cook(
                builderDefinition,
                queueItem.SelectedSceneIds,
                workspace.CookRootPath,
                [PlatformDescriptor.Id],
                builder,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                scenePathOverrides,
                queueItem.SelectedEnvironmentId,
                queueItem.SelectedGraphicsOptionValues,
                queueItem.PlayVideoMode,
                queueItem.NumericPolicy,
                cookSession.Context,
                cookSession.ShaderLibrary);
        }

        /// <summary>
        /// Writes any temporary generated scene assets required by the current queued build and returns the authored-path overrides that should be consumed during cooking.
        /// </summary>
        /// <param name="queueItem">Queued build item whose selected scenes may require generated overrides.</param>
        /// <returns>Scene-id keyed authored path overrides for the current build.</returns>
        Dictionary<string, string> PrepareTemporaryGeneratedScenePathOverrides(EditorBuildQueueItemDocument queueItem) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }

            Dictionary<string, string> scenePathOverrides = new Dictionary<string, string>(StringComparer.Ordinal);
            if (queueItem.SelectedSceneIds == null
                || !queueItem.SelectedSceneIds.Contains(EngineSceneIdentifiers.GeneratedBootSceneId)) {
                return scenePathOverrides;
            }

            string relativeScenePath = BuildTemporaryGeneratedBootSceneRelativePath(queueItem);
            bool wroteScene = GeneratedBootScenePreparationService.TryWritePreparedScene(
                queueItem.PlatformId,
                queueItem.SelectedSceneIds,
                relativeScenePath);
            if (wroteScene) {
                scenePathOverrides.Add(EngineSceneIdentifiers.GeneratedBootSceneId, relativeScenePath);
            }

            return scenePathOverrides;
        }

        /// <summary>
        /// Deletes one temporary generated-scene override file after the cook phase has consumed it.
        /// </summary>
        /// <param name="scenePathOverrides">Scene-id keyed authored path overrides that were staged for the current build.</param>
        void DeleteTemporaryGeneratedSceneOverrides(IReadOnlyDictionary<string, string> scenePathOverrides) {
            if (scenePathOverrides == null || scenePathOverrides.Count == 0) {
                return;
            }

            foreach (KeyValuePair<string, string> scenePathOverride in scenePathOverrides) {
                if (string.IsNullOrWhiteSpace(scenePathOverride.Value)) {
                    continue;
                }

                string fullPath = ResolveProjectAssetPath(scenePathOverride.Value);
                if (File.Exists(fullPath)) {
                    File.Delete(fullPath);
                }
            }
        }

        /// <summary>
        /// Builds the temporary project-relative asset path used to isolate the generated boot scene for one queued build.
        /// </summary>
        /// <param name="queueItem">Queued build item that needs the isolated generated boot scene.</param>
        /// <returns>Project-relative asset path for the temporary generated boot scene.</returns>
        static string BuildTemporaryGeneratedBootSceneRelativePath(EditorBuildQueueItemDocument queueItem) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }

            string fileName = EngineSceneIdentifiers.GeneratedBootSceneId + "_" + queueItem.QueueItemId + ".helen";
            return ".generated-build/" + queueItem.PlatformId + "/" + queueItem.QueueItemId + "/" + fileName;
        }

        /// <summary>
        /// Resolves one project-relative asset path beneath the authored <c>assets</c> directory.
        /// </summary>
        /// <param name="relativeAssetPath">Project-relative asset path to resolve.</param>
        /// <returns>Absolute file path beneath the project assets root.</returns>
        string ResolveProjectAssetPath(string relativeAssetPath) {
            if (string.IsNullOrWhiteSpace(relativeAssetPath)) {
                throw new ArgumentException("Relative asset path must be provided.", nameof(relativeAssetPath));
            }

            string fullAssetsRootPath = Path.GetFullPath(Path.Combine(ProjectRootPath, "assets"));
            string fullPath = Path.GetFullPath(Path.Combine(fullAssetsRootPath, relativeAssetPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
            string assetsRootPrefix = EnsureTrailingDirectorySeparator(fullAssetsRootPath);
            if (!fullPath.StartsWith(assetsRootPrefix, StringComparison.OrdinalIgnoreCase)) {
                throw new InvalidOperationException("Temporary generated asset paths must stay inside the project assets folder.");
            }

            return fullPath;
        }

        /// <summary>
        /// Ensures one directory path ends with the current platform directory separator.
        /// </summary>
        /// <param name="path">Absolute directory path to normalize.</param>
        /// <returns>Directory path with a trailing separator.</returns>
        static string EnsureTrailingDirectorySeparator(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                throw new ArgumentException("Path must be provided.", nameof(path));
            }

            if (path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) {
                return path;
            }

            return path + Path.DirectorySeparatorChar;
        }

        /// <summary>
        /// Executes the authored-code phase.
        /// </summary>
        PlatformBuildCodeModule[] RunCompileCode(
            PlatformBuildManifest cookedManifest,
            PlatformDefinition builderDefinition,
            PlatformCodegenProfileDefinition selectedCodegenProfile,
            PlatformStorageProfileDefinition selectedStorageProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            EditorBuildQueueItemDocument queueItem,
            EditorPlatformBuildGraphWorkspace workspace) {
            EditorCodeModuleManifestDocument manifestDocument = CodeModuleManifestService.Load();
            IReadOnlyList<string> inferredRootModuleIds = DiscoverReferencedRuntimeModuleIdsFromCookedScenes(cookedManifest, workspace.ExecutionRootPath);
            return CodeCookService.CompileModules(
                manifestDocument,
                PlatformDescriptor.Id,
                selectedStorageProfile?.RuntimeSpecializationId ?? string.Empty,
                CodegenToolProvider.Resolve(),
                selectedCodegenProfile,
                inferredRootModuleIds,
                selectedCodegenOptionValues,
                workspace.CodeRootPath,
                queueItem.SelectedEnvironmentId,
                builderDefinition.RuntimeGenerationContract.PortableInputPreprocessorSymbols,
                PlatformDescriptor.GeneratedCoreProjectPaths);
        }

        /// <summary>
        /// Discovers the distinct runtime module ids referenced by the cooked scene payloads in the current manifest.
        /// </summary>
        /// <param name="cookedManifest">Cooked manifest whose selected scene payloads should be inspected.</param>
        /// <param name="packagedContentRootPath">Packaged content root that contains the cooked scene payloads beneath a top-level <c>cooked/</c> segment.</param>
        /// <returns>Distinct scene-referenced runtime module ids.</returns>
        IReadOnlyList<string> DiscoverReferencedRuntimeModuleIdsFromCookedScenes(PlatformBuildManifest cookedManifest, string packagedContentRootPath) {
            if (cookedManifest == null) {
                throw new ArgumentNullException(nameof(cookedManifest));
            }
            if (string.IsNullOrWhiteSpace(packagedContentRootPath)) {
                throw new ArgumentException("Packaged content root path must be provided.", nameof(packagedContentRootPath));
            }

            List<string> cookedSceneAssetPaths = new List<string>(cookedManifest.Scenes.Length);
            for (int index = 0; index < cookedManifest.Scenes.Length; index++) {
                PlatformBuildScene scene = cookedManifest.Scenes[index];
                if (scene == null) {
                    continue;
                }

                cookedSceneAssetPaths.Add(ResolveCookedSceneAssetPath(scene, packagedContentRootPath));
            }

            return EditorGeneratedCoreRegenerationService.DiscoverReferencedRuntimeModuleIdsFromCookedScenes(
                cookedSceneAssetPaths,
                ScriptTypeResolver, cookedManifest.NumericPolicy);
        }

        /// <summary>
        /// Copies the scene-referenced generated module source files into the shared generated-core root so native player builds can compile gameplay components against the shared runtime support tree.
        /// </summary>
        /// <param name="cookedManifest">Cooked manifest whose scene payloads should drive gameplay source inclusion.</param>
        /// <param name="codeModules">Compiled runtime code modules included in the current build.</param>
        /// <param name="generatedCoreRootPath">Generated core source root that will be compiled into the native player.</param>
        /// <param name="codeRootPath">Generated module output root produced by the authored-code phase.</param>
        /// <param name="packagedContentRootPath">Packaged content root that contains the cooked scene payloads beneath a top-level <c>cooked/</c> segment.</param>
        void CopySceneReferencedRuntimeModuleSourcesIntoGeneratedCore(
            PlatformBuildManifest cookedManifest,
            PlatformBuildCodeModule[] codeModules,
            string generatedCoreRootPath,
            string codeRootPath,
            string packagedContentRootPath) {
            if (cookedManifest == null) {
                throw new ArgumentNullException(nameof(cookedManifest));
            }
            if (codeModules == null || codeModules.Length == 0) {
                return;
            }
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (string.IsNullOrWhiteSpace(codeRootPath)) {
                throw new ArgumentException("Code root path must be provided.", nameof(codeRootPath));
            }
            if (string.IsNullOrWhiteSpace(packagedContentRootPath)) {
                throw new ArgumentException("Packaged content root path must be provided.", nameof(packagedContentRootPath));
            }

            Dictionary<string, string> generatedModuleRootsById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < codeModules.Length; index++) {
                PlatformBuildCodeModule codeModule = codeModules[index];
                if (codeModule != null && !string.IsNullOrWhiteSpace(codeModule.ModuleId)) {
                    generatedModuleRootsById[codeModule.ModuleId] = Path.Combine(codeRootPath, codeModule.ModuleId);
                }
            }

            List<string> cookedSceneAssetPaths = new List<string>(cookedManifest.Scenes.Length);
            for (int index = 0; index < cookedManifest.Scenes.Length; index++) {
                PlatformBuildScene scene = cookedManifest.Scenes[index];
                if (scene != null) {
                    cookedSceneAssetPaths.Add(ResolveCookedSceneAssetPath(scene, packagedContentRootPath));
                }
            }

            IReadOnlyList<Type> sceneReferencedComponentTypes = EditorGeneratedCoreRegenerationService.DiscoverAutomaticRuntimeComponentTypesFromCookedScenes(
                cookedSceneAssetPaths,
                ScriptTypeResolver, cookedManifest.NumericPolicy);
            for (int typeIndex = 0; typeIndex < sceneReferencedComponentTypes.Count; typeIndex++) {
                Type componentType = sceneReferencedComponentTypes[typeIndex];
                string moduleId = componentType.Assembly.GetName().Name ?? string.Empty;
                if (!generatedModuleRootsById.TryGetValue(moduleId, out string generatedModuleRootPath)) {
                    continue;
                }
                if (!Directory.Exists(generatedModuleRootPath)) {
                    throw new DirectoryNotFoundException($"Compiled runtime code module root '{generatedModuleRootPath}' was not found.");
                }

                CopyGeneratedModuleDependencySourcesIntoGeneratedCore(generatedModuleRootPath, generatedCoreRootPath, componentType.Name);
            }
            foreach (string generatedModuleRootPath in generatedModuleRootsById.Values) {
                EditorGeneratedCoreRegenerationService.MergeGeneratedConversionReport(generatedModuleRootPath, generatedCoreRootPath);
            }
        }

        /// <summary>
        /// Regenerates native automatic runtime component deserializers for the assembly-qualified scripted component types referenced by the cooked scenes.
        /// </summary>
        /// <param name="cookedManifest">Cooked manifest whose scene payloads should drive generated deserializer coverage.</param>
        /// <param name="generatedCoreRootPath">Generated core source root that will be compiled into the native player.</param>
        /// <param name="packagedContentRootPath">Packaged content root that contains the cooked scene payloads beneath a top-level <c>cooked/</c> segment.</param>
        /// <param name="platformDefinition">Typed platform metadata exposed by the active builder.</param>
        void EmitGeneratedRuntimeComponentDeserializersForCookedScenes(
            PlatformBuildManifest cookedManifest,
            string generatedCoreRootPath,
            string packagedContentRootPath,
            PlatformDefinition platformDefinition,
            PlatformBuildProfileDefinition selectedBuildProfile,
            PlatformCodegenProfileDefinition selectedCodegenProfile,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues) {
            if (cookedManifest == null) {
                throw new ArgumentNullException(nameof(cookedManifest));
            }
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (string.IsNullOrWhiteSpace(packagedContentRootPath)) {
                throw new ArgumentException("Packaged content root path must be provided.", nameof(packagedContentRootPath));
            }
            if (platformDefinition == null) {
                throw new ArgumentNullException(nameof(platformDefinition));
            }
            if (selectedCodegenProfile == null) {
                throw new ArgumentNullException(nameof(selectedCodegenProfile));
            }
            if (selectedCodegenOptionValues == null) {
                throw new ArgumentNullException(nameof(selectedCodegenOptionValues));
            }

            List<string> cookedSceneAssetPaths = new List<string>(cookedManifest.Scenes.Length);
            for (int index = 0; index < cookedManifest.Scenes.Length; index++) {
                PlatformBuildScene scene = cookedManifest.Scenes[index];
                if (scene == null) {
                    continue;
                }

                cookedSceneAssetPaths.Add(ResolveCookedSceneAssetPath(scene, packagedContentRootPath));
            }

            IReadOnlyList<Type> sceneReferencedComponentTypes = EditorGeneratedCoreRegenerationService.DiscoverAutomaticRuntimeComponentTypesFromCookedScenes(
                cookedSceneAssetPaths,
                ScriptTypeResolver, cookedManifest.NumericPolicy);
            EditorGeneratedCoreRegenerationService.EmitGeneratedRuntimeModuleRegistration(
                generatedCoreRootPath,
                sceneReferencedComponentTypes,
                PlatformDescriptor.GeneratedCoreProjectPaths);
            EditorGeneratedCoreRegenerationService.EmitCookedSceneAutomaticRuntimeComponentDeserializers(
                generatedCoreRootPath,
                cookedSceneAssetPaths,
                ScriptTypeResolver,
                platformDefinition,
                EditorGeneratedCoreRegenerationService.UsesCompactNativeExceptionMessages(
                    selectedBuildProfile,
                    selectedCodegenProfile,
                    selectedCodegenOptionValues),
                EditorGeneratedCoreRegenerationService.UsesNativeExceptions(
                    selectedBuildProfile,
                    selectedCodegenProfile,
                    selectedCodegenOptionValues), cookedManifest.NumericPolicy);
            EditorGeneratedCoreRegenerationService.WriteGeneratedCoreTranslationUnit(generatedCoreRootPath);
        }

        /// <summary>
        /// Copies the authored native support files referenced by one generated gameplay component into the shared generated-core root without overwriting generated-core-owned component sources.
        /// </summary>
        /// <param name="generatedModuleRootPath">Generated runtime module output root produced by the authored-code phase.</param>
        /// <param name="generatedCoreRootPath">Shared generated-core root consumed by the native player build.</param>
        /// <param name="componentTypeName">Generated gameplay component type name whose authored same-module dependencies should be staged.</param>
        internal static void CopyGeneratedModuleDependencySourcesIntoGeneratedCore(string generatedModuleRootPath, string generatedCoreRootPath, string componentTypeName) {
            if (string.IsNullOrWhiteSpace(generatedModuleRootPath)) {
                throw new ArgumentException("Generated module root path must be provided.", nameof(generatedModuleRootPath));
            }
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (string.IsNullOrWhiteSpace(componentTypeName)) {
                throw new ArgumentException("Component type name must be provided.", nameof(componentTypeName));
            }

            Queue<string> pendingRelativePaths = new Queue<string>();
            HashSet<string> visitedRelativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            pendingRelativePaths.Enqueue(componentTypeName + ".hpp");
            pendingRelativePaths.Enqueue(componentTypeName + ".cpp");
            while (pendingRelativePaths.Count > 0) {
                string relativePath = pendingRelativePaths.Dequeue();
                if (!visitedRelativePaths.Add(relativePath)) {
                    continue;
                }

                string sourcePath = Path.Combine(generatedModuleRootPath, relativePath);
                if (!File.Exists(sourcePath)) {
                    continue;
                }

                CopyGeneratedDependencySourceIfNeeded(generatedCoreRootPath, componentTypeName, relativePath, sourcePath);
                EnqueueLocalGeneratedModuleIncludes(generatedModuleRootPath, relativePath, sourcePath, pendingRelativePaths, visitedRelativePaths);
            }
        }

        /// <summary>
        /// Copies one authored generated native dependency source file into the shared generated-core root when it is not already supplied by generated-core ownership.
        /// </summary>
        /// <param name="generatedCoreRootPath">Shared generated-core root consumed by the native player build.</param>
        /// <param name="componentTypeName">Gameplay component type name whose authored support files are being staged.</param>
        /// <param name="relativePath">Module-relative native source path being staged.</param>
        /// <param name="sourcePath">Absolute authored generated source path.</param>
        static void CopyGeneratedDependencySourceIfNeeded(string generatedCoreRootPath, string componentTypeName, string relativePath, string sourcePath) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                throw new ArgumentException("Generated core root path must be provided.", nameof(generatedCoreRootPath));
            }
            if (string.IsNullOrWhiteSpace(componentTypeName)) {
                throw new ArgumentException("Component type name must be provided.", nameof(componentTypeName));
            }
            if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new ArgumentException("Relative path must be provided.", nameof(relativePath));
            }
            if (string.IsNullOrWhiteSpace(sourcePath)) {
                throw new ArgumentException("Source path must be provided.", nameof(sourcePath));
            }

            if (string.Equals(relativePath, "helcpp_config.hpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(relativePath.Replace('\\', '/'), "runtime/feature_config.hpp", StringComparison.OrdinalIgnoreCase)) {
                return;
            }

            string destinationPath = Path.Combine(generatedCoreRootPath, relativePath);
            string destinationDirectoryPath = Path.GetDirectoryName(destinationPath)
                ?? throw new InvalidOperationException($"Generated-core destination directory could not be resolved for '{relativePath}'.");
            Directory.CreateDirectory(destinationDirectoryPath);
            bool isComponentRootSource = string.Equals(relativePath, componentTypeName + ".hpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(relativePath, componentTypeName + ".cpp", StringComparison.OrdinalIgnoreCase);
            if (File.Exists(destinationPath)) {
                string existingContents = File.ReadAllText(destinationPath);
                string newContents = File.ReadAllText(sourcePath);
                if (string.Equals(existingContents, newContents, StringComparison.Ordinal)) {
                    return;
                }
                if (isComponentRootSource) {
                    return;
                }

                throw new InvalidOperationException($"Generated runtime module source '{relativePath}' conflicts with an existing generated-core source file.");
            }

            File.Copy(sourcePath, destinationPath, true);
        }

        /// <summary>
        /// Enqueues local authored generated native includes referenced by one module source file so same-module support types become available to generated-core compilation.
        /// </summary>
        /// <param name="generatedModuleRootPath">Generated runtime module output root produced by the authored-code phase.</param>
        /// <param name="relativePath">Module-relative path of the source file whose includes should be scanned.</param>
        /// <param name="sourcePath">Absolute authored generated source path.</param>
        /// <param name="pendingRelativePaths">Pending module-relative paths that still need to be processed.</param>
        /// <param name="visitedRelativePaths">Already processed module-relative paths used to avoid cycles.</param>
        static void EnqueueLocalGeneratedModuleIncludes(
            string generatedModuleRootPath,
            string relativePath,
            string sourcePath,
            Queue<string> pendingRelativePaths,
            ISet<string> visitedRelativePaths) {
            if (string.IsNullOrWhiteSpace(generatedModuleRootPath)) {
                throw new ArgumentException("Generated module root path must be provided.", nameof(generatedModuleRootPath));
            }
            if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new ArgumentException("Relative path must be provided.", nameof(relativePath));
            }
            if (string.IsNullOrWhiteSpace(sourcePath)) {
                throw new ArgumentException("Source path must be provided.", nameof(sourcePath));
            }
            if (pendingRelativePaths == null) {
                throw new ArgumentNullException(nameof(pendingRelativePaths));
            }
            if (visitedRelativePaths == null) {
                throw new ArgumentNullException(nameof(visitedRelativePaths));
            }

            string sourceText = File.ReadAllText(sourcePath);
            System.Text.RegularExpressions.MatchCollection includeMatches = System.Text.RegularExpressions.Regex.Matches(
                sourceText,
                "#include\\s+\"([^\"]+)\"",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            for (int index = 0; index < includeMatches.Count; index++) {
                string includeRelativePath = ResolveLocalGeneratedModuleIncludeRelativePath(generatedModuleRootPath, relativePath, includeMatches[index].Groups[1].Value);
                if (string.IsNullOrWhiteSpace(includeRelativePath)) {
                    continue;
                }
                if (!visitedRelativePaths.Contains(includeRelativePath)) {
                    pendingRelativePaths.Enqueue(includeRelativePath);
                }

                EnqueueGeneratedModuleCompanionSourceIfPresent(generatedModuleRootPath, includeRelativePath, pendingRelativePaths, visitedRelativePaths);
            }
        }

        /// <summary>
        /// Resolves one local generated-module include path to a normalized module-relative path when the include targets a same-module source file.
        /// </summary>
        /// <param name="generatedModuleRootPath">Generated runtime module output root produced by the authored-code phase.</param>
        /// <param name="sourceRelativePath">Module-relative source file path that declared the include.</param>
        /// <param name="includePath">Raw include path declared in the source file.</param>
        /// <returns>Normalized module-relative include path, or an empty string when the include does not target a same-module file.</returns>
        static string ResolveLocalGeneratedModuleIncludeRelativePath(string generatedModuleRootPath, string sourceRelativePath, string includePath) {
            if (string.IsNullOrWhiteSpace(generatedModuleRootPath)) {
                throw new ArgumentException("Generated module root path must be provided.", nameof(generatedModuleRootPath));
            }
            if (string.IsNullOrWhiteSpace(sourceRelativePath)) {
                throw new ArgumentException("Source relative path must be provided.", nameof(sourceRelativePath));
            }
            if (string.IsNullOrWhiteSpace(includePath)) {
                return string.Empty;
            }

            string sourceDirectoryPath = Path.GetDirectoryName(sourceRelativePath) ?? string.Empty;
            string candidateRelativePath = string.IsNullOrWhiteSpace(sourceDirectoryPath)
                ? includePath
                : Path.Combine(sourceDirectoryPath, includePath);
            string candidateFullPath = Path.GetFullPath(Path.Combine(generatedModuleRootPath, candidateRelativePath));
            string normalizedRootPath = Path.GetFullPath(generatedModuleRootPath);
            if (!candidateFullPath.StartsWith(normalizedRootPath, StringComparison.OrdinalIgnoreCase)) {
                return string.Empty;
            }
            if (!File.Exists(candidateFullPath)) {
                return string.Empty;
            }

            return Path.GetRelativePath(generatedModuleRootPath, candidateFullPath);
        }

        /// <summary>
        /// Enqueues the companion implementation file for one local generated-module header when that implementation exists beside the include target.
        /// </summary>
        /// <param name="generatedModuleRootPath">Generated runtime module output root produced by the authored-code phase.</param>
        /// <param name="includeRelativePath">Module-relative local include path that was already resolved.</param>
        /// <param name="pendingRelativePaths">Pending module-relative paths that still need to be processed.</param>
        /// <param name="visitedRelativePaths">Already processed module-relative paths used to avoid cycles.</param>
        static void EnqueueGeneratedModuleCompanionSourceIfPresent(
            string generatedModuleRootPath,
            string includeRelativePath,
            Queue<string> pendingRelativePaths,
            ISet<string> visitedRelativePaths) {
            if (string.IsNullOrWhiteSpace(generatedModuleRootPath)) {
                throw new ArgumentException("Generated module root path must be provided.", nameof(generatedModuleRootPath));
            }
            if (string.IsNullOrWhiteSpace(includeRelativePath)) {
                return;
            }
            if (pendingRelativePaths == null) {
                throw new ArgumentNullException(nameof(pendingRelativePaths));
            }
            if (visitedRelativePaths == null) {
                throw new ArgumentNullException(nameof(visitedRelativePaths));
            }
            if (!string.Equals(Path.GetExtension(includeRelativePath), ".hpp", StringComparison.OrdinalIgnoreCase)) {
                return;
            }

            string companionRelativePath = Path.ChangeExtension(includeRelativePath, ".cpp");
            string companionSourcePath = Path.Combine(generatedModuleRootPath, companionRelativePath);
            if (!File.Exists(companionSourcePath)) {
                return;
            }
            if (visitedRelativePaths.Contains(companionRelativePath)) {
                return;
            }

            pendingRelativePaths.Enqueue(companionRelativePath);
        }

        /// <summary>
        /// Resolves one cooked scene asset file path from the manifest scene entry and packaged content root.
        /// </summary>
        /// <param name="scene">Manifest scene entry whose cooked payload should be read.</param>
        /// <param name="packagedContentRootPath">Packaged content root directory that contains a top-level <c>cooked</c> tree.</param>
        /// <returns>Absolute cooked scene asset path.</returns>
        static string ResolveCookedSceneAssetPath(PlatformBuildScene scene, string packagedContentRootPath) {
            if (scene == null) {
                throw new ArgumentNullException(nameof(scene));
            }
            if (string.IsNullOrWhiteSpace(packagedContentRootPath)) {
                throw new ArgumentException("Packaged content root path must be provided.", nameof(packagedContentRootPath));
            }

            string cookedRelativePath = ResolveCookedSceneRelativePath(scene);
            return Path.Combine(packagedContentRootPath, cookedRelativePath.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>
        /// Resolves the cooked runtime-relative path recorded for one scene manifest entry.
        /// </summary>
        /// <param name="scene">Manifest scene entry whose metadata should be read.</param>
        /// <returns>Cooked runtime-relative scene path.</returns>
        static string ResolveCookedSceneRelativePath(PlatformBuildScene scene) {
            if (scene == null) {
                throw new ArgumentNullException(nameof(scene));
            }

            if (scene.ResolvedMetadata != null) {
                for (int index = 0; index < scene.ResolvedMetadata.Length; index++) {
                    KeyValuePair<string, string> metadata = scene.ResolvedMetadata[index];
                    if (!string.Equals(metadata.Key, PlatformBuildSceneMetadataKeys.CookedRelativePath, StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }
                    if (!string.IsNullOrWhiteSpace(metadata.Value)) {
                        return metadata.Value.Replace('\\', '/');
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(scene.SourceIdentity)) {
                return scene.SourceIdentity.Replace('\\', '/');
            }

            throw new InvalidOperationException($"Scene '{scene.SceneId}' did not define a cooked scene asset path.");
        }

        /// <summary>
        /// Executes the cooked-artifact variant resolution phase.
        /// </summary>
        PlatformBuildManifest RunResolveVariants(PlatformBuildManifest cookedManifest, EditorPlatformBuildGraphWorkspace workspace) {
            if (cookedManifest == null) {
                throw new ArgumentNullException(nameof(cookedManifest));
            }

            EditorResolvedArtifactSet resolvedArtifactSet = ArtifactVariantResolver.Resolve(cookedManifest.CookedArtifacts ?? []);
            PlatformBuildArtifact[] resolvedArtifacts = [
                .. resolvedArtifactSet.SharedArtifacts,
                .. resolvedArtifactSet.PlatformVariants
            ];

            PlatformBuildManifest manifest = new PlatformBuildManifest(
                cookedManifest.ManifestVersion,
                cookedManifest.ProjectId,
                cookedManifest.ProjectVersion,
                cookedManifest.RequiredEngineVersion,
                cookedManifest.PlatformName,
                cookedManifest.PlatformVersion,
                cookedManifest.StartupSceneId,
                cookedManifest.Scenes,
                cookedManifest.LooseAssets,
                resolvedArtifacts,
                cookedManifest.CodeModules,
                cookedManifest.ArtifactPlacements,
                cookedManifest.ContainerWritePlan,
                cookedManifest.PlatformCookWorkItems,
                cookedManifest.RuntimeFeatureManifest, cookedManifest.NumericPolicy);
            manifest.StandardPlatformInputConfiguration = cookedManifest.StandardPlatformInputConfiguration;
            manifest.CookContext = cookedManifest.CookContext;
            return manifest;
        }

        /// <summary>
        /// Executes the media-layout phase.
        /// </summary>
        PlatformBuildManifest RunLayoutMedia(
            PlatformBuildManifest cookedManifest,
            PlatformStorageProfileDefinition selectedStorageProfile,
            PlatformMediaProfileDefinition selectedMediaProfile,
            EditorPlatformBuildGraphWorkspace workspace) {
            return LayoutPlanService.Plan(cookedManifest, selectedStorageProfile, selectedMediaProfile);
        }

        /// <summary>
        /// Writes the generated runtime native manifest source into the combined generated-core tree.
        /// </summary>
        /// <param name="cookedManifest">Cooked manifest that already contains the final runtime scene layout.</param>
        /// <param name="generatedCoreRootPath">Generated core source root that will be compiled into the native player.</param>
        void WriteRuntimeNativeManifestSources(PlatformBuildManifest cookedManifest, string generatedCoreRootPath) {
            EditorRuntimeLoadingSettings settings = EditorRuntimeLoadingSettingsResolver.Load(ProjectRootPath, PlatformDescriptor.Id);
            EditorRuntimeLoadingSettingsResolver.Apply(cookedManifest, settings, ProjectRootPath);
            EditorRuntimeNativeManifestWriter writer = new();
            writer.Write(generatedCoreRootPath, cookedManifest);
        }

        /// <summary>Applies the configured loading policy before choosing resident bootstrap factories and scene-module roots.</summary>
        /// <param name="manifest">Actual cooked scene selection whose operational loading identity is resolved by the normal settings service.</param>
        /// <param name="coreRoot">Combined generated source tree.</param>
        /// <param name="codeRoot">Authored project conversion outputs.</param>
        /// <param name="contentRoot">Actual cooked execution root.</param>
        /// <param name="moduleIds">Selected authored module identities.</param>
        /// <param name="definition">Current platform schema contract.</param>
        /// <param name="compactMessages">Whether the native target uses compact errors.</param>
        /// <param name="nativeExceptions">Whether native exception unwinding is enabled.</param>
        /// <returns>The authoritative source-plan path consumed by the native module builder.</returns>
        internal string WriteSceneCodeModuleSourcePlan(PlatformBuildManifest manifest, string coreRoot, string codeRoot,
            string contentRoot, IReadOnlyList<string> moduleIds, PlatformDefinition definition, bool compactMessages, bool nativeExceptions) {
            EditorRuntimeLoadingSettings settings = EditorRuntimeLoadingSettingsResolver.Load(ProjectRootPath, PlatformDescriptor.Id);
            EditorRuntimeLoadingSettingsResolver.Apply(manifest, settings, ProjectRootPath);
            return new EditorSceneCodeModuleSourcePlanWriter().Write(manifest, coreRoot, codeRoot, contentRoot,
                moduleIds, ScriptTypeResolver, definition, compactMessages, nativeExceptions, PlatformDescriptor.GeneratedCoreProjectPaths);
        }

        /// <summary>
        /// Executes the container-writing phase using the current storage profile.
        /// </summary>
        void RunWriteContainers(
            PlatformBuildManifest cookedManifest,
            PlatformStorageProfileDefinition selectedStorageProfile,
            PlatformMediaProfileDefinition selectedMediaProfile,
            EditorPlatformBuildGraphWorkspace workspace,
            bool supportsSceneCodeModules) {
            CopyDirectoryTree(workspace.CodeRootPath, Path.Combine(workspace.PackageRootPath, "code"));
            ContainerWriter.Write(
                cookedManifest,
                workspace.CookRootPath,
                workspace.PackageRootPath,
                selectedStorageProfile,
                selectedMediaProfile);
            CopyDirectoryTree(workspace.CookRootPath, Path.Combine(workspace.PackageRootPath, "cooked"));
            foreach (PlatformBuildArtifact artifact in cookedManifest.CookedArtifacts.Where(artifact => !artifact.RelativePath.StartsWith("cooked/", StringComparison.Ordinal))) {
                PlatformRuntimeArtifactStager.Copy(workspace.ExecutionRootPath, workspace.PackageRootPath, artifact.RelativePath);
            }
        }

        /// <summary>
        /// Mirrors a directory tree into a destination root preserving relative paths.
        /// </summary>
        static void CopyDirectoryTree(string sourceRootPath, string destinationRootPath) {
            if (string.IsNullOrWhiteSpace(sourceRootPath)) {
                return;
            }

            if (!Directory.Exists(sourceRootPath)) {
                return;
            }

            Directory.CreateDirectory(destinationRootPath);
            string[] sourceFiles = Directory.GetFiles(sourceRootPath, "*", SearchOption.AllDirectories);
            Array.Sort(sourceFiles, StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < sourceFiles.Length; index++) {
                string sourceFilePath = sourceFiles[index];
                string relativePath = Path.GetRelativePath(sourceRootPath, sourceFilePath);
                if (ShouldSkipPackagedCodePath(relativePath)) {
                    continue;
                }

                string destinationFilePath = Path.Combine(destinationRootPath, relativePath);
                string? destinationDirectoryPath = Path.GetDirectoryName(destinationFilePath);
                if (!string.IsNullOrWhiteSpace(destinationDirectoryPath)) {
                    Directory.CreateDirectory(destinationDirectoryPath);
                }

                File.Copy(sourceFilePath, destinationFilePath, true);
            }
        }

        /// <summary>
        /// Loads the persisted graphics-profile settings for the active platform, falling back to defaults when unavailable.
        /// </summary>
        /// <param name="selectionModel">Resolved builder metadata for the active platform.</param>
        /// <returns>Normalized platform graphics-profile settings.</returns>
        EditorGraphicsProfileSettingsDocument LoadPlatformGraphicsSettings(EditorPlatformBuildSelectionModel selectionModel) {
            if (selectionModel == null) {
                throw new ArgumentNullException(nameof(selectionModel));
            }

            EditorProfileSettingsService profileSettingsService = new EditorProfileSettingsService(ProjectRootPath);
            EditorProfileSettingsDocument document = profileSettingsService.TryLoadExisting();
            if (document == null || document.Platforms == null) {
                return new EditorGraphicsProfileSettingsDocument();
            }

            for (int index = 0; index < document.Platforms.Count; index++) {
                EditorPlatformProfileSettingsDocument platform = document.Platforms[index];
                if (platform == null) {
                    continue;
                }
                if (!string.Equals(platform.PlatformId, PlatformDescriptor.Id, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                if (platform.Graphics == null) {
                    return new EditorGraphicsProfileSettingsDocument();
                }
                PlatformGraphicsProfileDefinition graphicsProfile = selectionModel.ResolveGraphicsProfile(platform.Graphics.SelectedGraphicsProfileId);
                if (graphicsProfile != null) {
                    EnsureSettingDefaults(platform.Graphics.SelectedOptionValues, graphicsProfile.Settings);
                }
                if (string.IsNullOrWhiteSpace(platform.Graphics.RendererShadowQualityTier)) {
                    platform.Graphics.RendererShadowQualityTier = "medium";
                }

                return platform.Graphics;
            }

            return new EditorGraphicsProfileSettingsDocument();
        }

        /// <summary>
        /// Seeds missing graphics-option values from the supplied setting definitions.
        /// </summary>
        /// <param name="values">Persisted option values.</param>
        /// <param name="settings">Builder-provided graphics setting definitions.</param>
        static void EnsureSettingDefaults(Dictionary<string, string> values, PlatformSettingDefinition[] settings) {
            if (values == null || settings == null) {
                return;
            }

            for (int index = 0; index < settings.Length; index++) {
                PlatformSettingDefinition setting = settings[index];
                if (!values.TryGetValue(setting.SettingId, out string existingValue) || string.IsNullOrWhiteSpace(existingValue)) {
                    values[setting.SettingId] = setting.DefaultValue;
                }
            }
        }

        /// <summary>
        /// Returns true when one code-output path is part of the build scaffolding instead of runtime payload.
        /// </summary>
        static bool ShouldSkipPackagedCodePath(string relativePath) {
            if (string.IsNullOrWhiteSpace(relativePath)) {
                return true;
            }

            string[] segments = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            for (int index = 0; index < segments.Length; index++) {
                string segment = segments[index];
                if (string.Equals(segment, "_project", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Executes the final platform package/build phase. With <see cref="PlatformBuildExecutionScope.AssetsOnly"/> (editor Play)
        /// it skips everything native: no native build lock, no generated-core sync into the shared native cache, no native
        /// cache fingerprint and no feature summary, and the builder receives empty generated-core and native-cache roots.
        /// The shared native caches of full builds are therefore never read or touched by a Play cook.
        /// </summary>
        EditorBuildExecutionResult RunPackagePlatform(
            IPlatformAssetBuilder builder,
            EditorBuildQueueItemDocument queueItem,
            EditorPlatformBuildGraphWorkspace workspace,
            PlatformBuildManifest cookedManifest,
            PlatformDefinition builderDefinition,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            string selectedCodegenProfileId,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            string selectedMediaProfileId,
            string selectedStorageProfileId,
            PlatformCookContext cookContext,
            PlatformBuildExecutionScope executionScope = PlatformBuildExecutionScope.Full) {
            string builderWorkingRootPath = workspace.BuilderWorkingRootPath;
            if (executionScope == PlatformBuildExecutionScope.AssetsOnly) {
                PlatformBuildRequest assetsOnlyRequest = BuildScopedRequest(
                    queueItem,
                    cookedManifest,
                    workspace.PackageRootPath,
                    builderWorkingRootPath,
                    selectedBuildProfileId,
                    selectedGraphicsProfileId,
                    selectedCodegenProfileId,
                    selectedCodegenOptionValues,
                    selectedMediaProfileId,
                    string.Empty,
                    selectedStorageProfileId,
                    string.Empty,
                    executionScope,
                    cookContext);
                return RunBuilderPackage(builder, queueItem, workspace, assetsOnlyRequest, string.Empty);
            }

            string generatedCoreRootPath = workspace.GeneratedCoreRootPath;
            string nativeCacheSliceRootPath = Path.GetDirectoryName(workspace.NativeObjectCacheRootPath);
            if (string.IsNullOrWhiteSpace(nativeCacheSliceRootPath)) {
                throw new InvalidOperationException($"Could not resolve native cache profile root from '{workspace.NativeObjectCacheRootPath}'.");
            }
            Directory.CreateDirectory(workspace.NativeObjectCacheRootPath);
            using FileStream nativeBuildLock = AcquireNativeBuildLock(workspace.NativeObjectCacheRootPath);
            generatedCoreRootPath = Path.Combine(nativeCacheSliceRootPath, "generated-core");
            EditorNativeBuildCache.SyncGeneratedCore(
                workspace.GeneratedCoreRootPath,
                generatedCoreRootPath,
                ResolveBuilderOwnedGeneratedCorePaths(workspace.GeneratedCoreRootPath, generatedCoreRootPath),
                Path.Combine(nativeCacheSliceRootPath, "generated-core-editor"));
            string nativeCacheFingerprint = ComputeNativeCacheFingerprint(
                PlatformDescriptor.Id, queueItem,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                selectedCodegenProfileId,
                queueItem.SelectedEnvironmentId,
                builder.Descriptor,
                selectedCodegenOptionValues,
                cookContext);
            string nativeObjectCacheRootPath = string.Equals(PlatformDescriptor.Id, "windows", StringComparison.OrdinalIgnoreCase)
                ? new EditorBuildIsolationPathResolver(ProjectRootPath).ResolveNativeObjectCacheRootPath(
                    workspace.NativeObjectCacheRootPath, nativeCacheFingerprint)
                : Path.Combine(workspace.NativeObjectCacheRootPath, nativeCacheFingerprint);

            PlatformBuildRequest request = BuildRequest(
                queueItem,
                cookedManifest,
                workspace.PackageRootPath,
                builderWorkingRootPath,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                selectedCodegenProfileId,
                selectedCodegenOptionValues,
                selectedMediaProfileId,
                generatedCoreRootPath,
                selectedStorageProfileId,
                nativeObjectCacheRootPath,
                cookContext);
            string detectedFeatureSummary = BuildDetectedFeatureSummary(workspace.GeneratedCoreRootPath);
            return RunBuilderPackage(builder, queueItem, workspace, request, detectedFeatureSummary);
        }

        /// <summary>
        /// Stages the package root into the builder's package-source folder and runs the platform builder with the
        /// prepared request from inside the package root, mapping the builder report to an editor build result.
        /// </summary>
        /// <param name="builder">Platform builder that packages the request.</param>
        /// <param name="queueItem">Queued build item whose output directory is reported on success.</param>
        /// <param name="workspace">Workspace that owns the package root and builder working root.</param>
        /// <param name="request">Fully prepared package request.</param>
        /// <param name="detectedFeatureSummary">Runtime feature summary appended to the result message; empty when unavailable.</param>
        /// <returns>Editor build result for the package phase.</returns>
        EditorBuildExecutionResult RunBuilderPackage(
            IPlatformAssetBuilder builder,
            EditorBuildQueueItemDocument queueItem,
            EditorPlatformBuildGraphWorkspace workspace,
            PlatformBuildRequest request,
            string detectedFeatureSummary) {
            EditorPlatformBuildProgressReporter progressReporter = new();
            EditorPlatformBuildDiagnosticCollector diagnosticCollector = new();
            string previousWorkingDirectory = Directory.GetCurrentDirectory();
            try {
                StageBuilderPackageSourceRoot(workspace.PackageRootPath, workspace.BuilderWorkingRootPath);
                Directory.SetCurrentDirectory(workspace.PackageRootPath);
                PlatformBuildReport report = builder.BuildAsync(request, progressReporter, diagnosticCollector, CancellationToken.None).GetAwaiter().GetResult();
                if (!report.Succeeded) {
                    return EditorBuildExecutionResult.Failure(AppendFeatureSummary(BuildFailureMessage(report), detectedFeatureSummary));
                }

                return EditorBuildExecutionResult.Success(
                    AppendFeatureSummary(
                        $"Build completed for platform '{PlatformDescriptor.Id}': {queueItem.OutputDirectoryPath}",
                        detectedFeatureSummary));
            } finally {
                Directory.SetCurrentDirectory(previousWorkingDirectory);
            }
        }

        static void ResetExecutionDirectories(
            string executionRoot,
            string generatedCoreRoot,
            string cookRoot,
            string packageRoot,
            string builderWorkingRoot) {
            DeleteDirectoryIfPresent(executionRoot);
            DeleteDirectoryIfPresent(generatedCoreRoot);

            Directory.CreateDirectory(generatedCoreRoot);
            Directory.CreateDirectory(cookRoot);
            Directory.CreateDirectory(packageRoot);
            Directory.CreateDirectory(builderWorkingRoot);
        }

        /// <summary>
        /// Prepares the stable Play workspace: clears only the cook, package and layout roots so every Play cook starts from
        /// fresh cooked content, and creates the variant, logs and builder working roots the kept phases need. The execution
        /// root and the builder working root (platform fingerprint store and staged content) are never deleted, and the
        /// generated-core root is not touched.
        /// </summary>
        /// <param name="workspace">Stable Play workspace to prepare.</param>
        static void ResetPlayExecutionDirectories(EditorPlatformBuildGraphWorkspace workspace) {
            if (workspace == null) {
                throw new ArgumentNullException(nameof(workspace));
            }

            DeleteDirectoryIfPresent(workspace.CookRootPath);
            DeleteDirectoryIfPresent(workspace.PackageRootPath);
            DeleteDirectoryIfPresent(workspace.LayoutRootPath);

            Directory.CreateDirectory(workspace.CookRootPath);
            Directory.CreateDirectory(workspace.PackageRootPath);
            Directory.CreateDirectory(workspace.LayoutRootPath);
            Directory.CreateDirectory(workspace.VariantRootPath);
            Directory.CreateDirectory(workspace.LogsRootPath);
            Directory.CreateDirectory(workspace.BuilderWorkingRootPath);
        }

        static void DeleteDirectoryIfPresent(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }

            if (Directory.Exists(path)) {
                Directory.Delete(path, true);
            }
        }

        static void StageBuilderPackageSourceRoot(string packageRootPath, string builderWorkingRootPath) {
            if (string.IsNullOrWhiteSpace(packageRootPath)) {
                throw new ArgumentException("Package root path must be provided.", nameof(packageRootPath));
            } else if (string.IsNullOrWhiteSpace(builderWorkingRootPath)) {
                throw new ArgumentException("Builder working root path must be provided.", nameof(builderWorkingRootPath));
            }

            string fullPackageRootPath = Path.GetFullPath(packageRootPath);
            string fullBuilderWorkingRootPath = Path.GetFullPath(builderWorkingRootPath);
            string builderPackageSourceRootPath = Path.Combine(fullBuilderWorkingRootPath, "package-source");
            if (!Directory.Exists(fullPackageRootPath)) {
                throw new DirectoryNotFoundException($"Package root '{fullPackageRootPath}' was not found.");
            }

            DeleteDirectoryIfPresent(builderPackageSourceRootPath);
            CopyDirectoryTree(fullPackageRootPath, builderPackageSourceRootPath);
        }

        /// <summary>
        /// Builds the platform package request for a full build (<see cref="PlatformBuildExecutionScope.Full"/>).
        /// </summary>
        /// <returns>Full-scope package request.</returns>
        PlatformBuildRequest BuildRequest(
            EditorBuildQueueItemDocument queueItem,
            PlatformBuildManifest cookedManifest,
            string stagingRoot,
            string builderWorkingRoot,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            string selectedCodegenProfileId,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            string selectedMediaProfileId,
            string generatedCoreRootPath,
            string selectedStorageProfileId,
            string nativeObjectCacheRootPath,
            PlatformCookContext cookContext) {
            return BuildScopedRequest(
                queueItem,
                cookedManifest,
                stagingRoot,
                builderWorkingRoot,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                selectedCodegenProfileId,
                selectedCodegenOptionValues,
                selectedMediaProfileId,
                generatedCoreRootPath,
                selectedStorageProfileId,
                nativeObjectCacheRootPath,
                PlatformBuildExecutionScope.Full,
                cookContext);
        }

        /// <summary>
        /// Builds the platform package request from the staged cooked tree and the selected profiles, carrying the requested
        /// execution scope so the builder knows whether to run the whole pipeline or stop after cooking content.
        /// </summary>
        /// <returns>Package request for the requested execution scope.</returns>
        PlatformBuildRequest BuildScopedRequest(
            EditorBuildQueueItemDocument queueItem,
            PlatformBuildManifest cookedManifest,
            string stagingRoot,
            string builderWorkingRoot,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            string selectedCodegenProfileId,
            IReadOnlyDictionary<string, string> selectedCodegenOptionValues,
            string selectedMediaProfileId,
            string generatedCoreRootPath,
            string selectedStorageProfileId,
            string nativeObjectCacheRootPath,
            PlatformBuildExecutionScope executionScope,
            PlatformCookContext cookContext) {
            if (cookedManifest == null) {
                throw new ArgumentNullException(nameof(cookedManifest));
            }

            string[] stagedRuntimePaths = ResolveStagedRuntimeRelativePaths(stagingRoot, cookedManifest.CookedArtifacts);
            PlatformBuildPayloadReference[] stagedPayloadReferences = new PlatformBuildPayloadReference[stagedRuntimePaths.Length];
            HashSet<string> stagedRelativePaths = new(stagedRuntimePaths, StringComparer.Ordinal);
            for (int index = 0; index < stagedRuntimePaths.Length; index++) {
                string relativePath = stagedRuntimePaths[index];
                stagedPayloadReferences[index] = new PlatformBuildPayloadReference(relativePath, relativePath);
            }

            PlatformBuildArtifact[] stagedCookedArtifacts = ResolveStagedCookedArtifacts(cookedManifest.CookedArtifacts, stagedRelativePaths);

            PlatformBuildScene[] manifestScenes = new PlatformBuildScene[cookedManifest.Scenes.Length];
            for (int index = 0; index < cookedManifest.Scenes.Length; index++) {
                PlatformBuildScene scene = cookedManifest.Scenes[index];
                PlatformBuildPayloadReference[] payloadReferences = index == 0 ? stagedPayloadReferences : [];
                manifestScenes[index] = new PlatformBuildScene(
                    scene.SceneId,
                    scene.SceneName,
                    scene.SourceIdentity,
                    payloadReferences,
                    scene.ResolvedMetadata);
            }

            PlatformBuildManifest manifest = new(
                cookedManifest.ManifestVersion,
                cookedManifest.ProjectId,
                cookedManifest.ProjectVersion,
                cookedManifest.RequiredEngineVersion,
                cookedManifest.PlatformName,
                cookedManifest.PlatformVersion,
                cookedManifest.StartupSceneId,
                manifestScenes,
                cookedManifest.LooseAssets,
                stagedCookedArtifacts,
                cookedManifest.CodeModules,
                cookedManifest.ArtifactPlacements,
                cookedManifest.ContainerWritePlan,
                cookedManifest.PlatformCookWorkItems,
                cookedManifest.RuntimeFeatureManifest, cookedManifest.NumericPolicy);

            manifest.SceneLoadingBudgetMilliseconds = cookedManifest.SceneLoadingBudgetMilliseconds;
            manifest.Render2DTextCommandReuseMemoryBudgetBytes = cookedManifest.Render2DTextCommandReuseMemoryBudgetBytes;
            manifest.ShadowsEnabled = cookedManifest.ShadowsEnabled;
            manifest.PlatformSettingsConfiguration = cookedManifest.PlatformSettingsConfiguration;
            manifest.CookContext = cookedManifest.CookContext;
            manifest.LoadingScreenSceneId = cookedManifest.LoadingScreenSceneId;

            PlatformBuildTargetVariant[] targetVariants = [
                new PlatformBuildTargetVariant(
                    selectedBuildProfileId,
                    PlatformDescriptor.Id,
                    PlatformDescriptor.Id,
                    selectedBuildProfileId)
            ];

            PlatformCookProfile[] cookProfiles = [
                new PlatformCookProfile(
                    selectedBuildProfileId,
                    selectedBuildProfileId,
                    new PlatformCookProfileCapabilities(
                        PlatformDescriptor.Id,
                        selectedGraphicsProfileId,
                        ResolveAudioEncodingFamily(PlatformDescriptor.Id),
                        $"{PlatformDescriptor.Id}-scene-v1",
                        PlatformSerializationEndianness.LittleEndian))
            ];

            return new PlatformBuildRequest(
                cookContext,
                manifest,
                targetVariants,
                cookProfiles,
                queueItem.OutputDirectoryPath,
                builderWorkingRoot,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                selectedCodegenProfileId,
                queueItem.SelectedBuildOptionValues,
                queueItem.SelectedGraphicsOptionValues,
                selectedCodegenOptionValues,
                generatedCoreRootPath,
                selectedMediaProfileId,
                selectedStorageProfileId,
                queueItem.SelectedEnvironmentId,
                nativeObjectCacheRootPath,
                executionScope,
                ResolveProjectNativeIncludeDirectories(ProjectRootPath));
        }

        /// <summary>Publishes the project's conventional native header root only when that optional directory exists.</summary>
        /// <param name="projectRootPath">Source project root already owned by the build graph.</param>
        /// <returns>The existing absolute native directory, or an empty list for projects without native headers.</returns>
        internal static IReadOnlyList<string> ResolveProjectNativeIncludeDirectories(string projectRootPath) {
            if (string.IsNullOrWhiteSpace(projectRootPath)) {
                throw new ArgumentException("Source project root must be provided.", nameof(projectRootPath));
            }
            string nativeRoot = Path.GetFullPath(Path.Combine(projectRootPath, "native"));
            return Directory.Exists(nativeRoot) ? [nativeRoot] : Array.Empty<string>();
        }

        /// <summary>
        /// Produces a stable cache namespace from editor-controlled profile and code-generation inputs.
        /// </summary>
        /// <param name="queueItem">Resolved build request supplying build and graphics options.</param>
        /// <param name="buildProfileId">Selected native build profile.</param>
        /// <param name="graphicsProfileId">Selected graphics profile.</param>
        /// <param name="codegenProfileId">Selected code-generation profile.</param>
        /// <param name="environmentId">Authored runtime environment selected for this build.</param>
        /// <param name="builderDescriptor">Selected builder identity and version separating native toolchains.</param>
        /// <param name="codegenOptions">Effective code-generation option values.</param>
        /// <returns>Lowercase SHA-256 fingerprint separating native build inputs.</returns>
        internal static string ComputeNativeCacheFingerprint(
            string platformId, EditorBuildQueueItemDocument queueItem,
            string buildProfileId,
            string graphicsProfileId,
            string codegenProfileId,
            string environmentId,
            PlatformBuilderDescriptor builderDescriptor,
            IReadOnlyDictionary<string, string> codegenOptions,
            PlatformCookContext cookContext = null) {
            StringBuilder fingerprintInput = new();
            fingerprintInput.Append(platformId).Append('\n')
                .Append(buildProfileId).Append('\n')
                .Append(graphicsProfileId).Append('\n')
                .Append(codegenProfileId).Append('\n')
                .Append(environmentId).Append('\n')
                .Append(builderDescriptor.BuilderId).Append('@').Append(builderDescriptor.BuilderVersion).Append('\n');
            AppendFingerprintOptions(fingerprintInput, "build", queueItem.SelectedBuildOptionValues);
            AppendFingerprintOptions(fingerprintInput, "graphics", queueItem.SelectedGraphicsOptionValues);
            fingerprintInput.AppendLine("runtime-settings=" + queueItem.RuntimeSettingsFingerprint);
            fingerprintInput.AppendLine("cook-context=" + (cookContext?.CacheIdentity ?? string.Empty));
            NumericPrecisionPolicy policy = queueItem.NumericPolicy ?? throw new InvalidOperationException("Native generation requires a captured numeric policy.");
            fingerprintInput.AppendLine(policy.Identity);
            Dictionary<string, string> canonicalOptions = codegenOptions == null ? new() : new(codegenOptions);
            PlatformNumericPolicyResolver.ApplyToOptions(policy, canonicalOptions);
            AppendFingerprintOptions(fingerprintInput, "codegen", canonicalOptions);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprintInput.ToString()))).ToLowerInvariant();
        }

        /// <summary>
        /// Appends option keys and values in deterministic key order to one cache fingerprint input.
        /// </summary>
        /// <param name="fingerprintInput">Builder receiving the canonical input.</param>
        /// <param name="category">Option category name.</param>
        /// <param name="options">Option values to include.</param>
        static void AppendFingerprintOptions(
            StringBuilder fingerprintInput,
            string category,
            IReadOnlyDictionary<string, string> options) {
            if (options == null) {
                return;
            }
            foreach (KeyValuePair<string, string> option in options.OrderBy(pair => pair.Key, StringComparer.Ordinal)) {
                fingerprintInput.Append(category).Append(':').Append(option.Key).Append('=').Append(option.Value).Append('\n');
            }
        }

        /// <summary>
        /// Acquires an exclusive cross-process lock for one persistent native cache root.
        /// </summary>
        /// <param name="nativeCacheRootPath">Native cache root being built.</param>
        /// <returns>An open file stream that holds the lock until disposed.</returns>
        static FileStream AcquireNativeBuildLock(string nativeCacheRootPath) {
            string lockPath = Path.Combine(nativeCacheRootPath, ".editor-build.lock");
            while (true) {
                try {
                    return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                } catch (IOException exception) when ((exception.HResult & 0xFFFF) == 32 || (exception.HResult & 0xFFFF) == 33) {
                    Thread.Sleep(100);
                }
            }
        }

        /// <summary>
        /// Resolves generated files that are written by a platform builder after the editor mirrors generated core.
        /// </summary>
        /// <param name="generatedCoreRootPath">Fresh generated-core tree used to discover current per-type Vita deserializers.</param>
        /// <param name="generatedCoreCacheRootPath">Stable generated-core tree containing builder-owned outputs from prior builds.</param>
        /// <returns>Builder-owned relative paths that the editor must preserve during source synchronization.</returns>
        IReadOnlyCollection<string> ResolveBuilderOwnedGeneratedCorePaths(string generatedCoreRootPath, string generatedCoreCacheRootPath) {
            if (string.Equals(PlatformDescriptor.Id, "windows", StringComparison.OrdinalIgnoreCase)) {
                return EditorWindowsNativeBuildCache.BuilderOwnedRelativePaths;
            } else if (string.Equals(PlatformDescriptor.Id, "ps2", StringComparison.OrdinalIgnoreCase)) {
                return [
                    Path.Combine("runtime", "runtime_ps2_asset_path_manifest.hpp"),
                    Path.Combine("runtime", "runtime_ps2_asset_path_manifest.cpp"),
                    Path.Combine("runtime", "runtime_scene_catalog_manifest.hpp"),
                    Path.Combine("runtime", "runtime_scene_catalog_manifest.cpp")
                ];
            } else if (string.Equals(PlatformDescriptor.Id, "gamecube", StringComparison.OrdinalIgnoreCase)) {
                return [
                    Path.Combine("runtime", "gamecube_runtime_scene_manifest.hpp"),
                    Path.Combine("runtime", "gamecube_runtime_scene_manifest.inl")
                ];
            } else if (string.Equals(PlatformDescriptor.Id, "wii", StringComparison.OrdinalIgnoreCase)) {
                return [
                    Path.Combine("runtime", "wii_runtime_scene_manifest.hpp"),
                    Path.Combine("runtime", "wii_runtime_scene_manifest.inl")
                ];
            } else if (string.Equals(PlatformDescriptor.Id, "wiiu", StringComparison.OrdinalIgnoreCase)) {
                return [Path.Combine("runtime", "wiiu_runtime_scene_manifest.hpp")];
            } else if (string.Equals(PlatformDescriptor.Id, "n64", StringComparison.OrdinalIgnoreCase)) {
                return [
                    "n64_runtime_scene_catalog.hpp",
                    "n64_runtime_scene_catalog.cpp"
                ];
            } else if (string.Equals(PlatformDescriptor.Id, "switch", StringComparison.OrdinalIgnoreCase)) {
                return [
                    Path.Combine("runtime", "runtime_startup_manifest.hpp"),
                    Path.Combine("runtime", "runtime_startup_manifest.cpp"),
                    Path.Combine("runtime", "runtime_scene_catalog_manifest.hpp"),
                    Path.Combine("runtime", "runtime_scene_catalog_manifest.cpp"),
                    Path.Combine("runtime", "runtime_code_module_manifest.hpp"),
                    Path.Combine("runtime", "runtime_code_module_manifest.cpp"),
                    Path.Combine("runtime", "runtime_physics3d_scene_feature_manifest.hpp"),
                    Path.Combine("runtime", "runtime_physics3d_scene_feature_manifest.cpp"),
                    Path.Combine("runtime", "runtime_standard_platform_input_manifest.hpp"),
                    Path.Combine("runtime", "runtime_standard_platform_input_manifest.cpp"),
                    "helengine_core_unity.cpp"
                ];
            } else if (string.Equals(PlatformDescriptor.Id, "psp", StringComparison.OrdinalIgnoreCase)) {
                return [
                    Path.Combine("runtime", "runtime_startup_manifest.hpp"),
                    Path.Combine("runtime", "runtime_startup_manifest.cpp"),
                    Path.Combine("runtime", "runtime_scene_catalog_manifest.hpp"),
                    Path.Combine("runtime", "runtime_scene_catalog_manifest.cpp")
                ];
            } else if (string.Equals(PlatformDescriptor.Id, "psvita", StringComparison.OrdinalIgnoreCase)
                || string.Equals(PlatformDescriptor.Id, "ps-vita", StringComparison.OrdinalIgnoreCase)) {
                List<string> builderOwnedPaths = [
                    "GeneratedRuntimeComponentDeserializerRegistration.hpp",
                    "GeneratedRuntimeComponentDeserializerRegistration.cpp",
                    "PsVitaUnsupportedRuntimeComponent.hpp",
                    "PsVitaUnsupportedRuntimeComponent.cpp",
                    "PsVitaUnsupportedRuntimeComponentDeserializer.hpp",
                    "PsVitaUnsupportedRuntimeComponentDeserializer.cpp",
                    "psvita-generated-runtime-deserializers.manifest",
                    Path.Combine("runtime", "runtime_code_module_manifest.cpp"),
                    Path.Combine("runtime", "runtime_scene_catalog_manifest.cpp"),
                    Path.Combine("runtime", "runtime_startup_manifest.cpp"),
                    "helengine_core_unity.cpp"
                ];
                foreach (string generatedRootPath in new[] { generatedCoreRootPath, generatedCoreCacheRootPath }) {
                    if (!Directory.Exists(generatedRootPath)) {
                        continue;
                    }
                    foreach (string generatedPath in Directory.EnumerateFiles(generatedRootPath, "*", SearchOption.AllDirectories)) {
                        string fileName = Path.GetFileName(generatedPath);
                        if (fileName.StartsWith("GeneratedRuntime", StringComparison.Ordinal)
                            && (fileName.EndsWith("Deserializer.hpp", StringComparison.Ordinal)
                                || fileName.EndsWith("Deserializer.cpp", StringComparison.Ordinal))) {
                            builderOwnedPaths.Add(Path.GetRelativePath(generatedRootPath, generatedPath));
                        }
                    }
                }
                return builderOwnedPaths;
            }

            return Array.Empty<string>();
        }

        /// <summary>
        /// Resolves the default audio encoding family produced by the selected platform's first shared cook profile.
        /// </summary>
        /// <param name="platformId">Stable target platform identifier.</param>
        /// <returns>Audio encoding family identifier advertised to downstream build stages.</returns>
        static string ResolveAudioEncodingFamily(string platformId) {
            if (string.IsNullOrWhiteSpace(platformId)) {
                return "pcm-buffered";
            }

            if (string.Equals(platformId, "windows", StringComparison.OrdinalIgnoreCase)
                || string.Equals(platformId, "wiiu", StringComparison.OrdinalIgnoreCase)
                || string.Equals(platformId, "switch", StringComparison.OrdinalIgnoreCase)) {
                return "pcm-streamed";
            }

            if (string.Equals(platformId, "ds", StringComparison.OrdinalIgnoreCase)) {
                return "adpcm-buffered";
            }

            return "pcm-buffered";
        }

        static string BuildFailureMessage(PlatformBuildReport report) {
            if (report == null) {
                return "Build failed with no report.";
            }

            PlatformBuildDiagnostic diagnostic = report.Diagnostics?.FirstOrDefault();
            if (diagnostic != null && !string.IsNullOrWhiteSpace(diagnostic.Message)) {
                return diagnostic.Message;
            }

            PlatformBuildItemOutcome failedSceneOutcome = report.SceneOutcomes?.FirstOrDefault(outcome => outcome?.OutcomeKind == PlatformBuildItemOutcomeKind.Failed);
            if (failedSceneOutcome != null) {
                return $"Build failed for scene '{failedSceneOutcome.ItemId}'.";
            }

            PlatformBuildItemOutcome failedLooseAssetOutcome = report.LooseAssetOutcomes?.FirstOrDefault(outcome => outcome?.OutcomeKind == PlatformBuildItemOutcomeKind.Failed);
            if (failedLooseAssetOutcome != null) {
                return $"Build failed for asset '{failedLooseAssetOutcome.ItemId}'.";
            }

            return "Build failed.";
        }

        /// <summary>
        /// Builds one human-readable runtime feature summary from the generated conversion report when it is available.
        /// </summary>
        /// <param name="generatedCoreRootPath">Absolute generated-core root path that may contain the conversion report.</param>
        /// <returns>Human-readable feature summary, or an empty string when no report is available.</returns>
        static string BuildDetectedFeatureSummary(string generatedCoreRootPath) {
            if (string.IsNullOrWhiteSpace(generatedCoreRootPath)) {
                return string.Empty;
            }

            string reportPath = Path.Combine(generatedCoreRootPath, "cpp-conversion-report.json");
            if (!File.Exists(reportPath)) {
                return string.Empty;
            }

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(reportPath));
            if (!document.RootElement.TryGetProperty("buildFeatures", out JsonElement buildFeatures)
                || !buildFeatures.TryGetProperty("decisions", out JsonElement decisions)
                || decisions.ValueKind != JsonValueKind.Array) {
                return string.Empty;
            }

            List<string> enabledFeatures = [];
            List<string> disabledFeatures = [];
            foreach (JsonElement decision in decisions.EnumerateArray()) {
                if (!TryReadFeatureDecision(decision, out string featureName, out bool enabled, out string origin)) {
                    continue;
                }

                string description = $"{featureName} ({origin})";
                if (enabled) {
                    enabledFeatures.Add(description);
                } else {
                    disabledFeatures.Add(description);
                }
            }

            if (enabledFeatures.Count == 0 && disabledFeatures.Count == 0) {
                return string.Empty;
            }

            StringBuilder summaryBuilder = new();
            if (enabledFeatures.Count > 0) {
                summaryBuilder.Append("Enabled runtime features: ");
                summaryBuilder.Append(string.Join(", ", enabledFeatures));
                summaryBuilder.Append('.');
            }

            if (disabledFeatures.Count > 0) {
                if (summaryBuilder.Length > 0) {
                    summaryBuilder.Append(' ');
                }

                summaryBuilder.Append("Disabled runtime features: ");
                summaryBuilder.Append(string.Join(", ", disabledFeatures));
                summaryBuilder.Append('.');
            }

            return summaryBuilder.ToString();
        }

        /// <summary>
        /// Attempts to read one build-feature decision from the generated conversion report.
        /// </summary>
        /// <param name="decision">JSON element that may describe one feature decision.</param>
        /// <param name="featureName">Resolved feature name when present.</param>
        /// <param name="enabled">Resolved enabled state when present.</param>
        /// <param name="origin">Resolved decision origin when present.</param>
        /// <returns>True when the decision payload is complete and valid.</returns>
        static bool TryReadFeatureDecision(JsonElement decision, out string featureName, out bool enabled, out string origin) {
            featureName = string.Empty;
            enabled = false;
            origin = string.Empty;

            if (!decision.TryGetProperty("feature", out JsonElement featureElement)
                || !decision.TryGetProperty("enabled", out JsonElement enabledElement)
                || !decision.TryGetProperty("origin", out JsonElement originElement)
                || (enabledElement.ValueKind != JsonValueKind.False && enabledElement.ValueKind != JsonValueKind.True)) {
                return false;
            }

            featureName = featureElement.GetString() ?? string.Empty;
            origin = originElement.GetString() ?? string.Empty;
            enabled = enabledElement.GetBoolean();
            return !string.IsNullOrWhiteSpace(featureName) && !string.IsNullOrWhiteSpace(origin);
        }

        /// <summary>
        /// Appends one optional feature summary beneath an existing build result message.
        /// </summary>
        /// <param name="message">Primary build result message.</param>
        /// <param name="featureSummary">Optional feature summary.</param>
        /// <returns>Combined build result message.</returns>
        static string AppendFeatureSummary(string message, string featureSummary) {
            if (string.IsNullOrWhiteSpace(featureSummary)) {
                return message;
            }

            return message + Environment.NewLine + featureSummary;
        }

        static string NormalizeRelativePath(string relativePath) {
            return relativePath.Replace(Path.DirectorySeparatorChar, '/');
        }

        static string NormalizeStagedManifestRelativePath(string stagingRoot, string relativePath) {
            if (string.IsNullOrWhiteSpace(stagingRoot)) {
                throw new ArgumentException("Staging root path must be provided.", nameof(stagingRoot));
            }
            if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new ArgumentException("Relative path must be provided.", nameof(relativePath));
            }

            string normalizedRelativePath = NormalizeRelativePath(relativePath);
            string stagingRootName = Path.GetFileName(Path.GetFullPath(stagingRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.Equals(stagingRootName, "cooked", StringComparison.OrdinalIgnoreCase)) {
                return "cooked/" + normalizedRelativePath;
            }

            return normalizedRelativePath;
        }

        /// <summary>Inventories cooked files and explicitly declared runtime artifacts from the final package without treating generated code as content.</summary>
        /// <param name="stagingRoot">Package root containing the outputs of container and declared-artifact staging.</param>
        /// <param name="cookedArtifacts">Authoritative declarations that retain selected runtime paths outside the cooked tree.</param>
        /// <returns>Sorted canonical runtime paths visible to the builder and scene preload manifest.</returns>
        static string[] ResolveStagedRuntimeRelativePaths(string stagingRoot, IReadOnlyList<PlatformBuildArtifact> cookedArtifacts) {
            if (cookedArtifacts == null) {
                throw new ArgumentNullException(nameof(cookedArtifacts));
            }
            HashSet<string> declaredPaths = new(cookedArtifacts.Select(artifact =>
                CanonicalPackagedAssetPath.ValidateCanonical(artifact.RelativePath)), StringComparer.Ordinal);
            return Directory.GetFiles(stagingRoot, "*", SearchOption.AllDirectories)
                .Select(path => NormalizeStagedManifestRelativePath(stagingRoot, NormalizeRelativePath(Path.GetRelativePath(stagingRoot, path))))
                .Where(path => path.StartsWith("cooked/", StringComparison.Ordinal) || declaredPaths.Contains(path))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();
        }

        static PlatformBuildArtifact[] ResolveStagedCookedArtifacts(PlatformBuildArtifact[] cookedArtifacts, ISet<string> stagedRelativePaths) {
            if (cookedArtifacts == null || cookedArtifacts.Length == 0) {
                return [];
            }
            if (stagedRelativePaths == null) {
                throw new ArgumentNullException(nameof(stagedRelativePaths));
            }

            List<PlatformBuildArtifact> stagedArtifacts = [];
            for (int index = 0; index < cookedArtifacts.Length; index++) {
                PlatformBuildArtifact artifact = cookedArtifacts[index];
                if (artifact == null || string.IsNullOrWhiteSpace(artifact.RelativePath)) {
                    continue;
                }

                if (!stagedRelativePaths.Contains(artifact.RelativePath)) {
                    throw new FileNotFoundException("Required cooked runtime artifact was omitted from staging: " + artifact.RelativePath, artifact.RelativePath);
                }

                stagedArtifacts.Add(artifact);
            }

            return [.. stagedArtifacts];
        }

        static PlatformBuildManifest ReplaceCodeModules(PlatformBuildManifest manifest, PlatformBuildCodeModule[] codeModules) {
            if (manifest == null) {
                throw new ArgumentNullException(nameof(manifest));
            }

            PlatformBuildManifest updatedManifest = new PlatformBuildManifest(
                manifest.ManifestVersion,
                manifest.ProjectId,
                manifest.ProjectVersion,
                manifest.RequiredEngineVersion,
                manifest.PlatformName,
                manifest.PlatformVersion,
                manifest.StartupSceneId,
                manifest.Scenes,
                manifest.LooseAssets,
                manifest.CookedArtifacts,
                codeModules ?? [],
                manifest.ArtifactPlacements,
                manifest.ContainerWritePlan,
                manifest.PlatformCookWorkItems,
                manifest.RuntimeFeatureManifest, manifest.NumericPolicy);
            updatedManifest.StandardPlatformInputConfiguration = manifest.StandardPlatformInputConfiguration;
            updatedManifest.CookContext = manifest.CookContext;
            return updatedManifest;
        }

        static string ResolveSelectedBuildProfileId(EditorBuildQueueItemDocument queueItem, EditorPlatformBuildSelectionModel selectionModel) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }
            if (selectionModel == null) {
                throw new ArgumentNullException(nameof(selectionModel));
            }

            if (!string.IsNullOrWhiteSpace(queueItem.SelectedBuildProfileId)) {
                PlatformBuildProfileDefinition requestedBuildProfile = selectionModel.ResolveBuildProfile(queueItem.SelectedBuildProfileId);
                if (requestedBuildProfile != null) {
                    return requestedBuildProfile.ProfileId;
                }
            }

            if (queueItem.DebugBuild) {
                PlatformBuildProfileDefinition requestedDebugProfile = selectionModel.ResolveBuildProfile("debug");
                if (requestedDebugProfile != null) {
                    return requestedDebugProfile.ProfileId;
                }
            } else {
                PlatformBuildProfileDefinition requestedReleaseProfile = selectionModel.ResolveBuildProfile("release");
                if (requestedReleaseProfile != null) {
                    return requestedReleaseProfile.ProfileId;
                }
            }

            PlatformBuildProfileDefinition fallbackBuildProfile = selectionModel.ResolveBuildProfile(string.Empty);
            if (fallbackBuildProfile != null) {
                return fallbackBuildProfile.ProfileId;
            }

            return queueItem.DebugBuild ? "debug" : "release";
        }

        static string ResolveSelectedGraphicsProfileId(
            EditorBuildQueueItemDocument queueItem,
            string selectedBuildProfileId,
            EditorPlatformBuildSelectionModel selectionModel) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }
            if (selectionModel == null) {
                throw new ArgumentNullException(nameof(selectionModel));
            }

            PlatformBuildProfileDefinition resolvedBuildProfile = selectionModel.ResolveBuildProfile(selectedBuildProfileId);
            if (resolvedBuildProfile != null && !string.IsNullOrWhiteSpace(resolvedBuildProfile.GraphicsProfileId)) {
                return resolvedBuildProfile.GraphicsProfileId;
            }

            if (!string.IsNullOrWhiteSpace(queueItem.SelectedGraphicsProfileId)) {
                PlatformGraphicsProfileDefinition selectedGraphicsProfile = selectionModel.ResolveGraphicsProfile(queueItem.SelectedGraphicsProfileId);
                if (selectedGraphicsProfile != null) {
                    return selectedGraphicsProfile.ProfileId;
                }
            }

            PlatformGraphicsProfileDefinition defaultGraphicsProfile = selectionModel.ResolveGraphicsProfile(string.Empty);
            if (defaultGraphicsProfile != null) {
                return defaultGraphicsProfile.ProfileId;
            }

            return string.Empty;
        }

        static string ResolveSelectedCodegenProfileId(
            EditorBuildQueueItemDocument queueItem,
            string selectedBuildProfileId,
            EditorPlatformBuildSelectionModel selectionModel) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }
            if (selectionModel == null) {
                throw new ArgumentNullException(nameof(selectionModel));
            }

            if (!string.IsNullOrWhiteSpace(queueItem.SelectedCodegenProfileId)) {
                PlatformCodegenProfileDefinition selectedCodegenProfile = selectionModel.ResolveCodegenProfile(queueItem.SelectedCodegenProfileId);
                if (selectedCodegenProfile != null) {
                    return selectedCodegenProfile.ProfileId;
                }
            }

            PlatformBuildProfileDefinition resolvedBuildProfile = selectionModel.ResolveBuildProfile(selectedBuildProfileId);
            if (resolvedBuildProfile != null && !string.IsNullOrWhiteSpace(resolvedBuildProfile.CodegenProfileId)) {
                return resolvedBuildProfile.CodegenProfileId;
            }

            PlatformCodegenProfileDefinition defaultCodegenProfile = selectionModel.ResolveCodegenProfile(string.Empty);
            if (defaultCodegenProfile != null) {
                return defaultCodegenProfile.ProfileId;
            }

            return string.Empty;
        }

        static string ResolveSelectedMediaProfileId(EditorBuildQueueItemDocument queueItem, EditorPlatformBuildSelectionModel selectionModel) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }
            if (selectionModel == null) {
                throw new ArgumentNullException(nameof(selectionModel));
            }

            if (!string.IsNullOrWhiteSpace(queueItem.SelectedMediaProfileId)) {
                PlatformMediaProfileDefinition requestedMediaProfile = selectionModel.ResolveMediaProfile(queueItem.SelectedMediaProfileId);
                if (requestedMediaProfile != null) {
                    return requestedMediaProfile.ProfileId;
                }
            }

            PlatformMediaProfileDefinition defaultMediaProfile = selectionModel.ResolveMediaProfile(string.Empty);
            return defaultMediaProfile?.ProfileId ?? string.Empty;
        }

        static string ResolveSelectedStorageProfileId(EditorBuildQueueItemDocument queueItem, EditorPlatformBuildSelectionModel selectionModel) {
            if (queueItem == null) {
                throw new ArgumentNullException(nameof(queueItem));
            }
            if (selectionModel == null) {
                throw new ArgumentNullException(nameof(selectionModel));
            }

            if (!string.IsNullOrWhiteSpace(queueItem.SelectedStorageProfileId)) {
                PlatformStorageProfileDefinition requestedStorageProfile = selectionModel.ResolveStorageProfile(queueItem.SelectedStorageProfileId);
                if (requestedStorageProfile != null) {
                    return requestedStorageProfile.ProfileId;
                }
            }

            PlatformStorageProfileDefinition defaultStorageProfile = selectionModel.ResolveStorageProfile(string.Empty);
            return defaultStorageProfile?.ProfileId ?? string.Empty;
        }

    }
}
