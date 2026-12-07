using helengine.baseplatform.Builders;
using helengine.baseplatform.Definitions;
using helengine.baseplatform.Manifest;
using helengine.baseplatform.Paths;
using helengine.baseplatform.Requests;
using helengine.baseplatform.Results;

namespace helengine.editor {
    /// <summary>
    /// Packages selected editor scenes and their required runtime assets into one Windows player content root.
    /// </summary>
    public sealed class EditorPlatformBuildScenePackager : IDisposable {
        /// <summary>Effective backend output selected before cook; unresolved metrics remain null and Cook reports them.</summary>
        public PlatformLayoutTarget LayoutTarget { get; set; }

        /// <summary>Gets or sets the build's captured numeric policy and forwards it to dependent component producers.</summary>
        public NumericPrecisionPolicy NumericPolicy {
            get { return TransformService.NumericPolicy; }
            set { RealBinaryCodec.ValidatePolicy(value); TransformService.NumericPolicy = value; }
        }


        /// <summary>Accumulates the current scene's resolved outputs independently of global artifact deduplication.</summary>
        HashSet<string> CurrentSceneCookedPaths;

        /// <summary>Identifies the packaged root used to turn output writes into canonical relative dependencies.</summary>
        string CurrentCookRootPath;
        /// <summary>
        /// Current payload version for serialized camera component scene records.
        /// </summary>
        const byte CameraComponentPayloadVersion = 3;

        /// <summary>
        /// Stable serialized component id for mesh components.
        /// </summary>
        const string MeshComponentTypeId = "helengine.MeshComponent";

        /// <summary>
        /// Stable serialized component id for camera components.
        /// </summary>
        const string CameraComponentTypeId = "helengine.CameraComponent";

        /// <summary>
        /// Stable serialized component id for FPS overlay components.
        /// </summary>
        const string FPSComponentTypeId = "helengine.FPSComponent";

        /// <summary>
        /// Stable serialized component id for text components.
        /// </summary>
        const string TextComponentTypeId = "helengine.TextComponent";

        /// <summary>
        /// Stable serialized component id for 3D rigid-body components.
        /// </summary>
        const string RigidBody3DComponentTypeId = "helengine.RigidBody3DComponent";

        /// <summary>
        /// Stable serialized component id for 3D box collider components.
        /// </summary>
        const string BoxCollider3DComponentTypeId = "helengine.BoxCollider3DComponent";

        /// <summary>
        /// Stable serialized component id for 3D kinematic-motion components.
        /// </summary>
        const string KinematicMotion3DComponentTypeId = "helengine.KinematicMotion3DComponent";

        /// <summary>
        /// Stable serialized component id for 3D character-controller components.
        /// </summary>
        const string CharacterController3DComponentTypeId = "helengine.CharacterController3DComponent";

        /// <summary>
        /// Default target platform id used by Windows-packager overloads that do not supply explicit platform metadata.
        /// </summary>
        const string DefaultTargetPlatformId = "windows";

        /// <summary>
        /// Runtime scene layer used by the current Windows player loader for materialized entities.
        /// </summary>
        const ushort RuntimeSceneLayerMask = 0b00000001;

        /// <summary>
        /// Stable generated-asset provider id used by engine-generated scene references.
        /// </summary>
        const string EngineGeneratedProviderId = "engine";

        /// <summary>
        /// Generated provider id reserved for the editor's built-in font asset.
        /// </summary>
        const string EditorGeneratedProviderId = "editor";

        /// <summary>
        /// Stable asset id used for the editor's built-in font asset.
        /// </summary>
        const string EditorFontAssetId = "ui-font";

        /// <summary>
        /// Packaged relative path used for the editor's built-in font asset.
        /// </summary>
        const string EditorFontRelativePath = "cooked/fonts/default.hefont";

        /// <summary>
        /// Generated source-texture path written under the build root so builder-owned font-atlas cooking can externalize the editor default font atlas.
        /// </summary>
        const string EditorFontGeneratedAtlasSourceRelativePath = "generated/editor/fonts/default-font-atlas.hasset";

        /// <summary>
        /// Packaged relative path used for the editor default font atlas when the selected platform externalizes font atlases through builder-owned cooking.
        /// </summary>
        const string EditorFontAtlasTextureRelativePath = "cooked/fonts/default.hetex";

        /// <summary>
        /// Stable generated model asset id for the built-in cube primitive.
        /// </summary>
        const string CubeGeneratedAssetId = EngineGeneratedModelCache.CubeAssetId;

        /// <summary>
        /// Stable generated model asset id for the built-in plane primitive.
        /// </summary>
        const string PlaneGeneratedAssetId = EngineGeneratedModelCache.PlaneAssetId;

        /// <summary>
        /// Stable generated model asset id for the built-in sphere primitive.
        /// </summary>
        const string SphereGeneratedAssetId = EngineGeneratedModelCache.SphereAssetId;

        /// <summary>
        /// Stable generated material asset id for the built-in standard material.
        /// </summary>
        const string StandardGeneratedMaterialAssetId = "engine:material:standard";
        /// <summary>
        /// Shader source file used by the packaged generated standard material.
        /// </summary>
        const string StandardShaderFileName = "ForwardStandardShader.hlsl";

        /// <summary>
        /// Stable shader asset identifier used by the packaged standard material.
        /// </summary>
        const string StandardShaderAssetId = "ForwardStandardShader";

        /// <summary>
        /// Vertex program name used by the packaged generated standard material.
        /// </summary>
        const string StandardVertexProgramName = "ForwardStandardShader.vs";

        /// <summary>
        /// Pixel program name used by the packaged generated standard material.
        /// </summary>
        const string StandardPixelProgramName = "ForwardStandardShader.ps";

        /// <summary>
        /// Field id used to toggle custom shader overrides in the material schema.
        /// </summary>
        const string UseCustomShaderFieldId = "use-custom-shader";

        /// <summary>
        /// Field id used for the shader asset identifier in the material schema.
        /// </summary>
        const string ShaderAssetIdFieldId = "shader-asset-id";

        /// <summary>
        /// Field id used for the vertex program identifier in the material schema.
        /// </summary>
        const string VertexProgramFieldId = "vertex-program";

        /// <summary>
        /// Field id used for the pixel program identifier in the material schema.
        /// </summary>
        const string PixelProgramFieldId = "pixel-program";

        /// <summary>
        /// Field id used for the mesh-derived variant forwarded to the builder.
        /// </summary>
        const string VariantFieldId = "variant";

        /// <summary>
        /// Schema id used by the standard Windows material path.
        /// </summary>
        const string StandardShaderSchemaId = "standard-shader";

        /// <summary>
        /// Mesh-derived material variant used by scene packaging.
        /// </summary>
        const string MeshVariantName = "Mesh";

        /// <summary>
        /// Shader variant name used by the packaged generated standard material.
        /// </summary>
        const string StandardShaderVariantName = "default";

        /// <summary>
        /// Relative packaged material path used by generated primitive scenes.
        /// </summary>
        const string StandardGeneratedMaterialRelativePath = "cooked/engine/materials/standard.hasset";

        /// <summary>
        /// Absolute project root that owns the source `assets` folder.
        /// </summary>
        readonly string ProjectRootPath;

        /// <summary>
        /// Built-in shader compiler/cache borrowed from the owning editor or build session.
        /// </summary>
        readonly EditorBuiltInShaderAssetLibrary BuiltInShaderAssetLibrary;

        /// <summary>
        /// Absolute source assets root used to resolve project-relative scene ids and file-backed asset references.
        /// </summary>
        readonly string AssetsRootPath;

        /// <summary>
        /// Content manager used to load serialized scene and material assets from the project.
        /// </summary>
        readonly ContentManager ProjectContentManager;

        /// <summary>
        /// Asset import manager used to resolve file-backed source models into processed `ModelAsset` payloads.
        /// </summary>
        readonly AssetImportManager AssetImportManager;
        /// <summary>
        /// Editor-side cache service that materializes platform-specific packaged font variants beneath the project cache root.
        /// </summary>
        readonly EditorPlatformFontVariantCacheService PlatformFontVariantCacheService;
        /// <summary>
        /// Service used to load per-platform material settings sidecars for packaged material assets.
        /// </summary>
        readonly MaterialAssetSettingsService MaterialAssetSettingsService;
        /// <summary>
        /// Target platform id whose material settings should drive packaged mirrored material payloads.
        /// </summary>
        readonly string TargetPlatformId;
        /// <summary>
        /// Builder used to translate schema-driven material settings into cooked runtime material bytes.
        /// </summary>
        readonly IPlatformAssetBuilder MaterialBuilder;
        /// <summary>
        /// Selected build profile id for the current packaging operation.
        /// </summary>
        readonly string SelectedBuildProfileId;
        /// <summary>
        /// Selected graphics profile id for the current packaging operation.
        /// </summary>
        readonly string SelectedGraphicsProfileId;

        /// <summary>
        /// Selected nested environment id for the current packaging operation.
        /// </summary>
        readonly string SelectedEnvironmentId;

        /// <summary>
        /// Resolver used to turn a packaging target into its override scope path under an entity's level order.
        /// </summary>
        readonly EditorOverrideScopeResolver OverrideScopeResolver;

        /// <summary>
        /// Resolver used to obtain processed `ModelAsset` payloads for file-backed source models.
        /// </summary>
        readonly EditorFileSystemModelResolver FileSystemModelResolver;

        /// <summary>
        /// Material-reported shader dependencies including selected program-pair lookup keys.
        /// </summary>
        readonly List<PlatformShaderDependency> ReferencedShaderDependencies;
        /// <summary>
        /// Builder-owned platform cook work items discovered while packaging the current scene set.
        /// </summary>
        readonly List<PlatformCookWorkItem> PlatformCookWorkItems;
        /// <summary>
        /// Explicit declarations for material and shader files written while packaging the current scene set.
        /// </summary>
        readonly List<PlatformCookedArtifactDeclaration> CookedArtifactDeclarations;

        /// <summary>
        /// Importer registrations supplied by the editor host for source-backed asset loading.
        /// </summary>
        readonly IReadOnlyList<IAssetImporterRegistration> Importers;

        /// <summary>
        /// Fast lookup used to deduplicate complete material shader dependencies while preserving discovery order.
        /// </summary>
        readonly HashSet<string> ReferencedShaderDependencyKeys;
        /// <summary>
        /// Fast lookup used to deduplicate platform cook work items while preserving discovery order.
        /// </summary>
        readonly HashSet<string> PlatformCookWorkItemIds;
        /// <summary>
        /// Lookup used to reject conflicting declarations for the same cooked output path.
        /// </summary>
        readonly Dictionary<string, PlatformCookedArtifactDeclaration> CookedArtifactDeclarationsByPath;

        /// <summary>
        /// Builder-provided component support metadata keyed by serialized type id.
        /// </summary>
        readonly Dictionary<string, PlatformComponentSupportRule> ComponentSupportRulesByTypeId;

        /// <summary>
        /// Platform identifier used for diagnostics.
        /// </summary>
        readonly string PlatformId;
        /// <summary>
        /// Platform definition that publishes builder-owned asset cook capabilities for the current packaging target.
        /// </summary>
        readonly PlatformDefinition PlatformDefinition;
        /// <summary>
        /// Component persistence registry used to materialize editor-authored component payloads needed during packaging transforms.
        /// </summary>
        readonly ComponentPersistenceRegistry PersistenceRegistry;

        /// <summary>
        /// Shared transform service used when platform support rules mark a component as transformable.
        /// </summary>
        readonly SceneComponentPackagingTransformService TransformService;
        /// <summary>
        /// Expands blueprint instances into ordinary serialized scene entities before the packaged asset is rewritten.
        /// </summary>
        readonly BlueprintPackagedSceneExpansionService BlueprintExpansionService;

        /// <summary>
        /// Packaged editor font asset used when scenes reference the built-in editor font.
        /// </summary>
        readonly FontAsset DefaultFontAsset;
        /// <summary>
        /// Hasher used to compute stable source and settings hashes for builder-owned platform cook work items.
        /// </summary>
        readonly AssetFileHasher FileHasher;
        /// <summary>
        /// Resolves editor-authored animation clips into flat platform-specific runtime clips before packaging writes them into the player content root.
        /// </summary>
        readonly AnimationClipPlatformResolutionService AnimationClipPlatformResolutionService;

        /// <summary>
        /// Initializes one Windows scene packager with an explicit session-owned shader library.
        /// </summary>
        public EditorPlatformBuildScenePackager(string projectRootPath, EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                Array.Empty<IAssetImporterRegistration>(),
                null,
                null,
                null,
                null,
                 string.Empty,
                 string.Empty,
                null,
                builtInShaderAssetLibrary) {
        }

        /// <summary>
        /// Initializes one scene packager with importer registrations and an explicit session-owned shader library.
        /// </summary>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                importers,
                null,
                null,
                null,
                null,
                string.Empty,
                string.Empty,
                null,
                builtInShaderAssetLibrary) {
        }

        /// <summary>
        /// Initializes one scene packager with an explicit session-owned shader library.
        /// </summary>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            FontAsset defaultFontAsset,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                importers,
                null,
                null,
                 defaultFontAsset,
                 null,
                 string.Empty,
                 string.Empty,
                null,
                builtInShaderAssetLibrary) {
        }

        /// <summary>
        /// Initializes one scene packager with a text-sprite bake service and an explicit session-owned shader library.
        /// </summary>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            FontAsset defaultFontAsset,
            ITextComponentSpriteBakeService textComponentSpriteBakeService,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                importers,
                null,
                null,
                defaultFontAsset,
                null,
                string.Empty,
                string.Empty,
                null,
                builtInShaderAssetLibrary,
                textComponentSpriteBakeService) {
        }

        /// <summary>
        /// Initializes one scene packager for a target platform and optional environment with an explicit session-owned shader library.
        /// </summary>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            string targetPlatformId,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary,
            string selectedEnvironmentId = "")
            : this(
                projectRootPath,
                importers,
                targetPlatformId,
                null,
                null,
                null,
                string.Empty,
                string.Empty,
                null,
                builtInShaderAssetLibrary,
                null,
                selectedEnvironmentId) {
        }

        /// <summary>
        /// Initializes one scene packager for a platform definition with an explicit session-owned shader library.
        /// </summary>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            PlatformDefinition platformDefinition,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                importers,
                platformDefinition?.PlatformId,
                platformDefinition,
                null,
                null,
                string.Empty,
                string.Empty,
                null,
                builtInShaderAssetLibrary) {
        }

        /// <summary>
        /// Initializes one scene packager with platform metadata and an explicit session-owned shader library.
        /// </summary>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            PlatformDefinition platformDefinition,
            FontAsset defaultFontAsset,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                importers,
                platformDefinition?.PlatformId,
                 platformDefinition,
                 defaultFontAsset,
                 null,
                 string.Empty,
                 string.Empty,
                 null,
                 builtInShaderAssetLibrary) {
        }

        /// <summary>
        /// Initializes one scene packager with platform metadata, a default font, a script resolver, and an explicit session-owned shader library.
        /// </summary>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            PlatformDefinition platformDefinition,
            FontAsset defaultFontAsset,
            IScriptTypeResolver scriptTypeResolver,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                importers,
                platformDefinition?.PlatformId,
                platformDefinition,
                defaultFontAsset,
                null,
                string.Empty,
                string.Empty,
                scriptTypeResolver,
                builtInShaderAssetLibrary) {
        }

        /// <summary>
        /// Initializes one scene packager for the supplied project root, importer registrations, platform id, optional platform definition, and default font asset.
        /// </summary>
        /// <param name="projectRootPath">Absolute or relative project root path.</param>
        /// <param name="importers">Importer registrations supplied by the editor host.</param>
        /// <param name="targetPlatformId">Platform id that should be reported to the asset-import pipeline.</param>
        /// <param name="platformDefinition">Optional builder-provided platform definition that carries support metadata.</param>
        /// <param name="defaultFontAsset">Packaged default font asset used by player builds.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            string targetPlatformId,
            PlatformDefinition platformDefinition,
            FontAsset defaultFontAsset,
            IScriptTypeResolver scriptTypeResolver,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                importers,
                targetPlatformId,
                platformDefinition,
                defaultFontAsset,
                null,
                string.Empty,
                string.Empty,
                scriptTypeResolver,
                builtInShaderAssetLibrary) {
        }

        /// <summary>
        /// Initializes one scene packager for the supplied project root, importer registrations, target platform id, and builder-owned material translator.
        /// </summary>
        /// <param name="projectRootPath">Absolute or relative project root path.</param>
        /// <param name="importers">Importer registrations supplied by the editor host.</param>
        /// <param name="targetPlatformId">Platform id that should be reported to the asset-import pipeline.</param>
        /// <param name="materialBuilder">Builder used to translate schema-driven material settings during packaging.</param>
        /// <param name="selectedBuildProfileId">Selected build profile id for the current packaging operation.</param>
        /// <param name="selectedGraphicsProfileId">Selected graphics profile id for the current packaging operation.</param>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            string targetPlatformId,
            IPlatformAssetBuilder materialBuilder,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary)
            : this(
                projectRootPath,
                importers,
                targetPlatformId,
                materialBuilder?.Definition,
                null,
                materialBuilder,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                null,
                builtInShaderAssetLibrary) {
        }

        /// <summary>
        /// Initializes one scene packager for the supplied project root, importer registrations, platform definition, default font asset, and optional material translator.
        /// </summary>
        /// <param name="projectRootPath">Absolute or relative project root path.</param>
        /// <param name="importers">Importer registrations supplied by the editor host.</param>
        /// <param name="platformDefinition">Builder-provided platform definition that carries support metadata.</param>
        /// <param name="defaultFontAsset">Packaged default font asset used by player builds.</param>
        /// <param name="materialBuilder">Builder used to translate schema-driven material settings during packaging.</param>
        /// <param name="selectedBuildProfileId">Selected build profile id for the current packaging operation.</param>
        /// <param name="selectedGraphicsProfileId">Selected graphics profile id for the current packaging operation.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        public EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            PlatformDefinition platformDefinition,
            FontAsset defaultFontAsset,
            IPlatformAssetBuilder materialBuilder,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary,
            IScriptTypeResolver scriptTypeResolver = null,
            string selectedEnvironmentId = "")
            : this(
                projectRootPath,
                importers,
                platformDefinition?.PlatformId,
                platformDefinition,
                defaultFontAsset,
                materialBuilder,
                selectedBuildProfileId,
                selectedGraphicsProfileId,
                scriptTypeResolver,
                builtInShaderAssetLibrary,
                null,
                selectedEnvironmentId) {
        }

        /// <summary>
        /// Initializes one scene packager for the supplied project root, importer registrations, platform id, optional platform definition, and optional material translator.
        /// </summary>
        /// <param name="projectRootPath">Absolute or relative project root path.</param>
        /// <param name="importers">Importer registrations supplied by the editor host.</param>
        /// <param name="targetPlatformId">Platform id that should be reported to the asset-import pipeline.</param>
        /// <param name="platformDefinition">Optional builder-provided platform definition that carries support metadata.</param>
        /// <param name="defaultFontAsset">Packaged default font asset used by player builds.</param>
        /// <param name="materialBuilder">Builder used to translate schema-driven material settings during packaging.</param>
        /// <param name="selectedBuildProfileId">Selected build profile id for the current packaging operation.</param>
        /// <param name="selectedGraphicsProfileId">Selected graphics profile id for the current packaging operation.</param>
        /// <param name="scriptTypeResolver">Optional shared script type resolver used for loaded gameplay modules.</param>
        /// <param name="textComponentSpriteBakeService">Optional bake service used to convert flagged text into sprite-backed runtime payloads.</param>
        EditorPlatformBuildScenePackager(
            string projectRootPath,
            IReadOnlyList<IAssetImporterRegistration> importers,
            string targetPlatformId,
            PlatformDefinition platformDefinition,
            FontAsset defaultFontAsset,
            IPlatformAssetBuilder materialBuilder,
            string selectedBuildProfileId,
            string selectedGraphicsProfileId,
            IScriptTypeResolver scriptTypeResolver,
            EditorBuiltInShaderAssetLibrary builtInShaderAssetLibrary,
            ITextComponentSpriteBakeService textComponentSpriteBakeService = null,
            string selectedEnvironmentId = "") {
            if (string.IsNullOrWhiteSpace(projectRootPath)) {
                throw new ArgumentException("Project root path must be provided.", nameof(projectRootPath));
            }
            if (importers == null) {
                throw new ArgumentNullException(nameof(importers));
            }

            ProjectRootPath = Path.GetFullPath(projectRootPath);
            BuiltInShaderAssetLibrary = builtInShaderAssetLibrary ?? throw new ArgumentNullException(nameof(builtInShaderAssetLibrary));
            AssetsRootPath = Path.Combine(ProjectRootPath, "assets");
            ProjectContentManager = new ContentManager(new HostFileSystemContentStreamSource(AssetsRootPath));
            EditorContentManagerConfiguration.ConfigureSharedAssetContentManager(ProjectContentManager);
            DefaultFontAsset = defaultFontAsset;
            string effectiveTargetPlatformId = targetPlatformId;
            if (string.IsNullOrWhiteSpace(effectiveTargetPlatformId) && !string.IsNullOrWhiteSpace(platformDefinition?.PlatformId)) {
                effectiveTargetPlatformId = platformDefinition.PlatformId;
            }
            if (string.IsNullOrWhiteSpace(effectiveTargetPlatformId)) {
                effectiveTargetPlatformId = DefaultTargetPlatformId;
            }
            TargetPlatformId = effectiveTargetPlatformId;
            MaterialAssetSettingsService = new MaterialAssetSettingsService(ProjectRootPath);
            MaterialBuilder = materialBuilder;
            SelectedBuildProfileId = selectedBuildProfileId ?? string.Empty;
            SelectedGraphicsProfileId = selectedGraphicsProfileId ?? string.Empty;
            SelectedEnvironmentId = selectedEnvironmentId?.Trim() ?? string.Empty;
            OverrideScopeResolver = EditorOverrideScopeResolver.Load(ProjectRootPath);

            ContentManager importContentManager = new ContentManager(new HostFileSystemContentStreamSource(AssetsRootPath));
            AssetImportManager = new AssetImportManager(ProjectRootPath, importContentManager);
            AssetImportManager.CurrentPlatformId = TargetPlatformId;
            AssetImportManager.CurrentEnvironmentId = SelectedEnvironmentId;
            // A build reads the authored <source>.generated folders as they are; regenerating them here would rewrite project files
            // with this target's settings.
            AssetImportManager.GeneratedSceneFoldersAreReadOnly = true;
            PlatformFontVariantCacheService = new EditorPlatformFontVariantCacheService(AssetImportManager);
            Importers = importers;
            for (int index = 0; index < Importers.Count; index++) {
                IAssetImporterRegistration registration = Importers[index];
                if (registration == null) {
                    throw new InvalidOperationException("Importer registrations must not contain null entries.");
                }

                registration.Register(AssetImportManager.ImporterRegistry);
            }
            AssetImportManager.ImporterRegistry.Freeze();
            FileSystemModelResolver = new EditorFileSystemModelResolver(AssetImportManager);
            ReferencedShaderDependencies = new List<PlatformShaderDependency>();
            ReferencedShaderDependencyKeys = new HashSet<string>(StringComparer.Ordinal);
            PlatformCookWorkItems = new List<PlatformCookWorkItem>();
            PlatformCookWorkItemIds = new HashSet<string>(StringComparer.Ordinal);
            CookedArtifactDeclarations = new List<PlatformCookedArtifactDeclaration>();
            CookedArtifactDeclarationsByPath = new Dictionary<string, PlatformCookedArtifactDeclaration>(StringComparer.OrdinalIgnoreCase);
            PlatformId = effectiveTargetPlatformId;
            PlatformDefinition = platformDefinition;
            FileHasher = new AssetFileHasher(ProjectRootPath);
            AnimationClipPlatformResolutionService = new AnimationClipPlatformResolutionService();
            ComponentSupportRulesByTypeId = BuildEffectiveSupportRuleLookup(platformDefinition?.ComponentSupportRules);
            PersistenceRegistry = new ComponentPersistenceRegistry(scriptTypeResolver);
            BlueprintExpansionService = new BlueprintPackagedSceneExpansionService(ProjectRootPath, PersistenceRegistry);
            ITextComponentSpriteBakeService effectiveTextComponentSpriteBakeService = textComponentSpriteBakeService;
            TransformService = new SceneComponentPackagingTransformService(
                AssetsRootPath,
                ProjectContentManager,
                AssetImportManager,
                FileSystemModelResolver,
                BuiltInShaderAssetLibrary,
                TargetPlatformId,
                MaterialBuilder,
                SelectedBuildProfileId,
                SelectedGraphicsProfileId,
                scriptTypeResolver,
                workItem => RememberPlatformCookWorkItem(workItem),
                platformDefinition,
                effectiveTextComponentSpriteBakeService,
                StaticMeshCollisionCookProcessorRegistry.Shared,
                declaration => RememberCookedArtifactDeclaration(declaration),
                dependency => RememberReferencedShaderDependency(dependency),
                OverrideScopeResolver,
                SelectedEnvironmentId,
                path => RememberSceneCookedPath(path),
                RewriteGeneratedEditorFontReference);
        }

        /// <summary>
        /// Packages the selected scenes and the assets they require into the supplied build root.
        /// </summary>
        /// <param name="sceneIds">Project-relative scene ids selected for the build.</param>
        /// <param name="buildRootPath">Absolute build root path that will host the packaged content.</param>
        /// <returns>Scene-packaging result that carries the referenced shader ids.</returns>
        public EditorPlatformBuildScenePackagerResult Package(IReadOnlyList<string> sceneIds, string buildRootPath) {
            return PackagePreservingIdentityPaths(sceneIds, sceneIds, buildRootPath);
        }

        /// <summary>
        /// Packages the selected scenes by reading authored source paths while preserving canonical scene identity paths for packaged output names.
        /// </summary>
        /// <param name="sceneIds">Project-relative canonical scene ids or authored identity paths selected for the build.</param>
        /// <param name="sceneSourcePaths">Project-relative authored source paths that should be loaded for each selected scene.</param>
        /// <param name="buildRootPath">Absolute build root path that will host the packaged content.</param>
        /// <returns>Scene-packaging result that carries the referenced shader ids.</returns>
        public EditorPlatformBuildScenePackagerResult PackagePreservingIdentityPaths(
            IReadOnlyList<string> sceneIds,
            IReadOnlyList<string> sceneSourcePaths,
            string buildRootPath) {
            if (sceneIds == null) {
                throw new ArgumentNullException(nameof(sceneIds));
            }
            if (sceneSourcePaths == null) {
                throw new ArgumentNullException(nameof(sceneSourcePaths));
            }
            if (sceneIds.Count == 0) {
                throw new InvalidOperationException($"At least one scene must be selected for platform '{PlatformId}'.");
            }
            if (sceneIds.Count != sceneSourcePaths.Count) {
                throw new InvalidOperationException("Canonical scene ids and authored source paths must contain the same number of entries.");
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }

            AssetImportManager.EnsureGeneratedScenesCurrent();
            string fullBuildRootPath = Path.GetFullPath(buildRootPath);
            Directory.CreateDirectory(fullBuildRootPath);
            CurrentCookRootPath = fullBuildRootPath;
            Dictionary<string, string[]> sceneCookedDependencies = new(StringComparer.Ordinal);

            ReferencedShaderDependencies.Clear();
            ReferencedShaderDependencyKeys.Clear();
            PlatformCookWorkItems.Clear();
            PlatformCookWorkItemIds.Clear();
            CookedArtifactDeclarations.Clear();
            CookedArtifactDeclarationsByPath.Clear();
            // Generated material references package Standard through the normal reference walk.
            // An unrelated Standard material must not enter UI-only scene dependencies.

            for (int index = 0; index < sceneIds.Count; index++) {
                string sceneId = sceneIds[index];
                CurrentSceneCookedPaths = new HashSet<string>(StringComparer.Ordinal);
                TransformService.ReferenceSelection.Clear();
                TransformService.ClearPreparedLayoutComponents();
                string sceneSourcePath = sceneSourcePaths[index];
                SceneAsset packagedSceneAsset = LoadSceneAsset(sceneId, sceneSourcePath);
                RememberAuthoredEntityReferenceCandidates(packagedSceneAsset.RootEntities);
                PruneEntitySubtreesForTargetPlatform(packagedSceneAsset);
                BlueprintExpansionService.Expand(packagedSceneAsset);
                RememberAuthoredEntityReferenceCandidates(packagedSceneAsset.RootEntities);
                PruneEntitySubtreesForTargetPlatform(packagedSceneAsset);
                packagedSceneAsset.Id = sceneId;
                foreach (SceneEntityAsset root in packagedSceneAsset.RootEntities ?? Array.Empty<SceneEntityAsset>()) {
                    if (root != null) { PrepareEffectiveLayoutHierarchy(root); }
                }
                new ViewportLayoutCookProcessor(TransformService.PrepareLayoutComponent, NumericPolicy).Process(packagedSceneAsset, LayoutTarget,
                    PlatformDefinition?.RuntimeGenerationContract?.RequiresCookedViewportLayout == true);
                RewriteSceneAsset(packagedSceneAsset, fullBuildRootPath);
                TransformService.ClearPreparedLayoutComponents();

                string packagedSceneRelativePath = BuildPackagedSceneRelativePath(sceneId, index);
                WriteAsset(Path.Combine(fullBuildRootPath, packagedSceneRelativePath), packagedSceneAsset);
                ValidateSceneFinalReferenceClosure(sceneId);
                sceneCookedDependencies.Add(sceneId, CurrentSceneCookedPaths.OrderBy(path => path, StringComparer.Ordinal).ToArray());
            }

            CurrentSceneCookedPaths = null;
            return new EditorPlatformBuildScenePackagerResult(ReferencedShaderDependencies, PlatformCookWorkItems, CookedArtifactDeclarations, sceneCookedDependencies);
        }

        /// <summary>Rejects incomplete preload metadata before a scene can enter the package cache or the native source plan.</summary>
        /// <param name="sceneId">Operational scene identifier included in the failure diagnostic.</param>
        void ValidateSceneFinalReferenceClosure(string sceneId) {
            foreach (string finalPath in TransformService.ReferenceSelection.GetFinalPaths()) {
                if (!CurrentSceneCookedPaths.Contains(finalPath)) {
                    throw new InvalidOperationException($"Scene '{sceneId}' final runtime reference '{finalPath}' is absent from its preload dependency closure.");
                }
            }
        }

        /// <summary>Collects component reference alternatives before platform removals so discarded components cannot leave required runtime dependencies behind.</summary>
        /// <param name="entities">Authored entity subtrees or newly expanded blueprint subtrees.</param>
        void RememberAuthoredEntityReferenceCandidates(SceneEntityAsset[] entities) {
            foreach (SceneEntityAsset entity in entities ?? Array.Empty<SceneEntityAsset>()) {
                if (entity == null) continue;
                foreach (SceneComponentAssetRecord record in entity.Components ?? Array.Empty<SceneComponentAssetRecord>()) {
                    TransformService.RememberAuthoredComponentReferenceCandidates(record);
                }
                foreach (SceneEntityPlatformComponentOverrideAsset componentOverride in entity.PlatformComponentOverrides ?? Array.Empty<SceneEntityPlatformComponentOverrideAsset>()) {
                    foreach (SceneEntityPlatformAddedComponentAsset added in componentOverride.AddedComponents ?? Array.Empty<SceneEntityPlatformAddedComponentAsset>()) {
                        TransformService.RememberAuthoredComponentReferenceCandidates(added?.Component);
                    }
                }
                RememberAuthoredEntityReferenceCandidates(entity.Children);
            }
        }

        /// <summary>
        /// Releases authored reference state owned by the package operation.
        /// </summary>
        public void Dispose() {
            BlueprintExpansionService.Dispose();
        }

        /// <summary>
        /// Removes scene entity subtrees excluded from the selected platform before and after Blueprint expansion so generated descendants obey their authored platform restrictions.
        /// </summary>
        /// <param name="sceneAsset">Loaded authored scene to prune in place.</param>
        void PruneEntitySubtreesForTargetPlatform(SceneAsset sceneAsset) {
            if (sceneAsset == null) {
                throw new ArgumentNullException(nameof(sceneAsset));
            }

            SceneEntityAsset[] rootEntityAssets = sceneAsset.RootEntities ?? Array.Empty<SceneEntityAsset>();
            List<SceneEntityAsset> retainedRootEntities = new List<SceneEntityAsset>(rootEntityAssets.Length);
            for (int index = 0; index < rootEntityAssets.Length; index++) {
                SceneEntityAsset rootEntityAsset = rootEntityAssets[index];
                if (rootEntityAsset == null || !ShouldEntityExistOnTargetPlatform(rootEntityAsset)) {
                    continue;
                }

                PruneEntityChildrenForTargetPlatform(rootEntityAsset);
                retainedRootEntities.Add(rootEntityAsset);
            }

            sceneAsset.RootEntities = retainedRootEntities.ToArray();
        }

        /// <summary>
        /// Removes excluded descendants from one retained scene entity subtree.
        /// </summary>
        /// <param name="entityAsset">Retained entity whose descendants should be pruned.</param>
        void PruneEntityChildrenForTargetPlatform(SceneEntityAsset entityAsset) {
            if (entityAsset == null) {
                throw new ArgumentNullException(nameof(entityAsset));
            }

            SceneEntityAsset[] childEntityAssets = entityAsset.Children ?? Array.Empty<SceneEntityAsset>();
            List<SceneEntityAsset> retainedChildren = new List<SceneEntityAsset>(childEntityAssets.Length);
            for (int index = 0; index < childEntityAssets.Length; index++) {
                SceneEntityAsset childEntityAsset = childEntityAssets[index];
                if (childEntityAsset == null || !ShouldEntityExistOnTargetPlatform(childEntityAsset)) {
                    continue;
                }

                PruneEntityChildrenForTargetPlatform(childEntityAsset);
                retainedChildren.Add(childEntityAsset);
            }

            entityAsset.Children = retainedChildren.ToArray();
        }

        /// <summary>
        /// Loads one selected scene asset from the source project.
        /// </summary>
        /// <param name="sceneId">Project-relative canonical scene id or identity path reported by the build graph.</param>
        /// <param name="sceneSourcePath">Project-relative authored scene source path that should be deserialized.</param>
        /// <returns>Loaded serialized scene asset.</returns>
        SceneAsset LoadSceneAsset(string sceneId, string sceneSourcePath) {
            if (string.IsNullOrWhiteSpace(sceneId)) {
                throw new ArgumentException("Scene id must be provided.", nameof(sceneId));
            }
            if (string.IsNullOrWhiteSpace(sceneSourcePath)) {
                throw new ArgumentException("Scene source path must be provided.", nameof(sceneSourcePath));
            }

            string fullScenePath = ResolveProjectAssetPath(sceneSourcePath);
            string previousAssetPath = EngineBinaryReadContext.CurrentAssetPath;
            try {
                EngineBinaryReadContext.CurrentAssetPath = fullScenePath;
                using FileStream stream = File.OpenRead(fullScenePath);
                Asset asset = AssetSerializer.Deserialize(stream);
                if (asset is not SceneAsset sceneAsset) {
                    throw new InvalidOperationException($"Scene '{sceneId}' sourced from '{sceneSourcePath}' did not deserialize into a SceneAsset.");
                }

                return sceneAsset;
            } catch (Exception ex) when (ex is not InvalidOperationException || !ex.Message.Contains(sceneId, StringComparison.Ordinal)) {
                throw new InvalidOperationException($"Scene '{sceneId}' at '{fullScenePath}' could not be deserialized.", ex);
            } finally {
                EngineBinaryReadContext.CurrentAssetPath = previousAssetPath;
            }
        }

        /// <summary>
        /// Rewrites one serialized scene asset in place so it targets packaged runtime files instead of editor-only references.
        /// </summary>
        /// <param name="sceneAsset">Scene asset to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void RewriteSceneAsset(SceneAsset sceneAsset, string buildRootPath) {
            if (sceneAsset == null) {
                throw new ArgumentNullException(nameof(sceneAsset));
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }

            SceneEntityAsset[] rootEntityAssets = sceneAsset.RootEntities ?? Array.Empty<SceneEntityAsset>();
            List<SceneEntityAsset> rewrittenRootEntities = new List<SceneEntityAsset>(rootEntityAssets.Length);
            for (int index = 0; index < rootEntityAssets.Length; index++) {
                SceneEntityAsset rootEntityAsset = rootEntityAssets[index];
                if (rootEntityAsset == null) {
                    continue;
                }

                RewriteEntityAsset(rootEntityAsset, buildRootPath, float3.One, float3.Zero, float4.Identity);
                rewrittenRootEntities.Add(rootEntityAsset);
            }
            sceneAsset.RootEntities = rewrittenRootEntities.ToArray();

            SceneAssetReference[] assetReferences = sceneAsset.AssetReferences ?? Array.Empty<SceneAssetReference>();
            List<SceneAssetReference> rewrittenAssetReferences = new List<SceneAssetReference>(assetReferences.Length);
            for (int index = 0; index < assetReferences.Length; index++) {
                if (TransformService.ReferenceSelection.TryGetSelection(assetReferences[index], out SceneAssetReference[] selectedReferences)) {
                    foreach (SceneAssetReference selectedReference in selectedReferences) {
                        RememberSceneCookedPath(selectedReference.RelativePath.TrimStart('/'));
                        rewrittenAssetReferences.Add(selectedReference);
                    }
                    continue;
                }
                SceneAssetReference rewrittenReference = RewriteSceneAssetReference(assetReferences[index], buildRootPath);
                TransformService.ReferenceSelection.RememberSelected(assetReferences[index], rewrittenReference);
                rewrittenAssetReferences.Add(rewrittenReference);
            }

            sceneAsset.AssetReferences = rewrittenAssetReferences.ToArray();
            CurrentSceneCookedPaths.UnionWith(TransformService.ReferenceSelection.GetFinalPaths());
            foreach (string unusedPath in TransformService.ReferenceSelection.GetUnusedIntermediatePaths()) CurrentSceneCookedPaths.Remove(unusedPath);
            sceneAsset.Physics3DSceneFeatureFlags = (uint)PhysicsSceneFeatureAnalyzer3D.Analyze(sceneAsset, NumericPolicy);
        }

        /// <summary>Resolves entity-level overrides after blueprint expansion and before detached layout processing.</summary>
        void PrepareEffectiveLayoutHierarchy(SceneEntityAsset entityAsset) {
            ApplyTargetPlatformTransformOverride(entityAsset);
            ApplyTargetPlatformComponentOverrides(entityAsset);
            foreach (SceneEntityAsset child in entityAsset.Children ?? Array.Empty<SceneEntityAsset>()) {
                if (child != null) { PrepareEffectiveLayoutHierarchy(child); }
            }
        }

        /// <summary>
        /// Rewrites one serialized scene entity recursively.
        /// </summary>
        /// <param name="entityAsset">Scene entity payload to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <param name="parentWorldScale">Final static world scale accumulated from the parent entity hierarchy.</param>
        /// <param name="parentWorldPosition">Final static world position accumulated from the parent entity hierarchy.</param>
        /// <param name="parentWorldOrientation">Final static world orientation accumulated from the parent entity hierarchy.</param>
        void RewriteEntityAsset(
            SceneEntityAsset entityAsset,
            string buildRootPath,
            float3 parentWorldScale,
            float3 parentWorldPosition,
            float4 parentWorldOrientation) {
            if (entityAsset == null) {
                throw new ArgumentNullException(nameof(entityAsset));
            }

            entityAsset.LayerMask = NormalizePackagedEntityLayerMask(entityAsset.LayerMask);
            entityAsset.PlatformExistenceOverrides = Array.Empty<SceneEntityPlatformExistenceOverrideAsset>();
            CookNumericOperations math = new CookNumericOperations(NumericPolicy);
            float3 worldScale = TransformNumericKernel<double, CookNumericOperations>.Multiply(entityAsset.LocalScale, parentWorldScale, math);
            float3 scaledLocalPosition = TransformNumericKernel<double, CookNumericOperations>.Multiply(entityAsset.LocalPosition, parentWorldScale, math);
            float3 rotatedLocalPosition = TransformNumericKernel<double, CookNumericOperations>.Rotate(scaledLocalPosition, parentWorldOrientation, math);
            float3 worldPosition = TransformNumericKernel<double, CookNumericOperations>.Add(parentWorldPosition, rotatedLocalPosition, math);
            float4 worldOrientation = TransformNumericKernel<double, CookNumericOperations>.Concatenate(entityAsset.LocalOrientation, parentWorldOrientation, math);
            worldOrientation = TransformNumericKernel<double, CookNumericOperations>.Normalize(worldOrientation, math);
            IReadOnlyList<SceneOverrideScopeStepKind> entityOverrideLevelOrder = entityAsset.HasOverrideLevelOrder ? entityAsset.OverrideLevelOrder : null;
            SceneComponentAssetRecord[] componentRecords = entityAsset.Components ?? Array.Empty<SceneComponentAssetRecord>();
            for (int index = 0; index < componentRecords.Length; index++) {
                componentRecords[index] = RewriteComponentRecord(
                    componentRecords[index],
                    buildRootPath,
                    worldScale,
                    worldPosition,
                    worldOrientation,
                    entityOverrideLevelOrder);
            }

            SceneEntityAsset[] childEntityAssets = entityAsset.Children ?? Array.Empty<SceneEntityAsset>();
            List<SceneEntityAsset> rewrittenChildEntityAssets = new List<SceneEntityAsset>(childEntityAssets.Length);
            for (int index = 0; index < childEntityAssets.Length; index++) {
                SceneEntityAsset childEntityAsset = childEntityAssets[index];
                if (childEntityAsset == null) {
                    continue;
                }

                RewriteEntityAsset(childEntityAsset, buildRootPath, worldScale, worldPosition, worldOrientation);
                rewrittenChildEntityAssets.Add(childEntityAsset);
            }
            entityAsset.Children = rewrittenChildEntityAssets.ToArray();
        }

        /// <summary>
        /// Determines whether one serialized scene entity should exist in the packaged scene for the current target platform.
        /// </summary>
        /// <param name="entityAsset">Scene entity payload being evaluated.</param>
        /// <returns>True when the entity should remain in the packaged scene; otherwise false.</returns>
        bool ShouldEntityExistOnTargetPlatform(SceneEntityAsset entityAsset) {
            if (entityAsset == null) {
                throw new ArgumentNullException(nameof(entityAsset));
            }

            SceneEntityPlatformExistenceOverrideAsset existenceOverride = FindTargetPlatformExistenceOverride(entityAsset);
            if (existenceOverride == null) {
                return true;
            }

            return existenceOverride.Exists;
        }

        /// <summary>
        /// Folds every transform override authored on a prefix of the entity's target path into one serialized scene entity before the runtime scene is written.
        /// </summary>
        /// <param name="entityAsset">Scene entity payload being packaged.</param>
        void ApplyTargetPlatformTransformOverride(SceneEntityAsset entityAsset) {
            if (entityAsset == null) {
                throw new ArgumentNullException(nameof(entityAsset));
            }

            List<SceneEntityPlatformTransformOverrideAsset> transformOverrides = CollectPrefixOverridesByDepth(
                entityAsset.PlatformTransformOverrides,
                item => item.Scope,
                entityAsset);
            for (int index = 0; index < transformOverrides.Count; index++) {
                SceneEntityPlatformTransformOverrideAsset transformOverride = transformOverrides[index];
                if (transformOverride.HasLocalPositionOverride) {
                    entityAsset.LocalPosition = transformOverride.LocalPosition;
                }
                if (transformOverride.HasLocalScaleOverride) {
                    entityAsset.LocalScale = transformOverride.LocalScale;
                }
                if (transformOverride.HasLocalOrientationOverride) {
                    entityAsset.LocalOrientation = transformOverride.LocalOrientation;
                }
            }

            entityAsset.PlatformTransformOverrides = Array.Empty<SceneEntityPlatformTransformOverrideAsset>();
        }

        /// <summary>
        /// Accumulates the component removals and additions authored on every prefix of the entity's target path before the runtime scene is written.
        /// </summary>
        /// <param name="entityAsset">Scene entity payload being packaged.</param>
        void ApplyTargetPlatformComponentOverrides(SceneEntityAsset entityAsset) {
            if (entityAsset == null) {
                throw new ArgumentNullException(nameof(entityAsset));
            }

            List<SceneEntityPlatformComponentOverrideAsset> componentOverrides = CollectPrefixOverridesByDepth(
                entityAsset.PlatformComponentOverrides,
                item => item.Scope,
                entityAsset);
            if (componentOverrides.Count < 1) {
                entityAsset.PlatformComponentOverrides = Array.Empty<SceneEntityPlatformComponentOverrideAsset>();
                return;
            }

            HashSet<string> removedComponentKeys = new HashSet<string>(StringComparer.Ordinal);
            List<SceneComponentAssetRecord> addedComponentRecords = new List<SceneComponentAssetRecord>();
            for (int index = 0; index < componentOverrides.Count; index++) {
                AccumulateComponentOverride(componentOverrides[index], removedComponentKeys, addedComponentRecords);
            }

            List<SceneComponentAssetRecord> effectiveComponents = new List<SceneComponentAssetRecord>();
            SceneComponentAssetRecord[] authoredComponents = entityAsset.Components ?? Array.Empty<SceneComponentAssetRecord>();
            for (int index = 0; index < authoredComponents.Length; index++) {
                SceneComponentAssetRecord componentRecord = authoredComponents[index];
                if (componentRecord == null) {
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(componentRecord.ComponentKey) && removedComponentKeys.Contains(componentRecord.ComponentKey)) {
                    continue;
                }

                effectiveComponents.Add(componentRecord);
            }

            effectiveComponents.AddRange(addedComponentRecords);
            for (int index = 0; index < effectiveComponents.Count; index++) {
                effectiveComponents[index].ComponentIndex = index;
            }

            entityAsset.Components = effectiveComponents.ToArray();
            entityAsset.PlatformComponentOverrides = Array.Empty<SceneEntityPlatformComponentOverrideAsset>();
        }

        /// <summary>
        /// Folds one component override record into the accumulated removal and addition sets: a removal at this depth
        /// drops a shallower addition of the same key, and an addition at this depth restores a key removed higher up.
        /// </summary>
        /// <param name="componentOverride">Component override record authored on one prefix of the entity's target path.</param>
        /// <param name="removedComponentKeys">Accumulated stable keys of components removed for the packaging target.</param>
        /// <param name="addedComponentRecords">Accumulated component records added for the packaging target, in authored order.</param>
        static void AccumulateComponentOverride(
            SceneEntityPlatformComponentOverrideAsset componentOverride,
            HashSet<string> removedComponentKeys,
            List<SceneComponentAssetRecord> addedComponentRecords) {
            string[] removedKeys = componentOverride.RemovedComponentKeys ?? Array.Empty<string>();
            for (int index = 0; index < removedKeys.Length; index++) {
                string removedKey = removedKeys[index];
                if (string.IsNullOrWhiteSpace(removedKey)) {
                    continue;
                }

                removedComponentKeys.Add(removedKey);
                addedComponentRecords.RemoveAll(record => string.Equals(record.ComponentKey, removedKey, StringComparison.Ordinal));
            }

            SceneEntityPlatformAddedComponentAsset[] addedComponents = componentOverride.AddedComponents ?? Array.Empty<SceneEntityPlatformAddedComponentAsset>();
            for (int index = 0; index < addedComponents.Length; index++) {
                SceneComponentAssetRecord addedRecord = addedComponents[index]?.Component;
                if (addedRecord == null) {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(addedRecord.ComponentKey)) {
                    removedComponentKeys.Remove(addedRecord.ComponentKey);
                }
                addedComponentRecords.Add(addedRecord);
            }
        }

        /// <summary>
        /// Returns every override authored on a prefix of the entity's target path, ordered from the shallowest prefix to the deepest.
        /// </summary>
        /// <typeparam name="T">Serialized override record type stored on the scene entity.</typeparam>
        /// <param name="overrides">Authored override records stored on the scene entity.</param>
        /// <param name="scopeSelector">Selector that reads the serialized scope path of one override record.</param>
        /// <param name="entityAsset">Scene entity payload that owns the override records.</param>
        /// <returns>Prefix-matching override records ordered by increasing scope depth.</returns>
        List<T> CollectPrefixOverridesByDepth<T>(T[] overrides, Func<T, SceneOverrideScopeStepAsset[]> scopeSelector, SceneEntityAsset entityAsset) where T : class {
            if (string.IsNullOrWhiteSpace(TargetPlatformId) ||
                string.Equals(TargetPlatformId, EntityPlatformTransformEditingService.CommonPlatformId, StringComparison.OrdinalIgnoreCase)) {
                return new List<T>();
            }

            EditorOverrideScope targetPath = BuildEntityTargetPath(entityAsset);
            return (overrides ?? Array.Empty<T>())
                .Where(item => item != null && EditorOverrideScope.FromSteps(scopeSelector(item)).IsPrefixOf(targetPath))
                .OrderBy(item => EditorOverrideScope.FromSteps(scopeSelector(item)).Depth)
                .ToList();
        }

        /// <summary>
        /// Builds the scope path this packaging target occupies under the entity's level order.
        /// </summary>
        EditorOverrideScope BuildEntityTargetPath(SceneEntityAsset entityAsset) {
            IReadOnlyList<SceneOverrideScopeStepKind> order = OverrideScopeResolver.ResolveLevelOrder(entityAsset.HasOverrideLevelOrder ? entityAsset.OverrideLevelOrder : null);
            return OverrideScopeResolver.BuildTargetPath(order, TargetPlatformId, SelectedEnvironmentId);
        }

        /// <summary>
        /// Resolves the entity existence override that matches the current packaging target platform.
        /// </summary>
        /// <param name="entityAsset">Scene entity payload whose existence override should be resolved.</param>
        /// <returns>Matching target-platform entity existence override when one exists; otherwise null.</returns>
        SceneEntityPlatformExistenceOverrideAsset FindTargetPlatformExistenceOverride(SceneEntityAsset entityAsset) {
            if (entityAsset == null) {
                throw new ArgumentNullException(nameof(entityAsset));
            }

            if (string.IsNullOrWhiteSpace(TargetPlatformId) ||
                string.Equals(TargetPlatformId, EntityPlatformTransformEditingService.CommonPlatformId, StringComparison.OrdinalIgnoreCase)) {
                return null;
            }

            SceneEntityPlatformExistenceOverrideAsset[] overrides = entityAsset.PlatformExistenceOverrides ?? Array.Empty<SceneEntityPlatformExistenceOverrideAsset>();
            return EditorOverrideScopeResolver.TrySelectDeepest(overrides, item => EditorOverrideScope.FromSteps(item.Scope), BuildEntityTargetPath(entityAsset), out SceneEntityPlatformExistenceOverrideAsset selected)
                ? selected
                : null;
        }

        /// <summary>Packages an executable effect with selected numeric precision and reports every actual authored shader program dependency.</summary>
        SceneAssetReference RewriteEffectReference(SceneAssetReference reference, string sourcePath, string buildRootPath) {
            using FileStream input = File.OpenRead(sourcePath);
            using EffectAsset effect = AssetSerializer.Deserialize(input) as EffectAsset
                ?? throw new InvalidDataException("The referenced effect must contain an actual EffectAsset: " + reference.RelativePath);
            helengine.vfx.VfxEffectValidator.Validate(effect);
            foreach (EffectPassAsset pass in effect.Passes) {
                string shaderSourcePath = ResolveProjectAssetPath(pass.ShaderPath);
                if (!File.Exists(shaderSourcePath)) { throw new FileNotFoundException("The effect pass requires its actual authored HLSL source.", shaderSourcePath); }
                if (!string.Equals(Path.GetExtension(shaderSourcePath), ".hlsl", StringComparison.OrdinalIgnoreCase)) { throw new InvalidDataException("Effect shader dependencies must point to authored HLSL sources: " + pass.ShaderPath); }
                string shaderAssetId = ShaderAssetIdUtils.BuildShaderAssetId(shaderSourcePath, AssetsRootPath);
                RememberReferencedShaderDependency(new PlatformShaderDependency(shaderAssetId, "FullscreenVS", pass.PixelEntryPoint, "default"));
                pass.ShaderPath = ShaderRuntimeMaterialLoader.ResolveShaderPackagePath(shaderAssetId, EditorPlatformShaderTargetResolver.Resolve(TargetPlatformId));
            }
            string relativePath = NormalizeRelativePath(reference.RelativePath);
            WriteAsset(Path.Combine(buildRootPath, relativePath), effect);
            return CreateFileSystemReference(relativePath);
        }

        /// <summary>
        /// Ensures one scene-level asset reference is exported into the packaged build root.
        /// </summary>
        /// <param name="reference">Scene-level asset reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        SceneAssetReference RewriteSceneAssetReference(SceneAssetReference reference, string buildRootPath) {
            if (reference == null) {
                return null;
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }

            if (reference.SourceKind == SceneAssetReferenceSourceKind.FileSystem) {
                string fullPath = ResolveProjectAssetPath(reference.RelativePath);
                string fullExtension = Path.GetExtension(fullPath);
                IPackagedAssetCooker packagedAssetCooker = AssetImportManager.ImporterRegistry.FindPackagedAssetCooker(fullExtension);
                if (packagedAssetCooker != null) {
                    PackagedAssetCookContext cookContext = new PackagedAssetCookContext(
                        fullPath,
                        buildRootPath,
                        TargetPlatformId,
                        SelectedEnvironmentId,
                        (outputFullPath, asset) => WriteAsset(outputFullPath, asset),
                        buildRelativePath => CreateFileSystemReference(buildRelativePath),
                        (outputFullPath, bytes) => WriteBytes(outputFullPath, bytes));
                    SceneAssetReference cookedReference = packagedAssetCooker.Cook(reference, cookContext);
                    if (cookedReference == null) {
                        throw new InvalidOperationException($"Packaged asset cooker for '{fullExtension}' returned no reference for '{reference.RelativePath}'.");
                    }

                    return cookedReference;
                }


                if (string.Equals(fullExtension, EffectAsset.FileExtension, StringComparison.OrdinalIgnoreCase)) {
                    return RewriteEffectReference(reference, fullPath, buildRootPath);
                }
                if (AssetImportManager.IsModelExtension(fullExtension)) {
                    if (!AssetImportManager.TryLoadModelAsset(fullPath, out ModelAsset modelAsset) || modelAsset == null) {
                        throw new InvalidOperationException($"Model reference '{reference.RelativePath}' could not be imported into a packaged model asset. Source={AssetImportManager.DescribeAssetPathForDiagnostics(fullPath)}");
                    }

                    string importedModelRelativePath = BuildImportedModelRelativePath(reference.RelativePath);
                    WriteAsset(Path.Combine(buildRootPath, importedModelRelativePath), modelAsset);
                    return CreateFileSystemReference(importedModelRelativePath);
                }

                if (AssetImportManager.IsFontExtension(fullExtension)) {
                    return RewriteFileSystemFontReference(reference, buildRootPath);
                }

                if (AssetImportManager.IsAudioExtension(fullExtension)) {
                    return RewriteFileSystemAudioReference(reference, buildRootPath);
                }

                if (AssetImportManager.IsTextureExtension(fullExtension)) {
                    return TransformService.RewriteFileSystemTextureReference(reference, buildRootPath);
                }

                if (IsFileSystemMaterialReference(reference.RelativePath)) {
                    return RewriteFileSystemMaterialReference(reference, buildRootPath);
                }
                if (CanContainSerializedAnimationClip(fullExtension)) {
                    if (TryRewriteSerializedAnimationClipReference(reference, fullPath, buildRootPath, out SceneAssetReference rewrittenAnimationClipReference)) {
                        return rewrittenAnimationClipReference;
                    }
                    string cookedAnimationRelativePath = TransformService.BuildCookedAnimationClipRelativePath(reference.RelativePath);
                    CopyFile(fullPath, Path.Combine(buildRootPath, cookedAnimationRelativePath));
                    return CreateFileSystemReference(cookedAnimationRelativePath);
                }

                string copiedRelativePath = NormalizeRelativePath(reference.RelativePath);
                CopyFile(fullPath, Path.Combine(buildRootPath, copiedRelativePath));
                return CreateFileSystemReference(copiedRelativePath);
            }

            if (reference.SourceKind == SceneAssetReferenceSourceKind.Generated) {
                if (string.Equals(reference.ProviderId, EditorGeneratedProviderId, StringComparison.Ordinal) &&
                    string.Equals(reference.AssetId, EditorFontAssetId, StringComparison.Ordinal)) {
                    return RewriteGeneratedEditorFontReference(buildRootPath);
                }
                if (string.Equals(reference.ProviderId, EngineGeneratedProviderId, StringComparison.Ordinal) &&
                    string.Equals(reference.AssetId, StandardGeneratedMaterialAssetId, StringComparison.Ordinal)) {
                    EnsureGeneratedStandardMaterialAssets(buildRootPath);
                    return CreateGeneratedPackagedReference(StandardGeneratedMaterialRelativePath, reference.ProviderId, reference.AssetId);
                }

                if (string.Equals(reference.ProviderId, EngineGeneratedProviderId, StringComparison.Ordinal) &&
                    (string.Equals(reference.AssetId, CubeGeneratedAssetId, StringComparison.Ordinal) ||
                     string.Equals(reference.AssetId, PlaneGeneratedAssetId, StringComparison.Ordinal) ||
                     string.Equals(reference.AssetId, SphereGeneratedAssetId, StringComparison.Ordinal))) {
                    return TransformService.RewriteModelReference(reference, buildRootPath);
                }

                throw new InvalidOperationException($"Unsupported generated scene asset reference '{reference.ProviderId}:{reference.AssetId}'.");
            }

            throw new InvalidOperationException($"Unsupported scene asset reference source kind '{reference.SourceKind}'.");
        }

        /// <summary>
        /// Returns whether the supplied file extension can contain one serialized animation clip asset that should be flattened during packaging.
        /// </summary>
        /// <param name="fullExtension">File extension read from the authored project asset path.</param>
        /// <returns>True when the packager should inspect the payload for an animation clip; otherwise false.</returns>
        static bool CanContainSerializedAnimationClip(string fullExtension) {
            if (string.IsNullOrWhiteSpace(fullExtension)) {
                return false;
            }

            return string.Equals(fullExtension, ".hanim", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Resolves one serialized animation clip reference for the selected platform and writes the flattened runtime payload into the packaged content root.
        /// </summary>
        /// <param name="reference">Scene asset reference being packaged.</param>
        /// <param name="fullPath">Absolute authored asset path on disk.</param>
        /// <param name="buildRootPath">Absolute packaged build root path.</param>
        /// <param name="rewrittenReference">Resolved packaged reference when the payload is an animation clip.</param>
        /// <returns>True when the authored payload contained one animation clip and was rewritten; otherwise false.</returns>
        bool TryRewriteSerializedAnimationClipReference(
            SceneAssetReference reference,
            string fullPath,
            string buildRootPath,
            out SceneAssetReference rewrittenReference) {
            if (reference == null) {
                throw new ArgumentNullException(nameof(reference));
            }
            if (string.IsNullOrWhiteSpace(fullPath)) {
                throw new ArgumentException("Full path must be provided.", nameof(fullPath));
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }

            rewrittenReference = null;
            Asset serializedAsset = TryLoadSerializedProjectAsset(fullPath, reference.RelativePath);
            if (serializedAsset is not AnimationClipAsset animationClipAsset) {
                return false;
            }

            AnimationClipAsset resolvedAnimationClip = AnimationClipPlatformResolutionService.ResolveForScope(
                animationClipAsset,
                new EditorOverrideScope(TargetPlatformId, SelectedEnvironmentId));
            string cookedRelativePath = TransformService.BuildCookedAnimationClipRelativePath(reference.RelativePath);
            WriteAsset(Path.Combine(buildRootPath, cookedRelativePath), resolvedAnimationClip);
            rewrittenReference = CreateFileSystemReference(cookedRelativePath);
            return true;
        }

        /// <summary>
        /// Loads one serialized project asset so packaging can apply type-specific runtime rewrites before copying it into the build root.
        /// </summary>
        /// <param name="fullPath">Absolute authored asset path to inspect.</param>
        /// <param name="relativePath">Project-relative authored asset path used for error context.</param>
        /// <returns>Deserialized asset instance.</returns>
        internal static Asset TryLoadSerializedProjectAsset(string fullPath, string relativePath) {
            if (string.IsNullOrWhiteSpace(fullPath)) {
                throw new ArgumentException("Full path must be provided.", nameof(fullPath));
            }
            if (!File.Exists(fullPath)) {
                throw new InvalidOperationException($"Serialized project asset '{relativePath}' was not found at '{fullPath}'.");
            }

            string previousAssetPath = EngineBinaryReadContext.CurrentAssetPath;
            try {
                EngineBinaryReadContext.CurrentAssetPath = fullPath;
                using FileStream stream = File.OpenRead(fullPath);
                if (!UsesGenericEditorAssetSerialization(stream)) {
                    return null;
                }

                return AssetSerializer.Deserialize(stream);
            } catch (Exception ex) when (ex is not InvalidOperationException || !ex.Message.Contains(relativePath ?? string.Empty, StringComparison.Ordinal)) {
                throw new InvalidOperationException($"Serialized project asset '{relativePath}' at '{fullPath}' could not be deserialized for packaging.", ex);
            } finally {
                EngineBinaryReadContext.CurrentAssetPath = previousAssetPath;
            }
        }

        /// <summary>
        /// Returns whether the supplied project asset stream uses the generic editor-asset serializer that can contain animation clip payloads.
        /// </summary>
        /// <param name="stream">Readable project asset stream positioned at the start of the payload.</param>
        /// <returns>True when the payload uses the generic editor-asset serializer; otherwise false.</returns>
        static bool UsesGenericEditorAssetSerialization(Stream stream) {
            if (stream == null) {
                throw new ArgumentNullException(nameof(stream));
            }
            if (!stream.CanSeek) {
                throw new InvalidOperationException("Serialized project asset inspection requires a seekable stream.");
            }

            long previousPosition = stream.Position;
            try {
                EngineBinaryHeader header = EngineBinaryHeaderSerializer.Read(stream);
                return header.FormatId == helengine.files.EditorAssetBinarySerializer.FormatId;
            } finally {
                stream.Position = previousPosition;
            }
        }

        /// <summary>
        /// Returns whether one scene-level file-system asset reference targets an authored material asset that must be routed through the material cook path.
        /// </summary>
        /// <param name="relativePath">Project-relative scene asset path to inspect.</param>
        /// <returns>True when the reference points at one authored material asset; otherwise false.</returns>
        static bool IsFileSystemMaterialReference(string relativePath) {
            if (string.IsNullOrWhiteSpace(relativePath)) {
                return false;
            }

            string normalizedPath = relativePath.Replace('\\', '/').TrimStart('/');
            if (!normalizedPath.StartsWith("Materials/", StringComparison.OrdinalIgnoreCase)) {
                return false;
            }

            string extension = Path.GetExtension(normalizedPath);
            return string.Equals(extension, ".helmat", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".hasset", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Rewrites one serialized component record into its packaged runtime form.
        /// </summary>
        /// <param name="record">Component record to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <param name="worldScale">Final static world scale of the component's owning entity.</param>
        /// <param name="worldPosition">Final static world position of the component's owning entity.</param>
        /// <param name="worldOrientation">Final static world orientation of the component's owning entity.</param>
        /// <param name="entityOverrideLevelOrder">Override level order authored on the owning entity, or null when the project default applies.</param>
        /// <returns>Rewritten component record.</returns>
        SceneComponentAssetRecord RewriteComponentRecord(
            SceneComponentAssetRecord record,
            string buildRootPath,
            float3 worldScale,
            float3 worldPosition,
            float4 worldOrientation,
            IReadOnlyList<SceneOverrideScopeStepKind> entityOverrideLevelOrder) {
            if (record == null) {
                throw new ArgumentNullException(nameof(record));
            }

            PlatformComponentSupportRule supportRule = GetComponentSupportRule(record.ComponentTypeId);
            if (supportRule.SupportKind == PlatformComponentSupportKind.PassThrough) {
                return record;
            }

            if (supportRule.SupportKind == PlatformComponentSupportKind.Transform) {
                SceneComponentPackagingTransformContext context = new SceneComponentPackagingTransformContext(
                    worldScale,
                    worldPosition,
                    worldOrientation,
                    entityOverrideLevelOrder);
                if (TransformService.TryTransform(record, buildRootPath, context, out SceneComponentAssetRecord transformedRecord)) {
                    return transformedRecord;
                }

                throw new InvalidOperationException(BuildUnsupportedTransformMessage(record.ComponentTypeId));
            }

            throw new InvalidOperationException(BuildUnsupportedComponentMessage(record.ComponentTypeId, supportRule));
        }

        /// <summary>
        /// Resolves the support rule for one serialized component type id.
        /// </summary>
        /// <param name="componentTypeId">Serialized component type id.</param>
        /// <returns>Matching support rule.</returns>
        PlatformComponentSupportRule GetComponentSupportRule(string componentTypeId) {
            if (string.IsNullOrWhiteSpace(componentTypeId)) {
                throw new ArgumentException("Component type id must be provided.", nameof(componentTypeId));
            }

            if (!ComponentSupportRulesByTypeId.TryGetValue(componentTypeId, out PlatformComponentSupportRule supportRule)) {
                if (TransformService.CanTransform(componentTypeId)) {
                    return new PlatformComponentSupportRule(
                        componentTypeId,
                        PlatformComponentSupportKind.Transform,
                        "Eligible reflected components are rewritten into packaged ordinal payloads.",
                        string.Empty);
                }

                throw new InvalidOperationException($"Platform '{PlatformId}' does not declare support for component '{componentTypeId}'.");
            }

            return supportRule;
        }

        /// <summary>
        /// Builds one support-rule lookup that preserves the built-in defaults while allowing builder-provided entries to override them.
        /// </summary>
        /// <param name="componentSupportRules">Optional builder-provided support-rule entries.</param>
        /// <returns>Case-insensitive support-rule lookup.</returns>
        static Dictionary<string, PlatformComponentSupportRule> BuildEffectiveSupportRuleLookup(
            IReadOnlyList<PlatformComponentSupportRule> componentSupportRules) {
            Dictionary<string, PlatformComponentSupportRule> lookup =
                new Dictionary<string, PlatformComponentSupportRule>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, PlatformComponentSupportRule> defaultSupportRuleLookup =
                new Dictionary<string, PlatformComponentSupportRule>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> builderSupportRuleTypeIds =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            PlatformComponentSupportRule[] defaultSupportRules = CreateDefaultComponentSupportRules();
            for (int index = 0; index < defaultSupportRules.Length; index++) {
                PlatformComponentSupportRule supportRule = defaultSupportRules[index];
                lookup.Add(supportRule.ComponentTypeId, supportRule);
                defaultSupportRuleLookup.Add(supportRule.ComponentTypeId, supportRule);
            }

            if (componentSupportRules == null) {
                return lookup;
            }

            for (int index = 0; index < componentSupportRules.Count; index++) {
                PlatformComponentSupportRule supportRule = componentSupportRules[index];
                if (supportRule == null) {
                    throw new InvalidOperationException("Platform support metadata must not contain null entries.");
                }
                if (!builderSupportRuleTypeIds.Add(supportRule.ComponentTypeId)) {
                    throw new InvalidOperationException($"Platform support metadata already contains an entry for '{supportRule.ComponentTypeId}'.");
                }

                if (ShouldPreserveDefaultSupportRule(defaultSupportRuleLookup, supportRule)) {
                    continue;
                }

                lookup[supportRule.ComponentTypeId] = supportRule;
            }

            return lookup;
        }

        /// <summary>
        /// Returns true when one builder-provided support rule would weaken a required built-in transform contract.
        /// </summary>
        /// <param name="defaultSupportRuleLookup">Built-in default support metadata keyed by serialized component type id.</param>
        /// <param name="builderSupportRule">Builder-provided support metadata under evaluation.</param>
        /// <returns>True when the built-in support rule must be preserved; otherwise false.</returns>
        static bool ShouldPreserveDefaultSupportRule(
            IReadOnlyDictionary<string, PlatformComponentSupportRule> defaultSupportRuleLookup,
            PlatformComponentSupportRule builderSupportRule) {
            if (defaultSupportRuleLookup == null) {
                throw new ArgumentNullException(nameof(defaultSupportRuleLookup));
            } else if (builderSupportRule == null) {
                throw new ArgumentNullException(nameof(builderSupportRule));
            }

            if (!defaultSupportRuleLookup.TryGetValue(builderSupportRule.ComponentTypeId, out PlatformComponentSupportRule defaultSupportRule)) {
                return false;
            }

            return defaultSupportRule.SupportKind == PlatformComponentSupportKind.Transform
                && builderSupportRule.SupportKind == PlatformComponentSupportKind.PassThrough;
        }

        /// <summary>
        /// Builds the built-in component support rules used by the current constructor paths.
        /// </summary>
        /// <returns>Default shared component support entries.</returns>
        static PlatformComponentSupportRule[] CreateDefaultComponentSupportRules() {
            return [
                new PlatformComponentSupportRule(
                    MeshComponentTypeId,
                    PlatformComponentSupportKind.Transform,
                    "Mesh components are normalized during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    CameraComponentTypeId,
                    PlatformComponentSupportKind.Transform,
                    "Camera components are normalized during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    FPSComponentTypeId,
                    PlatformComponentSupportKind.Transform,
                    "FPS overlay font references are rewritten during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    TextComponentTypeId,
                    PlatformComponentSupportKind.Transform,
                    "Text component font references are rewritten during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    RigidBody3DComponentTypeId,
                    PlatformComponentSupportKind.Transform,
                    "3D rigid-body components are rewritten into packaged ordinal payloads during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    BoxCollider3DComponentTypeId,
                    PlatformComponentSupportKind.Transform,
                    "3D box collider components are rewritten into packaged ordinal payloads during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    KinematicMotion3DComponentTypeId,
                    PlatformComponentSupportKind.Transform,
                    "3D kinematic motion components are rewritten into packaged ordinal payloads during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    CharacterController3DComponentTypeId,
                    PlatformComponentSupportKind.Transform,
                    "3D character-controller components are rewritten into packaged ordinal payloads during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    "helengine.RoundedRectComponent",
                    PlatformComponentSupportKind.Transform,
                    "Rounded rectangle visuals are rewritten into strict runtime payloads during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    "helengine.DirectionalLightComponent",
                    PlatformComponentSupportKind.Transform,
                    "Directional light payloads are rewritten into strict runtime payloads during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    "helengine.AmbientLightComponent",
                    PlatformComponentSupportKind.Transform,
                    "Ambient light payloads are rewritten into strict runtime payloads during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    "helengine.PointLightComponent",
                    PlatformComponentSupportKind.Transform,
                    "Point light payloads are rewritten into strict runtime payloads during packaging.",
                    string.Empty),
                new PlatformComponentSupportRule(
                    "helengine.SpotLightComponent",
                    PlatformComponentSupportKind.Transform,
                    "Spot light payloads are rewritten into strict runtime payloads during packaging.",
                    string.Empty),
            ];
        }

        /// <summary>
        /// Builds the diagnostic message used when a component is explicitly unsupported.
        /// </summary>
        /// <param name="componentTypeId">Serialized component type id.</param>
        /// <param name="supportRule">Support metadata supplied by the builder.</param>
        /// <returns>Formatted diagnostic message.</returns>
        static string BuildUnsupportedComponentMessage(string componentTypeId, PlatformComponentSupportRule supportRule) {
            if (supportRule == null) {
                throw new ArgumentNullException(nameof(supportRule));
            }

            string message = string.IsNullOrWhiteSpace(supportRule.Reason)
                ? $"Platform does not support serialized component type '{componentTypeId}'."
                : supportRule.Reason;

            if (!string.IsNullOrWhiteSpace(supportRule.Remediation)) {
                message = string.Concat(message, " ", supportRule.Remediation);
            }

            return message;
        }

        /// <summary>
        /// Builds the diagnostic message used when a transform was requested but not implemented.
        /// </summary>
        /// <param name="componentTypeId">Serialized component type id.</param>
        /// <returns>Formatted diagnostic message.</returns>
        static string BuildUnsupportedTransformMessage(string componentTypeId) {
            return $"No shared packaging transform is available for component '{componentTypeId}'.";
        }

        /// <summary>
        /// Rewrites one serialized camera component record into the runtime layer space expected by the Windows player.
        /// </summary>
        /// <param name="record">Serialized camera component record to rewrite.</param>
        /// <returns>Rewritten camera component record.</returns>
        SceneComponentAssetRecord RewriteCameraComponentRecord(SceneComponentAssetRecord record) {
            if (record == null) {
                throw new ArgumentNullException(nameof(record));
            }

            using MemoryStream readStream = new MemoryStream(record.Payload ?? Array.Empty<byte>(), false);
            using EngineBinaryReader reader = EngineBinaryReader.Create(readStream, EngineBinaryEndianness.LittleEndian);
            byte version = reader.ReadByte();
            if (version != CameraComponentPayloadVersion) {
                throw new InvalidOperationException($"Unsupported camera component payload version '{version}'.");
            }

            byte cameraDrawOrder = reader.ReadByte();
            ushort layerMask = reader.ReadUInt16();
            float4 viewport = ReadFloat4(reader);
            float nearPlaneDistance = reader.ReadSingle();
            float farPlaneDistance = reader.ReadSingle();
            CameraClearSettings clearSettings = ReadClearSettings(reader);
            CameraRenderSettings renderSettings = ReadRenderSettings(reader);

            using MemoryStream writeStream = new MemoryStream();
            using EngineBinaryWriter writer = EngineBinaryWriter.Create(writeStream, EngineBinaryEndianness.LittleEndian);
            writer.WriteByte(CameraComponentPayloadVersion);
            writer.WriteByte(cameraDrawOrder);
            writer.WriteUInt16(NormalizePackagedCameraLayerMask(layerMask));
            WriteFloat4(writer, viewport);
            writer.WriteSingle(nearPlaneDistance);
            writer.WriteSingle(farPlaneDistance);
            WriteClearSettings(writer, clearSettings);
            WriteRenderSettings(writer, renderSettings);

            return new SceneComponentAssetRecord {
                ComponentTypeId = record.ComponentTypeId,
                ComponentIndex = record.ComponentIndex,
                Payload = writeStream.ToArray()
            };
        }

        /// <summary>
        /// Builds the stable generated reference used for the editor's built-in font asset.
        /// </summary>
        /// <returns>Generated editor-font scene reference.</returns>
        SceneAssetReference BuildEditorFontReference() {
            return EditorSceneAssetReferenceFactory.CreateEditorUiFont();
        }

        /// <summary>
        /// Rewrites one serialized model reference into a packaged file-backed scene reference.
        /// </summary>
        /// <param name="reference">Serialized model reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed model reference, or null when the serialized reference was null.</returns>
        SceneAssetReference RewriteModelReference(SceneAssetReference reference, string buildRootPath) {
            if (reference == null) {
                return null;
            }

            return TransformService.RewriteModelReference(reference, buildRootPath);
        }

        /// <summary>
        /// Rewrites one serialized material reference into a packaged file-backed scene reference.
        /// </summary>
        /// <param name="reference">Serialized material reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed material reference, or null when the serialized reference was null.</returns>
        SceneAssetReference RewriteMaterialReference(SceneAssetReference reference, string buildRootPath) {
            if (reference == null) {
                return null;
            }

            if (reference.SourceKind == SceneAssetReferenceSourceKind.Generated) {
                return RewriteGeneratedMaterialReference(reference, buildRootPath);
            }

            if (reference.SourceKind == SceneAssetReferenceSourceKind.FileSystem) {
                return RewriteFileSystemMaterialReference(reference, buildRootPath);
            }

            throw new InvalidOperationException($"Unsupported material reference source kind '{reference.SourceKind}'.");
        }

        /// <summary>
        /// Rewrites one engine-generated model reference into a packaged file-backed model asset.
        /// </summary>
        /// <param name="reference">Generated model reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed scene reference for the generated model.</returns>
        SceneAssetReference RewriteGeneratedModelReference(SceneAssetReference reference, string buildRootPath) {
            if (!string.Equals(reference.ProviderId, EngineGeneratedProviderId, StringComparison.Ordinal)) {
                throw new InvalidOperationException($"Unsupported generated model provider '{reference.ProviderId}'.");
            }

            if (string.Equals(reference.AssetId, CubeGeneratedAssetId, StringComparison.Ordinal)) {
                string relativePath = "cooked/engine/models/cube.hasset";
                WriteAsset(Path.Combine(buildRootPath, relativePath), ModelUtils.GenerateCubeMesh(float3.Zero, float3.One));
                return CreateGeneratedPackagedReference(
                    BuildRuntimeModelReferenceRelativePath(relativePath),
                    reference.ProviderId,
                    reference.AssetId);
            }

            if (string.Equals(reference.AssetId, PlaneGeneratedAssetId, StringComparison.Ordinal)) {
                string relativePath = "cooked/engine/models/plane.hasset";
                WriteAsset(Path.Combine(buildRootPath, relativePath), ModelUtils.GeneratePlaneMesh(float3.Zero, float3.One));
                return CreateGeneratedPackagedReference(
                    BuildRuntimeModelReferenceRelativePath(relativePath),
                    reference.ProviderId,
                    reference.AssetId);
            }

            if (string.Equals(reference.AssetId, SphereGeneratedAssetId, StringComparison.Ordinal)) {
                string relativePath = "cooked/engine/models/sphere.hasset";
                WriteAsset(Path.Combine(buildRootPath, relativePath), ModelUtils.GenerateSphereMesh(float3.Zero, float3.One));
                return CreateGeneratedPackagedReference(
                    BuildRuntimeModelReferenceRelativePath(relativePath),
                    reference.ProviderId,
                    reference.AssetId);
            }

            throw new InvalidOperationException($"Unsupported generated model asset id '{reference.AssetId}'.");
        }

        /// <summary>Packages only page files referenced by the font; does not embed their pixels in its metadata.</summary>
        void CopyFontPages(FontAsset font, string buildRootPath) {
            if (font.Pages == null || font.Pages.Length == 0) { return; }
            if (!string.Equals(TargetPlatformId, "windows", StringComparison.OrdinalIgnoreCase)) {
                throw new NotSupportedException("Optional font pages currently require the Windows renderer; export a single-page font for this target.");
            }
            FontPage[] pages = new FontPage[font.Pages.Length];
            for (int index = 0; index < pages.Length; index++) {
                FontPage page = font.Pages[index];
                string source = ResolveProjectAssetPath(page.TexturePath);
                string relative = "cooked/" + page.TexturePath;
                string target = Path.Combine(buildRootPath, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(source, target, true);
                pages[index] = new FontPage(ResolveRuntimeReferencePath(relative), page.Width, page.Height);
            }
            font.Pages = pages;
        }

        /// <summary>
        /// Rewrites one file-backed source font reference into a cooked packaged font reference.
        /// </summary>
        /// <param name="reference">Serialized font reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed font reference.</returns>
        SceneAssetReference RewriteFileSystemFontReference(SceneAssetReference reference, string buildRootPath) {
            string sourcePath = ResolveProjectAssetPath(reference.RelativePath);
            string cookedRelativePath = BuildCookedFontRelativePath(reference.RelativePath);
            if (SupportsBuilderOwnedPlatformCookKind("texture")) {
                string cookedAtlasTextureRelativePath = BuildCookedFontAtlasTextureRelativePath(reference.RelativePath);
                if (string.Equals(Path.GetExtension(reference.RelativePath), ".hefont", StringComparison.OrdinalIgnoreCase)) {
                    FontAsset sourceFontAsset = LoadPackagedFontAssetForPackaging(sourcePath);
                    CopyFontPages(sourceFontAsset, buildRootPath);
                    string generatedAtlasSourceFullPath = WriteGeneratedPackagedFontAtlasSource(buildRootPath, reference.RelativePath, sourceFontAsset);
                    FontAsset packagedFontAsset = PrepareFontAssetForExternalCookedAtlas(sourceFontAsset, cookedAtlasTextureRelativePath);
                    WriteFontAsset(Path.Combine(buildRootPath, cookedRelativePath), packagedFontAsset);
                    string sourceAtlasAssetId = sourceFontAsset.SourceTextureAsset == null
                        ? string.Empty
                        : sourceFontAsset.SourceTextureAsset.Id ?? string.Empty;
                    RememberGeneratedFontAtlasCookWorkItem(generatedAtlasSourceFullPath, cookedAtlasTextureRelativePath, sourceAtlasAssetId, buildRootPath);
                    return CreateFileSystemReference(cookedRelativePath);
                }

                AssetImportSettings settings = AssetImportManager.LoadOrCreateImportSettings(sourcePath);
                EditorPlatformFontVariantCacheResult fontVariant = PlatformFontVariantCacheService.ResolveVariant(sourcePath, TargetPlatformId);
                FontAsset cachedFontAsset = LoadPackagedFontAssetForPackaging(fontVariant.CachedFontAssetPath);
                CopyFontPages(cachedFontAsset, buildRootPath);
                FontAsset cachedPackagedFontAsset = PrepareFontAssetForExternalCookedAtlas(cachedFontAsset, cookedAtlasTextureRelativePath);
                WriteFontAsset(Path.Combine(buildRootPath, cookedRelativePath), cachedPackagedFontAsset);
                RememberFontCookWorkItem(fontVariant.CachedAtlasTextureAssetPath, cookedAtlasTextureRelativePath, settings, ProjectRootPath);
                return CreateFileSystemReference(cookedRelativePath);
            }

            if (string.Equals(Path.GetExtension(reference.RelativePath), ".hefont", StringComparison.OrdinalIgnoreCase)) {
                using FontAsset storedFont = LoadPackagedFontAssetForPackaging(sourcePath);
                if (storedFont.Pages != null && storedFont.Pages.Length > 0) {
                    CopyFontPages(storedFont, buildRootPath);
                    WriteFontAsset(Path.Combine(buildRootPath, cookedRelativePath), storedFont);
                } else { CopyFile(sourcePath, Path.Combine(buildRootPath, cookedRelativePath)); }
                return CreateFileSystemReference(cookedRelativePath);
            }

            FontAsset fontAsset = LoadImportedFontAssetForPackaging(reference, sourcePath);
            CopyFontPages(fontAsset, buildRootPath);
            WriteFontAsset(Path.Combine(buildRootPath, cookedRelativePath), fontAsset);
            return CreateFileSystemReference(cookedRelativePath);
        }

        /// <summary>
        /// Rewrites one file-backed source-audio reference into a cooked packaged audio reference.
        /// </summary>
        /// <param name="reference">Serialized audio reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed audio reference.</returns>
        SceneAssetReference RewriteFileSystemAudioReference(SceneAssetReference reference, string buildRootPath) {
            if (reference == null) {
                throw new ArgumentNullException(nameof(reference));
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }

            string sourcePath = ResolveProjectAssetPath(reference.RelativePath);
            if (!AssetImportManager.TryLoadAudioAsset(sourcePath, out AudioAsset audioAsset) || audioAsset == null) {
                throw new InvalidOperationException($"Audio source '{reference.RelativePath}' could not be imported for packaging.");
            }

            ValidateAudioSettingsForTarget(reference.RelativePath, audioAsset);
            string cookedRelativePath = BuildCookedAudioRelativePath(reference.RelativePath);
            WriteAsset(Path.Combine(buildRootPath, cookedRelativePath), audioAsset);
            return CreateFileSystemReference(cookedRelativePath);
        }

        /// <summary>
        /// Validates imported audio metadata against the currently supported runtime limits for constrained targets.
        /// </summary>
        /// <param name="relativePath">Project-relative authored audio path being packaged.</param>
        /// <param name="audioAsset">Imported audio asset resolved for the selected platform.</param>
        void ValidateAudioSettingsForTarget(string relativePath, AudioAsset audioAsset) {
            if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new ArgumentException("Relative path must be provided.", nameof(relativePath));
            }
            if (audioAsset == null) {
                throw new ArgumentNullException(nameof(audioAsset));
            }

            PlatformAssetCookCapabilityDefinition capability = ResolvePlatformCookCapability("audio");
            PlatformAudioLimits limits = capability?.AudioLimits;
            if (limits == null) {
                return;
            }

            if (audioAsset.SampleRate > limits.MaximumSampleRate) {
                throw new InvalidOperationException($"Audio '{relativePath}' exceeds {TargetPlatformId} sample rate limit of {limits.MaximumSampleRate} Hz.");
            }

            if (audioAsset.Channels > limits.MaximumChannels) {
                throw new InvalidOperationException($"Audio '{relativePath}' exceeds {TargetPlatformId} channel count limit of {limits.MaximumChannels}.");
            }
        }

        /// <summary>
        /// Rewrites the generated editor default font into either one embedded packaged font or one packaged font plus external cooked atlas, depending on the selected platform capabilities.
        /// </summary>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed font reference for the generated editor default font.</returns>
        SceneAssetReference RewriteGeneratedEditorFontReference(string buildRootPath) {
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            } else if (DefaultFontAsset == null) {
                throw new InvalidOperationException("The generated editor font cannot be packaged because no default font asset was supplied by the editor host.");
            }

            if (!SupportsBuilderOwnedPlatformCookKind("texture")) {
                WriteFontAsset(Path.Combine(buildRootPath, EditorFontRelativePath), DefaultFontAsset);
                return CreateFileSystemReference(EditorFontRelativePath);
            }

            if (DefaultFontAsset.SourceTextureAsset == null) {
                throw new InvalidOperationException("The generated editor font cannot externalize its atlas because the default font asset does not carry one source texture asset.");
            }

            string generatedAtlasSourceFullPath = Path.Combine(buildRootPath, EditorFontGeneratedAtlasSourceRelativePath.Replace('/', Path.DirectorySeparatorChar));
            WriteAsset(generatedAtlasSourceFullPath, DefaultFontAsset.SourceTextureAsset);
            string defaultFontAtlasAssetId = string.IsNullOrWhiteSpace(DefaultFontAsset.SourceTextureAsset.Id)
                ? EditorFontAssetId
                : DefaultFontAsset.SourceTextureAsset.Id;
            RememberGeneratedFontAtlasCookWorkItem(generatedAtlasSourceFullPath, EditorFontAtlasTextureRelativePath, defaultFontAtlasAssetId, buildRootPath);

            FontAsset packagedFontAsset = PrepareFontAssetForExternalCookedAtlas(DefaultFontAsset, EditorFontAtlasTextureRelativePath);
            WriteFontAsset(Path.Combine(buildRootPath, EditorFontRelativePath), packagedFontAsset);
            return CreateFileSystemReference(EditorFontRelativePath);
        }

        /// <summary>
        /// Loads one packaged source font asset from disk so the packaging step can rewrite it for one platform-owned atlas path.
        /// </summary>
        /// <param name="sourcePath">Absolute path to the packaged source font.</param>
        /// <returns>Loaded packaged font asset.</returns>
        FontAsset LoadPackagedFontAssetForPackaging(string sourcePath) {
            if (string.IsNullOrWhiteSpace(sourcePath)) {
                throw new ArgumentException("Source path must be provided.", nameof(sourcePath));
            }

            string previousAssetPath = EngineBinaryReadContext.CurrentAssetPath;
            try {
                EngineBinaryReadContext.CurrentAssetPath = sourcePath;
                using FileStream stream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                return helengine.files.FontAssetBinarySerializer.Deserialize(stream);
            } finally {
                EngineBinaryReadContext.CurrentAssetPath = previousAssetPath;
            }
        }

        /// <summary>
        /// Creates one packaged font asset clone that resolves its atlas through one external cooked texture path instead of embedded raw atlas bytes.
        /// </summary>
        /// <param name="fontAsset">Source font asset that still carries the raw atlas payload.</param>
        /// <param name="cookedAtlasTextureRelativePath">Logical cooked atlas texture path that the packaged font should reference at runtime.</param>
        /// <returns>Packaged font asset rewritten for one external cooked atlas texture.</returns>
        FontAsset PrepareFontAssetForExternalCookedAtlas(FontAsset fontAsset, string cookedAtlasTextureRelativePath) {
            if (fontAsset == null) {
                throw new ArgumentNullException(nameof(fontAsset));
            } else if (fontAsset.FontInfo == null) {
                throw new InvalidOperationException("Packaged fonts must include font metrics before atlas externalization.");
            } else if (string.IsNullOrWhiteSpace(cookedAtlasTextureRelativePath)) {
                throw new ArgumentException("Cooked atlas texture relative path must be provided.", nameof(cookedAtlasTextureRelativePath));
            }

            Dictionary<char, FontChar> characters = fontAsset.Characters == null
                ? new Dictionary<char, FontChar>()
                : new Dictionary<char, FontChar>(fontAsset.Characters);

            return new FontAsset(
                new FontInfo(fontAsset.FontInfo.Name, fontAsset.FontInfo.LineSpacing, fontAsset.FontInfo.SpaceWidth),
                null,
                characters,
                fontAsset.LineHeight,
                fontAsset.AtlasWidth,
                fontAsset.AtlasHeight) {
                    SourceTextureAsset = null,
                    CookedAtlasTextureRelativePath = ResolveRuntimeReferencePath(cookedAtlasTextureRelativePath),
                    Pages = FontPage.Copy(fontAsset.Pages),
                    PageBudgetBytes = fontAsset.PageBudgetBytes
            };
        }

        /// <summary>
        /// Loads one imported source-font asset for packaging after the importer has produced a packaged `FontAsset`.
        /// </summary>
        /// <param name="reference">Serialized font reference being packaged.</param>
        /// <param name="sourcePath">Absolute project path resolved from the scene reference.</param>
        /// <returns>Loaded font asset ready to be written into the package.</returns>
        FontAsset LoadImportedFontAssetForPackaging(SceneAssetReference reference, string sourcePath) {
            if (AssetImportManager.TryLoadFontAsset(sourcePath, out FontAsset importedFontAsset)) {
                return importedFontAsset;
            }

            throw new InvalidOperationException($"Font source '{reference.RelativePath}' could not be imported for packaging.");
        }

        /// <summary>
        /// Writes one generated texture asset for a packaged font that still embeds raw atlas bytes so builder-owned texture cooking can consume only generic texture assets.
        /// </summary>
        /// <param name="buildRootPath">Absolute build root path that receives the generated texture asset.</param>
        /// <param name="relativePath">Project-relative packaged font path whose atlas is being externalized.</param>
        /// <param name="fontAsset">Packaged font asset that still owns one embedded source atlas texture.</param>
        /// <returns>Absolute generated texture asset path written under the build root.</returns>
        string WriteGeneratedPackagedFontAtlasSource(string buildRootPath, string relativePath, FontAsset fontAsset) {
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            } else if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new ArgumentException("Relative path must be provided.", nameof(relativePath));
            } else if (fontAsset == null) {
                throw new ArgumentNullException(nameof(fontAsset));
            } else if (fontAsset.SourceTextureAsset == null) {
                throw new InvalidOperationException("Packaged source fonts must include one embedded atlas texture before builder-owned cooking can externalize it.");
            }

            string normalizedRelativePath = NormalizeSourceRelativePath(relativePath);
            string generatedRelativePath = Path.Combine("generated", "packaged-font-atlases", Path.ChangeExtension(normalizedRelativePath, ".hasset") ?? throw new InvalidOperationException("Generated packaged font atlas path could not be resolved."));
            string generatedAtlasSourceFullPath = Path.Combine(buildRootPath, generatedRelativePath.Replace('/', Path.DirectorySeparatorChar));
            WriteAsset(generatedAtlasSourceFullPath, fontAsset.SourceTextureAsset);
            return generatedAtlasSourceFullPath;
        }

        /// <summary>
        /// Rewrites one file-backed source-model reference into a packaged processed `ModelAsset`.
        /// </summary>
        /// <param name="reference">File-backed model reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed scene reference for the processed model asset.</returns>
        SceneAssetReference RewriteFileSystemModelReference(SceneAssetReference reference, string buildRootPath) {
            string sourcePath = ResolveProjectAssetPath(reference.RelativePath);
            ModelAsset modelAsset = FileSystemModelResolver.ResolveModelAsset(sourcePath);
            string relativePath = BuildImportedModelRelativePath(reference.RelativePath);
            WriteAsset(Path.Combine(buildRootPath, relativePath), modelAsset);
            return CreateFileSystemReference(BuildRuntimeModelReferenceRelativePath(relativePath));
        }

        /// <summary>
        /// Rewrites one engine-generated standard material reference into a packaged file-backed material asset.
        /// </summary>
        /// <param name="reference">Generated material reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed scene reference for the generated material.</returns>
        SceneAssetReference RewriteGeneratedMaterialReference(SceneAssetReference reference, string buildRootPath) {
            if (!string.Equals(reference.ProviderId, EngineGeneratedProviderId, StringComparison.Ordinal)) {
                throw new InvalidOperationException($"Unsupported generated material provider '{reference.ProviderId}'.");
            }
            if (!string.Equals(reference.AssetId, StandardGeneratedMaterialAssetId, StringComparison.Ordinal)) {
                throw new InvalidOperationException($"Unsupported generated material asset id '{reference.AssetId}'.");
            }

            EnsureGeneratedStandardMaterialAssets(buildRootPath);
            return CreateGeneratedPackagedReference(StandardGeneratedMaterialRelativePath, reference.ProviderId, reference.AssetId);
        }

        /// <summary>
        /// Rewrites one file-backed material reference by copying the serialized material asset and its required shader package.
        /// </summary>
        /// <param name="reference">File-backed material reference to rewrite.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        /// <returns>Packaged file-backed scene reference for the copied material asset.</returns>
        SceneAssetReference RewriteFileSystemMaterialReference(SceneAssetReference reference, string buildRootPath) {
            string fullPath = ResolveProjectAssetPath(reference.RelativePath);
            if (!File.Exists(fullPath)) {
                using EditorAssetReferenceResolver resolver = new EditorAssetReferenceResolver(ProjectRootPath);
                fullPath = resolver.Resolve(reference, AssetEntryKind.Material).FullPath;
            }
            ShaderMaterialAsset materialAsset;
            try {
                materialAsset = MaterialAssetSettingsService.LoadMaterialAsset(fullPath, TargetPlatformId);
            } catch (Exception ex) {
                throw new InvalidOperationException($"Material '{reference.RelativePath}' at '{fullPath}' could not be loaded for packaging.", ex);
            }
            string cookedRelativePath = BuildCookedMaterialRelativePath(reference.RelativePath);
            if (PlatformMaterialPackagingPolicy.ShouldCook(MaterialBuilder, materialAsset)) {
                MaterialAssetImportSettings materialSettings = LoadMaterialSettingsForCook(fullPath, reference.RelativePath, materialAsset);
                PlatformMaterialCookRequest cookRequest = BuildMaterialCookRequest(reference, materialAsset, materialSettings);
                PlatformMaterialCookResult cookResult = MaterialBuilder.CookMaterial(cookRequest);
                RememberReferencedShaderDependencies(cookResult.ReferencedShaderDependencies);
                foreach (PlatformShaderDependency dependency in cookResult.ReferencedShaderDependencies) {
                    if (string.Equals(dependency.ShaderAssetId, StandardShaderAssetId, StringComparison.Ordinal)) { EnsureStandardShaderAsset(buildRootPath); break; }
                }

                CopyReferencedDiffuseTextureAsset(fullPath, ResolveReferencedDiffuseTextureAssetId(materialAsset, cookRequest.FieldValues), buildRootPath);
                CopyReferencedEmissiveTextureAsset(fullPath, ResolveReferencedEmissiveTextureAssetId(materialAsset, cookRequest.FieldValues), buildRootPath);
                CopyReferencedRoughnessTextureAsset(fullPath, ResolveReferencedRoughnessTextureAssetId(materialAsset, cookRequest.FieldValues), buildRootPath);
                WriteBytes(Path.Combine(buildRootPath, cookedRelativePath), cookResult.CookedMaterialBytes);
                RememberMaterialOutput(cookedRelativePath, materialAsset.Id);
                return CreateFileSystemReference(cookedRelativePath);
            }

            // A material that resolves no shader asset id has no shader dependency to record.
            // Platforms with a material builder report their dependencies from the cook result
            // above. This fallback also serves platforms whose materials select a platform-owned
            // schema, where the shader is chosen by the platform rather than authored per
            // material, so an absent id is expected rather than a packaging error.
            if (!string.IsNullOrWhiteSpace(materialAsset.ShaderAssetId)) {
                RememberReferencedShaderDependency(new PlatformShaderDependency(
                    materialAsset.ShaderAssetId,
                    materialAsset.VertexProgram,
                    materialAsset.PixelProgram,
                    materialAsset.Variant));
                if (string.Equals(materialAsset.ShaderAssetId, StandardShaderAssetId, StringComparison.Ordinal)) { EnsureStandardShaderAsset(buildRootPath); }
            }
            CopyReferencedDiffuseTextureAsset(fullPath, materialAsset, buildRootPath);
            CopyReferencedEmissiveTextureAsset(fullPath, materialAsset, buildRootPath);
            CopyReferencedRoughnessTextureAsset(fullPath, materialAsset, buildRootPath);

            WriteAsset(Path.Combine(buildRootPath, cookedRelativePath), materialAsset);
            RememberMaterialOutput(cookedRelativePath, materialAsset.Id);
            return CreateFileSystemReference(cookedRelativePath);
        }

        /// <summary>
        /// Copies one imported diffuse texture asset referenced by a material into the packaged content root.
        /// </summary>
        /// <param name="materialAssetPath">Absolute path to the authored material asset whose diffuse texture should be packaged.</param>
        /// <param name="materialAsset">Material asset whose imported diffuse texture should be packaged.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void CopyReferencedDiffuseTextureAsset(string materialAssetPath, ShaderMaterialAsset materialAsset, string buildRootPath) {
            if (string.IsNullOrWhiteSpace(materialAssetPath)) {
                throw new ArgumentException("Material asset path must be provided.", nameof(materialAssetPath));
            }
            if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }

            CopyReferencedDiffuseTextureAsset(materialAssetPath, materialAsset.DiffuseTextureAssetId, buildRootPath);
        }

        /// <summary>
        /// Copies one imported roughness texture asset referenced by a material into the packaged content root.
        /// </summary>
        /// <param name="materialAssetPath">Absolute path to the authored material asset whose roughness texture should be packaged.</param>
        /// <param name="materialAsset">Material asset whose imported roughness texture should be packaged.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void CopyReferencedRoughnessTextureAsset(string materialAssetPath, ShaderMaterialAsset materialAsset, string buildRootPath) {
            if (string.IsNullOrWhiteSpace(materialAssetPath)) {
                throw new ArgumentException("Material asset path must be provided.", nameof(materialAssetPath));
            }
            if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }

            CopyReferencedTextureAsset(materialAssetPath, materialAsset.RoughnessTextureAssetId, buildRootPath);
        }

        /// <summary>
        /// Copies one imported emissive texture asset referenced by a material into the packaged content root.
        /// </summary>
        /// <param name="materialAssetPath">Absolute path to the authored material asset whose emissive texture should be packaged.</param>
        /// <param name="materialAsset">Material asset whose imported emissive texture should be packaged.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void CopyReferencedEmissiveTextureAsset(string materialAssetPath, ShaderMaterialAsset materialAsset, string buildRootPath) {
            if (string.IsNullOrWhiteSpace(materialAssetPath)) {
                throw new ArgumentException("Material asset path must be provided.", nameof(materialAssetPath));
            }
            if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }

            CopyReferencedTextureAsset(materialAssetPath, materialAsset.EmissiveTextureAssetId, buildRootPath);
        }

        /// <summary>
        /// Copies one imported diffuse texture asset referenced by a cooked material request into the packaged content root.
        /// </summary>
        /// <param name="materialAssetPath">Absolute path to the authored material asset whose diffuse texture should be packaged.</param>
        /// <param name="diffuseTextureAssetId">Imported diffuse texture asset id that should be copied.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void CopyReferencedDiffuseTextureAsset(string materialAssetPath, string diffuseTextureAssetId, string buildRootPath) {
            CopyReferencedTextureAsset(materialAssetPath, diffuseTextureAssetId, buildRootPath);
        }

        /// <summary>
        /// Copies one imported roughness texture asset referenced by a cooked material request into the packaged content root.
        /// </summary>
        /// <param name="materialAssetPath">Absolute path to the authored material asset whose roughness texture should be packaged.</param>
        /// <param name="roughnessTextureAssetId">Imported roughness texture asset id that should be copied.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void CopyReferencedRoughnessTextureAsset(string materialAssetPath, string roughnessTextureAssetId, string buildRootPath) {
            CopyReferencedTextureAsset(materialAssetPath, roughnessTextureAssetId, buildRootPath);
        }

        /// <summary>
        /// Copies one imported emissive texture asset referenced by a cooked material request into the packaged content root.
        /// </summary>
        /// <param name="materialAssetPath">Absolute path to the authored material asset whose emissive texture should be packaged.</param>
        /// <param name="emissiveTextureAssetId">Imported emissive texture asset id that should be copied.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void CopyReferencedEmissiveTextureAsset(string materialAssetPath, string emissiveTextureAssetId, string buildRootPath) {
            CopyReferencedTextureAsset(materialAssetPath, emissiveTextureAssetId, buildRootPath);
        }

        /// <summary>
        /// Copies one imported texture asset referenced by a material into the packaged content root.
        /// </summary>
        /// <param name="materialAssetPath">Absolute path to the authored material asset whose texture should be packaged.</param>
        /// <param name="textureAssetId">Imported texture asset id that should be copied.</param>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void CopyReferencedTextureAsset(string materialAssetPath, string textureAssetId, string buildRootPath) {
            if (string.IsNullOrWhiteSpace(materialAssetPath)) {
                throw new ArgumentException("Material asset path must be provided.", nameof(materialAssetPath));
            }
            if (string.IsNullOrWhiteSpace(buildRootPath)) {
                throw new ArgumentException("Build root path must be provided.", nameof(buildRootPath));
            }
            if (string.IsNullOrWhiteSpace(textureAssetId)) {
                return;
            }

            TextureAsset textureAsset;
            if (!AssetImportManager.TryLoadImportedTextureAsset(textureAssetId, out textureAsset) || textureAsset == null) {
                string sourcePath = ResolveImportedTextureAssetPath(textureAssetId);
                throw new InvalidOperationException($"Imported texture '{textureAssetId}' at '{sourcePath}' could not be loaded for packaging.");
            }

            string cookedRelativePath = BuildImportedTextureCookedRelativePath(textureAssetId);
            if (!SupportsBuilderOwnedPlatformCookKind("texture")) {
                WriteAsset(Path.Combine(buildRootPath, cookedRelativePath), textureAsset);
            }
            if (!SupportsBuilderOwnedPlatformCookKind("texture")) {
                return;
            }

            string importedTextureSourcePath;
            try {
                importedTextureSourcePath = ResolveImportedTextureSourcePath(textureAssetId);
            } catch (Exception ex) {
                throw new InvalidOperationException($"Imported texture '{textureAssetId}' referenced by material '{materialAssetPath}' could not resolve an authored source texture path.", ex);
            }
            TextureAssetImportSettings settings;
            if (!AssetImportManager.TryLoadOrCreateTextureImportSettings(importedTextureSourcePath, out settings) || settings == null) {
                throw new InvalidOperationException($"Imported texture '{textureAssetId}' from source '{importedTextureSourcePath}' could not create import settings for builder-owned platform cooking.");
            }
            RememberTextureCookWorkItem(NormalizeRelativePath(Path.GetRelativePath(AssetsRootPath, importedTextureSourcePath)), cookedRelativePath, settings);
        }

        /// <summary>
        /// Resolves the diffuse texture asset id that one builder-backed material request will require at runtime.
        /// </summary>
        /// <param name="materialAsset">Source material asset used as the fallback source.</param>
        /// <param name="fieldValues">Final builder field values prepared for cooking.</param>
        /// <returns>Imported diffuse texture asset id that should be copied, or an empty string when the material has no imported texture.</returns>
        string ResolveReferencedDiffuseTextureAssetId(ShaderMaterialAsset materialAsset, IReadOnlyDictionary<string, string> fieldValues) {
            if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            }

            if (fieldValues != null &&
                fieldValues.TryGetValue("texture-id", out string diffuseTextureAssetId) &&
                !string.IsNullOrWhiteSpace(diffuseTextureAssetId)) {
                return diffuseTextureAssetId;
            }

            if (fieldValues != null &&
                fieldValues.TryGetValue("texture-relative-path", out string textureRelativePath) &&
                !string.IsNullOrWhiteSpace(textureRelativePath)) {
                if (!string.IsNullOrWhiteSpace(materialAsset.DiffuseTextureAssetId) &&
                    ImportedTextureRuntimePathResolver.PathMatchesAssetId(ResolveBuilderOwnedPlatformCookCapability("texture"), textureRelativePath, materialAsset.DiffuseTextureAssetId)) {
                    return materialAsset.DiffuseTextureAssetId;
                }
            }

            return materialAsset.DiffuseTextureAssetId ?? string.Empty;
        }

        /// <summary>
        /// Resolves the roughness texture asset id that one builder-backed material request will require at runtime.
        /// </summary>
        /// <param name="materialAsset">Source material asset used as the fallback source.</param>
        /// <param name="fieldValues">Final builder field values prepared for cooking.</param>
        /// <returns>Imported roughness texture asset id that should be copied, or an empty string when the material has no imported roughness texture.</returns>
        static string ResolveReferencedRoughnessTextureAssetId(ShaderMaterialAsset materialAsset, IReadOnlyDictionary<string, string> fieldValues) {
            if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            }

            if (fieldValues != null &&
                fieldValues.TryGetValue("roughness-texture-id", out string roughnessTextureAssetId) &&
                !string.IsNullOrWhiteSpace(roughnessTextureAssetId)) {
                return roughnessTextureAssetId;
            }

            return materialAsset.RoughnessTextureAssetId ?? string.Empty;
        }

        /// <summary>
        /// Resolves the emissive texture asset id that one builder-backed material request will require at runtime.
        /// </summary>
        /// <param name="materialAsset">Source material asset used as the fallback source.</param>
        /// <param name="fieldValues">Final builder field values prepared for cooking.</param>
        /// <returns>Imported emissive texture asset id that should be copied, or an empty string when the material has no imported emissive texture.</returns>
        static string ResolveReferencedEmissiveTextureAssetId(ShaderMaterialAsset materialAsset, IReadOnlyDictionary<string, string> fieldValues) {
            if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            }

            if (fieldValues != null &&
                fieldValues.TryGetValue("emissive-texture-id", out string emissiveTextureAssetId) &&
                !string.IsNullOrWhiteSpace(emissiveTextureAssetId)) {
                return emissiveTextureAssetId;
            }

            return materialAsset.EmissiveTextureAssetId ?? string.Empty;
        }

        /// <summary>
        /// Resolves one imported texture asset id to the serialized cache file produced by the project asset importer.
        /// </summary>
        /// <param name="assetId">Imported texture asset identifier stored on the material asset.</param>
        /// <returns>Absolute path to the serialized cached texture asset.</returns>
        string ResolveImportedTextureAssetPath(string assetId) {
            if (string.IsNullOrWhiteSpace(assetId)) {
                throw new ArgumentException("Imported texture asset id must be provided.", nameof(assetId));
            }

            return Path.Combine(ProjectRootPath, "cache", assetId);
        }

        /// <summary>
        /// Resolves one imported texture asset id back to the authored source texture file that produced it.
        /// </summary>
        /// <param name="assetId">Imported texture asset identifier stored on the material asset.</param>
        /// <returns>Absolute path to the authored source texture file.</returns>
        string ResolveImportedTextureSourcePath(string assetId) {
            if (string.IsNullOrWhiteSpace(assetId)) {
                throw new ArgumentException("Imported texture asset id must be provided.", nameof(assetId));
            }

            string sourcePath;
            if (!AssetImportManager.TryResolveImportedTextureSourcePath(assetId, out sourcePath) || string.IsNullOrWhiteSpace(sourcePath)) {
                throw new InvalidOperationException($"Imported texture '{assetId}' could not be resolved back to one authored source texture path.");
            }

            return sourcePath;
        }

        /// <summary>
        /// Builds the packaged relative path used for one imported texture asset.
        /// </summary>
        /// <param name="assetId">Imported texture asset identifier stored on the material asset.</param>
        /// <returns>Cooked relative path under the build root.</returns>
        string BuildImportedTextureCookedRelativePath(string assetId) {
            if (string.IsNullOrWhiteSpace(assetId)) {
                throw new ArgumentException("Imported texture asset id must be provided.", nameof(assetId));
            }

            return ImportedTextureRuntimePathResolver.BuildCookedRelativePath(ResolveBuilderOwnedPlatformCookCapability("texture"), assetId);
        }

        /// <summary>
        /// Records one builder-owned texture cook work item when the selected platform owns texture cooking.
        /// </summary>
        /// <param name="sourceRelativePath">Project-relative source texture path.</param>
        /// <param name="cookedRelativePath">Runtime-relative cooked texture path the builder must produce.</param>
        /// <param name="settings">Resolved texture import settings for the source asset.</param>
        void RememberTextureCookWorkItem(string sourceRelativePath, string cookedRelativePath, TextureAssetImportSettings settings) {
            if (!SupportsBuilderOwnedPlatformCookKind("texture")) {
                return;
            } else if (string.IsNullOrWhiteSpace(sourceRelativePath)) {
                throw new ArgumentException("Source relative path must be provided.", nameof(sourceRelativePath));
            } else if (string.IsNullOrWhiteSpace(cookedRelativePath)) {
                throw new ArgumentException("Cooked relative path must be provided.", nameof(cookedRelativePath));
            } else if (settings == null) {
                throw new ArgumentNullException(nameof(settings));
            }

            PlatformCookWorkItem workItem = EditorPlatformCookWorkItemFactory.CreateTextureWorkItem(
                PlatformDefinition,
                TargetPlatformId,
                ProjectRootPath,
                NormalizeSourceRelativePath(sourceRelativePath),
                cookedRelativePath,
                settings,
                FileHasher);
            RememberPlatformCookWorkItem(workItem);
        }

        /// <summary>
        /// Records one builder-owned font-atlas cook work item when the selected platform owns font-atlas cooking.
        /// </summary>
        /// <param name="sourceAssetPath">Absolute generated texture asset path that the builder should cook.</param>
        /// <param name="cookedAtlasTextureRelativePath">Runtime-relative cooked atlas texture path the builder must produce.</param>
        /// <param name="settings">Resolved import settings whose platform texture configuration should drive builder-owned font atlas cooking.</param>
        /// <param name="generatedSourceRootPath">Trusted containing root for the generated atlas source.</param>
        void RememberFontCookWorkItem(string sourceAssetPath, string cookedAtlasTextureRelativePath, AssetImportSettings settings, string generatedSourceRootPath) {
            if (!SupportsBuilderOwnedPlatformCookKind("texture")) {
                return;
            } else if (string.IsNullOrWhiteSpace(sourceAssetPath)) {
                throw new ArgumentException("Source asset path must be provided.", nameof(sourceAssetPath));
            } else if (string.IsNullOrWhiteSpace(cookedAtlasTextureRelativePath)) {
                throw new ArgumentException("Cooked atlas texture relative path must be provided.", nameof(cookedAtlasTextureRelativePath));
            } else if (settings == null) {
                throw new ArgumentNullException(nameof(settings));
            }

            PlatformCookWorkItem workItem = EditorPlatformCookWorkItemFactory.CreateGeneratedFontAtlasTextureWorkItem(
                PlatformDefinition,
                TargetPlatformId,
                sourceAssetPath,
                cookedAtlasTextureRelativePath,
                string.Empty,
                settings,
                FileHasher,
                generatedSourceRootPath);
            RememberPlatformCookWorkItem(workItem);
        }

        /// <summary>
        /// Records one builder-owned generated font-atlas cook work item for the editor default font atlas written under the build root.
        /// </summary>
        /// <param name="sourceAssetPath">Absolute generated texture source path written under the build root.</param>
        /// <param name="cookedAtlasTextureRelativePath">Runtime-relative cooked atlas texture path that the builder should produce.</param>
        /// <param name="sourceAssetId">Stable identifier of the generated source texture asset, or an empty string when the output path should become the fallback identifier.</param>
        /// <param name="generatedSourceRootPath">Trusted containing root for the generated atlas source.</param>
        void RememberGeneratedFontAtlasCookWorkItem(string sourceAssetPath, string cookedAtlasTextureRelativePath, string sourceAssetId, string generatedSourceRootPath) {
            if (!SupportsBuilderOwnedPlatformCookKind("texture")) {
                return;
            } else if (string.IsNullOrWhiteSpace(sourceAssetPath)) {
                throw new ArgumentException("Source asset path must be provided.", nameof(sourceAssetPath));
            } else if (string.IsNullOrWhiteSpace(cookedAtlasTextureRelativePath)) {
                throw new ArgumentException("Cooked atlas texture relative path must be provided.", nameof(cookedAtlasTextureRelativePath));
            }

            PlatformCookWorkItem workItem = EditorPlatformCookWorkItemFactory.CreateGeneratedFontAtlasTextureWorkItem(
                PlatformDefinition,
                TargetPlatformId,
                sourceAssetPath,
                cookedAtlasTextureRelativePath,
                sourceAssetId,
                FileHasher,
                generatedSourceRootPath);
            RememberPlatformCookWorkItem(workItem);
        }

        /// <summary>
        /// Stores one builder-owned platform cook work item once while preserving discovery order.
        /// </summary>
        /// <param name="workItem">Builder-owned work item to remember.</param>
        void RememberPlatformCookWorkItem(PlatformCookWorkItem workItem) {
            if (workItem == null) {
                return;
            }
            RememberSceneCookedPath(workItem.OutputRelativePath);

            if (PlatformCookWorkItemIds.Add(workItem.WorkItemId)) {
                PlatformCookWorkItems.Add(workItem);
            }
        }

        /// <summary>
        /// Returns whether the selected platform publishes one builder-owned cook capability for the supplied source asset kind.
        /// </summary>
        /// <param name="sourceAssetKind">Generic source asset kind to probe.</param>
        /// <returns>True when the selected platform wants the builder to own this asset-kind cook step.</returns>
        bool SupportsBuilderOwnedPlatformCookKind(string sourceAssetKind) {
            if (PlatformDefinition == null) {
                return false;
            } else if (string.IsNullOrWhiteSpace(sourceAssetKind)) {
                throw new ArgumentException("Source asset kind must be provided.", nameof(sourceAssetKind));
            }

            PlatformAssetCookCapabilityDefinition[] capabilities = PlatformDefinition.AssetCookCapabilities ?? [];
            for (int index = 0; index < capabilities.Length; index++) {
                PlatformAssetCookCapabilityDefinition capability = capabilities[index];
                if (capability == null) {
                    continue;
                }
                if (!string.Equals(capability.SourceAssetKind, sourceAssetKind, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                if (capability.OwnershipKind == PlatformAssetCookOwnershipKind.BuilderOwned) {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Loads one material-settings sidecar for build-time material translation.
        /// </summary>
        /// <param name="materialAssetPath">Absolute path to the authored material asset.</param>
        /// <param name="materialRelativePath">Project-relative material asset path used in diagnostics.</param>
        /// <returns>Deserialized material settings sidecar.</returns>
        PlatformAssetCookCapabilityDefinition ResolvePlatformCookCapability(string sourceAssetKind) {
            if (PlatformDefinition == null || string.IsNullOrWhiteSpace(sourceAssetKind)) {
                return null;
            }
            PlatformAssetCookCapabilityDefinition[] capabilities = PlatformDefinition.AssetCookCapabilities ?? [];
            for (int index = 0; index < capabilities.Length; index++) {
                PlatformAssetCookCapabilityDefinition capability = capabilities[index];
                if (capability != null && string.Equals(capability.SourceAssetKind, sourceAssetKind, StringComparison.OrdinalIgnoreCase)) {
                    return capability;
                }
            }
            return null;
        }
        PlatformAssetCookCapabilityDefinition ResolveBuilderOwnedPlatformCookCapability(string sourceAssetKind) {
            if (PlatformDefinition == null || string.IsNullOrWhiteSpace(sourceAssetKind)) {
                return null;
            }
            PlatformAssetCookCapabilityDefinition[] capabilities = PlatformDefinition.AssetCookCapabilities ?? [];
            for (int index = 0; index < capabilities.Length; index++) {
                PlatformAssetCookCapabilityDefinition capability = capabilities[index];
                if (capability != null && capability.OwnershipKind == PlatformAssetCookOwnershipKind.BuilderOwned && string.Equals(capability.SourceAssetKind, sourceAssetKind, StringComparison.OrdinalIgnoreCase)) {
                    return capability;
                }
            }
            return null;
        }
        MaterialAssetImportSettings LoadMaterialSettingsForCook(string materialAssetPath, string materialRelativePath, ShaderMaterialAsset materialAsset) {
            if (string.IsNullOrWhiteSpace(materialAssetPath)) {
                throw new ArgumentException("Material asset path must be provided.", nameof(materialAssetPath));
            } else if (string.IsNullOrWhiteSpace(materialRelativePath)) {
                throw new ArgumentException("Material relative path must be provided.", nameof(materialRelativePath));
            }

            if (PlatformMaterialPackagingPolicy.ShouldCook(MaterialBuilder, materialAsset)) {
                MaterialAssetImportSettings materialSettings = MaterialAssetSettingsService.LoadOrCreateInMemory(
                    materialAssetPath,
                    [TargetPlatformId],
                    ResolveSelectionModelForMaterialSettings);
                return materialSettings;
            }

            throw new InvalidOperationException($"Material '{materialRelativePath}' is missing settings required for target platform '{TargetPlatformId}'.");
        }

        /// <summary>
        /// Resolves the builder selection model used to seed missing material settings during packaging.
        /// </summary>
        /// <param name="platformId">Platform whose builder metadata should be returned.</param>
        /// <returns>Selection model backed by the active material builder definition.</returns>
        EditorPlatformBuildSelectionModel ResolveSelectionModelForMaterialSettings(string platformId) {
            if (!string.Equals(platformId, TargetPlatformId, StringComparison.OrdinalIgnoreCase)) {
                throw new InvalidOperationException($"Material settings were requested for unexpected platform '{platformId}'.");
            } else if (MaterialBuilder == null) {
                throw new InvalidOperationException("Material builder must exist before resolving material settings metadata.");
            }

            return EditorPlatformBuildSelectionModel.From(MaterialBuilder.Definition);
        }

        /// <summary>
        /// Returns true when one persisted material sidecar exposes valid settings for the requested platform.
        /// </summary>
        /// <param name="settings">Persisted material settings candidate.</param>
        /// <param name="platformId">Target platform whose settings should be validated.</param>
        /// <returns>True when the sidecar contains a non-empty schema id for the requested platform.</returns>
        static bool HasValidPlatformMaterialSettings(MaterialAssetProcessorSettings platformSettings) {
            if (platformSettings == null) {
                return false;
            }

            return !string.IsNullOrWhiteSpace(platformSettings.SchemaId);
        }

        /// <summary>
        /// Builds one builder-owned material translation request from the target-platform sidecar settings.
        /// </summary>
        /// <param name="reference">File-backed material reference being packaged.</param>
        /// <param name="materialAsset">Source serialized material asset.</param>
        /// <param name="materialSettings">Per-platform material settings sidecar.</param>
        /// <returns>Builder-owned material translation request.</returns>
        PlatformMaterialCookRequest BuildMaterialCookRequest(
            SceneAssetReference reference,
            ShaderMaterialAsset materialAsset,
            MaterialAssetImportSettings materialSettings) {
            if (reference == null) {
                throw new ArgumentNullException(nameof(reference));
            } else if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            } else if (materialSettings == null) {
                throw new ArgumentNullException(nameof(materialSettings));
            }

            if (!MaterialAssetSettingsService.TryResolvePlatformSettings(
                materialSettings,
                TargetPlatformId,
                SelectedEnvironmentId,
                out MaterialAssetProcessorSettings platformMaterialSettings)) {
                throw new InvalidOperationException($"Material '{reference.RelativePath}' is missing material settings for target platform '{TargetPlatformId}'.");
            }
            if (platformMaterialSettings == null) {
                throw new InvalidOperationException($"Material '{reference.RelativePath}' is missing material settings for target platform '{TargetPlatformId}'.");
            } else if (string.IsNullOrWhiteSpace(platformMaterialSettings.SchemaId)) {
                throw new InvalidOperationException($"Material '{reference.RelativePath}' is missing a schema id for target platform '{TargetPlatformId}'.");
            }

            MaterialAssetProcessorSettings cookMaterialSettings = ResolveCookMaterialSettings(platformMaterialSettings);
            Dictionary<string, string> fieldValues = BuildMaterialCookFieldValues(materialAsset, cookMaterialSettings);
            string materialAssetId = string.IsNullOrWhiteSpace(materialAsset.Id)
                ? reference.RelativePath
                : materialAsset.Id;
            return new PlatformMaterialCookRequest(
                materialAssetId,
                reference.RelativePath,
                TargetPlatformId,
                SelectedBuildProfileId,
                SelectedGraphicsProfileId,
                cookMaterialSettings.SchemaId,
                fieldValues, NumericPolicy);
        }

        /// <summary>
        /// Resolves the effective material settings used for one builder cook request without mutating the authored asset import document.
        /// </summary>
        /// <param name="platformMaterialSettings">Authored per-platform material settings.</param>
        /// <returns>Cook-request material settings compatible with the active builder contract.</returns>
        MaterialAssetProcessorSettings ResolveCookMaterialSettings(MaterialAssetProcessorSettings platformMaterialSettings) {
            if (platformMaterialSettings == null) {
                throw new ArgumentNullException(nameof(platformMaterialSettings));
            } else if (!UsesCookedPlatformOwnedMaterialResolution() || !IsStandardShaderSchema(platformMaterialSettings.SchemaId)) {
                return platformMaterialSettings;
            }

            MaterialAssetProcessorSettings cookMaterialSettings = CloneMaterialSettings(platformMaterialSettings);
            MaterialAssetSchemaSettingsService schemaSettingsService = new MaterialAssetSchemaSettingsService();
            if (schemaSettingsService.EnsureSelectedSchema(cookMaterialSettings, MaterialBuilder.Definition.MaterialSchemas) == null) {
                throw new InvalidOperationException("Cooked-platform-owned builders require at least one material schema.");
            }

            return cookMaterialSettings;
        }

        /// <summary>
        /// Clones one per-platform material settings object so build-time normalization does not rewrite authored import metadata in place.
        /// </summary>
        /// <param name="platformMaterialSettings">Per-platform material settings to copy.</param>
        /// <returns>Independent copy of the supplied material settings.</returns>
        MaterialAssetProcessorSettings CloneMaterialSettings(MaterialAssetProcessorSettings platformMaterialSettings) {
            if (platformMaterialSettings == null) {
                throw new ArgumentNullException(nameof(platformMaterialSettings));
            }

            return new MaterialAssetProcessorSettings {
                SchemaId = platformMaterialSettings.SchemaId,
                FieldValues = platformMaterialSettings.FieldValues != null
                    ? new Dictionary<string, string>(platformMaterialSettings.FieldValues, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                AssetReferenceValues = platformMaterialSettings.AssetReferenceValues != null
                    ? new Dictionary<string, SceneAssetReference>(platformMaterialSettings.AssetReferenceValues, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, SceneAssetReference>(StringComparer.OrdinalIgnoreCase)
            };
        }

        /// <summary>
        /// Builds the final field-value map used for one material cook request.
        /// </summary>
        /// <param name="materialSettings">Target-platform material settings to translate.</param>
        /// <returns>Field-value map ready for builder consumption.</returns>
        Dictionary<string, string> BuildMaterialCookFieldValues(ShaderMaterialAsset materialAsset, MaterialAssetProcessorSettings materialSettings) {
            if (materialSettings == null) {
                throw new ArgumentNullException(nameof(materialSettings));
            } else if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            }

            Dictionary<string, string> fieldValues = new MaterialAssetReferenceProjectionService().CreateResolvedFieldValues(materialSettings);

            bool useCustomShader = IsCustomShaderEnabled(fieldValues);
            bool usesCookedPlatformOwnedMaterialResolution = UsesCookedPlatformOwnedMaterialResolution();
            if (IsStandardShaderSchema(materialSettings.SchemaId) && !useCustomShader) {
                fieldValues[VariantFieldId] = StandardShaderVariantName;
                if (!usesCookedPlatformOwnedMaterialResolution) {
                    ShaderAsset shaderAsset = BuiltInShaderAssetLibrary.Load(EditorPlatformShaderTargetResolver.Resolve(TargetPlatformId), StandardShaderFileName);
                    fieldValues[ShaderAssetIdFieldId] = shaderAsset.Id;
                    fieldValues[VertexProgramFieldId] = StandardVertexProgramName;
                    fieldValues[PixelProgramFieldId] = StandardPixelProgramName;
                }
            } else if (IsStandardShaderSchema(materialSettings.SchemaId) && useCustomShader) {
                fieldValues[VariantFieldId] = materialAsset.Variant;
            } else {
                fieldValues[VariantFieldId] = MeshVariantName;
            }

            if (IsStandardShaderSchema(materialSettings.SchemaId) && useCustomShader) {
                ResolveCustomShaderCookField(fieldValues, materialAsset, ShaderAssetIdFieldId, StandardShaderAssetId);
                ResolveCustomShaderCookField(fieldValues, materialAsset, VertexProgramFieldId, StandardVertexProgramName);
                ResolveCustomShaderCookField(fieldValues, materialAsset, PixelProgramFieldId, StandardPixelProgramName);
            }

            ApplyImportedTextureCookField(fieldValues, materialAsset);

            return fieldValues;
        }

        /// <summary>
        /// Populates one builder-visible imported texture path when the target material schema expects a cooked runtime texture payload.
        /// </summary>
        /// <param name="fieldValues">Cook field-value map being prepared for the platform builder.</param>
        /// <param name="materialAsset">Source material asset used as the fallback source for authored values.</param>
        void ApplyImportedTextureCookField(Dictionary<string, string> fieldValues, ShaderMaterialAsset materialAsset) {
            if (fieldValues == null) {
                throw new ArgumentNullException(nameof(fieldValues));
            } else if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            }

            if (fieldValues.TryGetValue("texture-relative-path", out string textureRelativePath) &&
                !string.IsNullOrWhiteSpace(textureRelativePath)) {
                ValidateImportedTextureCookField(fieldValues, materialAsset, textureRelativePath);
                return;
            }

            string diffuseTextureAssetId = ResolveReferencedDiffuseTextureAssetId(materialAsset, fieldValues);
            if (string.IsNullOrWhiteSpace(diffuseTextureAssetId)) {
                return;
            }

            fieldValues["texture-relative-path"] = BuildImportedTextureCookedRelativePath(diffuseTextureAssetId);
        }

        /// <summary>
        /// Validates one pre-existing imported texture path against the current platform runtime path convention.
        /// </summary>
        /// <param name="fieldValues">Cook field-value map being prepared for the platform builder.</param>
        /// <param name="materialAsset">Source material asset used to resolve the imported texture asset id.</param>
        /// <param name="textureRelativePath">Current cooked texture-relative path already present on the field map.</param>
        void ValidateImportedTextureCookField(Dictionary<string, string> fieldValues, ShaderMaterialAsset materialAsset, string textureRelativePath) {
            if (fieldValues == null) {
                throw new ArgumentNullException(nameof(fieldValues));
            } else if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            } else if (string.IsNullOrWhiteSpace(textureRelativePath)) {
                throw new ArgumentException("Texture relative path must be provided.", nameof(textureRelativePath));
            }

            string diffuseTextureAssetId = ResolveReferencedDiffuseTextureAssetId(materialAsset, fieldValues);
            if (string.IsNullOrWhiteSpace(diffuseTextureAssetId)) {
                throw new InvalidOperationException(
                    $"Material settings contain imported texture path '{textureRelativePath}' without a current texture asset id. Regenerate the material settings for the current format.");
            }

            string canonicalTextureRelativePath = BuildImportedTextureCookedRelativePath(diffuseTextureAssetId);
            if (!string.Equals(textureRelativePath, canonicalTextureRelativePath, StringComparison.OrdinalIgnoreCase)) {
                throw new InvalidOperationException(
                    $"Material settings contain noncanonical imported texture path '{textureRelativePath}' for texture asset '{diffuseTextureAssetId}'. The current path is '{canonicalTextureRelativePath}'. Regenerate the material settings for the current format.");
            }
        }

        /// <summary>
        /// Preserves an authored custom shader field when present, otherwise falls back to the current material value or the supplied default.
        /// </summary>
        /// <param name="fieldValues">Field values being prepared for the cook request.</param>
        /// <param name="materialAsset">Current material asset used as the fallback source.</param>
        /// <param name="fieldId">Field identifier to resolve.</param>
        /// <param name="fallbackValue">Fallback value used when the material asset is blank.</param>
        void ResolveCustomShaderCookField(
            Dictionary<string, string> fieldValues,
            ShaderMaterialAsset materialAsset,
            string fieldId,
            string fallbackValue) {
            if (fieldValues == null) {
                throw new ArgumentNullException(nameof(fieldValues));
            } else if (materialAsset == null) {
                throw new ArgumentNullException(nameof(materialAsset));
            } else if (string.IsNullOrWhiteSpace(fieldId)) {
                throw new ArgumentException("Field id must be provided.", nameof(fieldId));
            }

            string currentValue;
            if (fieldValues.TryGetValue(fieldId, out currentValue) && !string.IsNullOrWhiteSpace(currentValue)) {
                return;
            }

            string fallbackFieldValue = fieldId == ShaderAssetIdFieldId ? materialAsset.ShaderAssetId : fieldId == VertexProgramFieldId ? materialAsset.VertexProgram : materialAsset.PixelProgram;
            if (string.IsNullOrWhiteSpace(fallbackFieldValue)) {
                fallbackFieldValue = fallbackValue;
            }

            fieldValues[fieldId] = fallbackFieldValue ?? string.Empty;
        }

        /// <summary>
        /// Determines whether custom shader overrides are enabled in one field-value map.
        /// </summary>
        /// <param name="fieldValues">Material field values keyed by field id.</param>
        /// <returns>True when custom shader mode is enabled.</returns>
        bool IsCustomShaderEnabled(Dictionary<string, string> fieldValues) {
            if (fieldValues == null) {
                return false;
            }

            string customShaderValue;
            if (!fieldValues.TryGetValue(UseCustomShaderFieldId, out customShaderValue)) {
                return false;
            }

            return string.Equals(customShaderValue, "true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Determines whether one schema should use the standard shader defaults.
        /// </summary>
        /// <param name="schemaId">Material schema identifier to inspect.</param>
        /// <returns>True when the schema uses the standard shader path.</returns>
        bool IsStandardShaderSchema(string schemaId) {
            return string.Equals(schemaId, StandardShaderSchemaId, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns whether the active material builder resolves materials through the cooked-platform-owned runtime contract.
        /// </summary>
        /// <returns>True when the active material builder uses cooked-platform-owned material resolution.</returns>
        bool UsesCookedPlatformOwnedMaterialResolution() {
            if (MaterialBuilder == null || MaterialBuilder.Definition == null || MaterialBuilder.Definition.RuntimeGenerationContract == null) {
                return false;
            }

            return MaterialBuilder.Definition.RuntimeGenerationContract.MaterialResolutionMode == RuntimeMaterialResolutionMode.CookedPlatformOwned;
        }

        /// <summary>
        /// Ensures the packaged generated standard material exists under the build root.
        /// </summary>
        /// <param name="buildRootPath">Absolute build root path that receives packaged assets.</param>
        void EnsureGeneratedStandardMaterialAssets(string buildRootPath) {
            if (MaterialBuilder == null) {
                if (UsesXboxAuthoredShaderSubset()) {
                    throw new InvalidOperationException("Xbox shader profile requires an explicit authored material; generated ForwardStandardShader materials are not supported by the initial NV2A subset.");
                }
                string shaderAssetId = EnsureStandardShaderAsset(buildRootPath);
                ShaderMaterialAsset materialAsset = new ShaderMaterialAsset {
                    Id = "Engine.Materials.Standard.material",
                    ShaderAssetId = shaderAssetId,
                    VertexProgram = StandardVertexProgramName,
                    PixelProgram = StandardPixelProgramName,
                    Variant = StandardShaderVariantName,
                    ConstantBuffers = [
                        StandardMaterialBaseColorDefaults.CreateWhiteConstantBufferAsset(),
                        new MaterialConstantBufferAsset {
                            Name = StandardMaterialEmissiveColorDefaults.EmissiveColorBufferName,
                            Data = StandardMaterialEmissiveColorDefaults.CreateDefaultConstantBufferData()
                        }
                    ]
                };
                WriteAsset(Path.Combine(buildRootPath, StandardGeneratedMaterialRelativePath), materialAsset);
                RememberMaterialOutput(StandardGeneratedMaterialRelativePath, StandardGeneratedMaterialAssetId);
                return;
            }

            MaterialAssetProcessorSettings standardMaterialSettings = new MaterialAssetProcessorSettings();
            MaterialAssetSchemaSettingsService schemaSettingsService = new MaterialAssetSchemaSettingsService();
            if (schemaSettingsService.EnsureSelectedSchema(standardMaterialSettings, MaterialBuilder.Definition.MaterialSchemas) == null) {
                throw new InvalidOperationException("The generated standard material requires at least one material schema.");
            }

            ShaderMaterialAsset generatedMaterialAsset = new ShaderMaterialAsset();
            Dictionary<string, string> standardMaterialFieldValues = BuildMaterialCookFieldValues(generatedMaterialAsset, standardMaterialSettings);
            if (standardMaterialFieldValues.ContainsKey("casts-shadow")) {
                standardMaterialFieldValues["casts-shadow"] = generatedMaterialAsset.CastsShadows ? "true" : "false";
            }
            if (standardMaterialFieldValues.ContainsKey("receives-shadow")) {
                standardMaterialFieldValues["receives-shadow"] = generatedMaterialAsset.ReceivesShadows ? "true" : "false";
            }
            standardMaterialFieldValues[VariantFieldId] = StandardShaderVariantName;
            PlatformMaterialCookResult cookResult = MaterialBuilder.CookMaterial(new PlatformMaterialCookRequest(
                StandardGeneratedMaterialAssetId,
                EngineGeneratedAssetProvider.StandardMaterialRelativePath,
                TargetPlatformId,
                SelectedBuildProfileId,
                SelectedGraphicsProfileId,
                standardMaterialSettings.SchemaId,
                standardMaterialFieldValues, NumericPolicy));
            // Platform-owned materials need no generic shader. Only materialize the
            // built-in shader when the producer actually declares it as a dependency.
            foreach (PlatformShaderDependency dependency in cookResult.ReferencedShaderDependencies) {
                if (dependency != null && string.Equals(dependency.ShaderAssetId, StandardShaderAssetId, StringComparison.Ordinal)) {
                    EnsureStandardShaderAsset(buildRootPath);
                    break;
                }
            }
            RememberReferencedShaderDependencies(cookResult.ReferencedShaderDependencies);
            WriteBytes(Path.Combine(buildRootPath, StandardGeneratedMaterialRelativePath), cookResult.CookedMaterialBytes);
            RememberMaterialOutput(StandardGeneratedMaterialRelativePath, StandardGeneratedMaterialAssetId);
        }

        /// <summary>Emits and declares the target-specific builtin shader for generated or file-backed standard materials without creating an unrelated material.</summary>
        /// <param name="buildRootPath">Cooked content root receiving the shared standard shader when the platform uses raw shader material resolution.</param>
        /// <returns>The builtin shader identity used by generated standard materials.</returns>
        string EnsureStandardShaderAsset(string buildRootPath) {
            string shaderAssetId = StandardShaderAssetId;
            if (ShouldWriteGeneratedStandardShaderAsset()) {
                ShaderAsset shaderAsset = BuiltInShaderAssetLibrary.Load(EditorPlatformShaderTargetResolver.Resolve(TargetPlatformId), StandardShaderFileName);
                shaderAssetId = shaderAsset.Id;
                string shaderRelativePath = EditorPlatformShaderTargetResolver.ResolveStandardShaderRelativePath(TargetPlatformId);
                WriteAsset(Path.Combine(buildRootPath, shaderRelativePath), shaderAsset);
                RememberShaderOutput(shaderRelativePath, shaderAssetId);
            } else if (MaterialBuilder == null) {
                throw new InvalidOperationException("Generated standard materials for cooked-platform-owned builders require a material builder.");
            }

            return shaderAssetId;
        }

        /// <summary>
        /// Returns whether the generated standard shader asset should be written for the current target platform.
        /// Builders that publish shader artifact cooking compile every material-reported shader dependency, including
        /// the standard shader, into their own declared outputs, so the editor's built-in copy is not staged for them.
        /// </summary>
        /// <returns>True when the shared shader-backed standard material should be staged; otherwise false.</returns>
        bool ShouldWriteGeneratedStandardShaderAsset() {
            return !UsesCookedPlatformOwnedMaterialResolution() && MaterialBuilder is not IPlatformShaderArtifactBuilder;
        }

        /// <summary>
        /// Identifies the opt-in Xbox raw shader subset, which cannot implicitly supply the desktop standard material.
        /// </summary>
        bool UsesXboxAuthoredShaderSubset() {
            return string.Equals(TargetPlatformId, "xbox", StringComparison.OrdinalIgnoreCase)
                && PlatformDefinition?.RuntimeGenerationContract?.MaterialResolutionMode == RuntimeMaterialResolutionMode.RawShaderBacked;
        }

        /// <summary>
        /// Records one material output immediately after its bytes have been written into the cooked content root.
        /// </summary>
        /// <param name="cookedRelativePath">Runtime-relative cooked material path.</param>
        /// <param name="materialAssetId">Stable authored or generated material identity.</param>
        void RememberMaterialOutput(string cookedRelativePath, string materialAssetId) {
            if (string.IsNullOrWhiteSpace(materialAssetId)) {
                throw new InvalidOperationException($"Cooked material '{cookedRelativePath}' must include a stable material id.");
            }

            string variantId = string.IsNullOrWhiteSpace(TargetPlatformId) ? "shared" : TargetPlatformId;
            RememberCookedArtifactDeclaration(new PlatformCookedArtifactDeclaration(
                NormalizeRelativePath(cookedRelativePath),
                materialAssetId,
                "material",
                variantId));
        }

        /// <summary>
        /// Records one generated or staged shader output immediately after its bytes have been written into the cooked content root.
        /// </summary>
        /// <param name="cookedRelativePath">Runtime-relative cooked shader path.</param>
        /// <param name="shaderAssetId">Stable shader identity.</param>
        void RememberShaderOutput(string cookedRelativePath, string shaderAssetId) {
            if (string.IsNullOrWhiteSpace(shaderAssetId)) {
                throw new InvalidOperationException($"Cooked shader '{cookedRelativePath}' must include a stable shader id.");
            }

            string variantId = string.IsNullOrWhiteSpace(TargetPlatformId) ? "shared" : TargetPlatformId;
            RememberCookedArtifactDeclaration(new PlatformCookedArtifactDeclaration(
                NormalizeRelativePath(cookedRelativePath),
                shaderAssetId,
                "shader",
                variantId));
        }

        /// <summary>
        /// Records one explicit cooked material or shader output and rejects conflicting ownership for the same path.
        /// </summary>
        /// <param name="declaration">Producer-declared cooked artifact identity.</param>
        void RememberCookedArtifactDeclaration(PlatformCookedArtifactDeclaration declaration) {
            if (declaration == null) {
                throw new ArgumentNullException(nameof(declaration));
            }

            if (CookedArtifactDeclarationsByPath.TryGetValue(declaration.RelativePath, out PlatformCookedArtifactDeclaration existingDeclaration)) {
                if (string.Equals(existingDeclaration.LogicalArtifactId, declaration.LogicalArtifactId, StringComparison.Ordinal)
                    && string.Equals(existingDeclaration.ArtifactKind, declaration.ArtifactKind, StringComparison.Ordinal)
                    && string.Equals(existingDeclaration.VariantId, declaration.VariantId, StringComparison.Ordinal)) {
                    return;
                }

                throw new InvalidOperationException($"Cooked artifact path '{declaration.RelativePath}' was declared with conflicting identities.");
            }

            CookedArtifactDeclarationsByPath.Add(declaration.RelativePath, declaration);
            CookedArtifactDeclarations.Add(declaration);
        }

        /// <summary>
        /// Tracks one complete material-reported shader dependency.
        /// </summary>
        /// <param name="dependency">Shader dependency reported by one material cook operation.</param>
        void RememberReferencedShaderDependency(PlatformShaderDependency dependency) {
            if (dependency == null) {
                throw new ArgumentNullException(nameof(dependency));
            }

            string shaderAssetId = dependency.ShaderAssetId;
            if (string.IsNullOrWhiteSpace(shaderAssetId)) {
                throw new InvalidOperationException("Material assets used by packaged scenes must include a shader asset id.");
            }

            string dependencyKey = string.Concat(shaderAssetId, "\n", dependency.VertexProgramName, "\n", dependency.PixelProgramName, "\n", dependency.VariantName);
            if (ReferencedShaderDependencyKeys.Add(dependencyKey)) {
                ReferencedShaderDependencies.Add(dependency);
            }
        }

        /// <summary>
        /// Creates one packaged file-backed scene reference for the supplied relative path.
        /// </summary>
        /// <param name="relativePath">Packaged asset path relative to the build root.</param>
        /// <returns>File-backed packaged scene reference.</returns>
        SceneAssetReference CreateFileSystemReference(string relativePath) {
            RememberSceneCookedPath(relativePath);
            return global::helengine.SceneAssetReferenceFactory.Rehydrate(
                SceneAssetReferenceSourceKind.FileSystem,
                ResolveRuntimeReferencePath(relativePath),
                string.Empty,
                string.Empty);
        }

        /// <summary>
        /// Tracks complete shader dependencies returned by one builder-owned material cook result.
        /// </summary>
        /// <param name="shaderDependencies">Complete shader dependencies to record.</param>
        void RememberReferencedShaderDependencies(IReadOnlyList<PlatformShaderDependency> shaderDependencies) {
            if (shaderDependencies == null) {
                throw new ArgumentNullException(nameof(shaderDependencies));
            }

            for (int index = 0; index < shaderDependencies.Count; index++) {
                RememberReferencedShaderDependency(shaderDependencies[index]);
            }
        }

        /// <summary>
        /// Creates one packaged generated asset reference that preserves generated ownership semantics while pointing at one cooked file.
        /// </summary>
        /// <param name="relativePath">Cooked packaged file path.</param>
        /// <param name="providerId">Stable generated provider id.</param>
        /// <param name="assetId">Stable generated asset id.</param>
        /// <returns>Generated scene asset reference targeting the cooked packaged file.</returns>
        SceneAssetReference CreateGeneratedPackagedReference(string relativePath, string providerId, string assetId) {
            RememberSceneCookedPath(relativePath);
            if (string.IsNullOrWhiteSpace(providerId)) {
                throw new ArgumentException("Generated provider id must be provided.", nameof(providerId));
            }
            if (string.IsNullOrWhiteSpace(assetId)) {
                throw new ArgumentException("Generated asset id must be provided.", nameof(assetId));
            }

            return global::helengine.SceneAssetReferenceFactory.Rehydrate(
                SceneAssetReferenceSourceKind.Generated,
                ResolveRuntimeReferencePath(relativePath),
                providerId,
                assetId);
        }

        /// <summary>
        /// Writes one packaged font asset to disk.
        /// </summary>
        /// <param name="fullPath">Absolute output path.</param>
        /// <param name="fontAsset">Font asset to serialize.</param>
        void WriteFontAsset(string fullPath, FontAsset fontAsset) {
            RememberSceneCookedOutput(fullPath);
            if (string.IsNullOrWhiteSpace(fullPath)) {
                throw new ArgumentException("Output path must be provided.", nameof(fullPath));
            }
            if (fontAsset == null) {
                throw new ArgumentNullException(nameof(fontAsset));
            }

            string directoryPath = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directoryPath)) {
                throw new InvalidOperationException("Output directory could not be resolved.");
            }

            Directory.CreateDirectory(directoryPath);
            using FileStream stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None);
            FontAssetBinarySerializer.Serialize(stream, fontAsset);
        }

        /// <summary>
        /// Resolves one project-relative asset path beneath the source `assets` folder.
        /// </summary>
        /// <param name="relativePath">Project-relative asset path.</param>
        /// <returns>Absolute source asset path.</returns>
        string ResolveProjectAssetPath(string relativePath) {
            if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new ArgumentException("Relative path must be provided.", nameof(relativePath));
            }

            string normalizedRelativePath = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            string fullPath = Path.GetFullPath(Path.Combine(AssetsRootPath, normalizedRelativePath));
            string assetsRootPrefix = EnsureTrailingDirectorySeparator(AssetsRootPath);
            if (!fullPath.StartsWith(assetsRootPrefix, StringComparison.OrdinalIgnoreCase)) {
                throw new InvalidOperationException("Project asset paths must stay inside the source assets folder.");
            }

            return fullPath;
        }

        /// <summary>
        /// Builds one packaged scene relative path for an authored scene id.
        /// </summary>
        /// <param name="sceneId">Project-relative scene id.</param>
        /// <param name="sceneIndex">Zero-based selection index used to reserve the canonical main-scene path.</param>
        /// <returns>Packaged scene relative path beneath the cooked scenes root.</returns>
        string BuildPackagedSceneRelativePath(string sceneId, int sceneIndex) {
            return PackagedScenePathResolver.BuildRelativePath(sceneId, sceneIndex);
        }

        /// <summary>
        /// Builds one packaged processed-model relative path for an authored source-model reference.
        /// </summary>
        /// <param name="relativePath">Original project-relative source-model path.</param>
        /// <returns>Packaged processed-model relative path.</returns>
        string BuildImportedModelRelativePath(string relativePath) {
            string normalizedRelativePath = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            string changedExtensionPath = Path.ChangeExtension(normalizedRelativePath, ".hasset");
            return NormalizeRelativePath(Path.Combine("cooked", "imported", changedExtensionPath));
        }

        /// <summary>
        /// Resolves one packaged model asset path into the runtime artifact path consumed by the active platform.
        /// </summary>
        /// <param name="relativePath">Packaged model asset path written into the build root.</param>
        /// <returns>Runtime model asset path that should be serialized into scene references.</returns>
        string BuildRuntimeModelReferenceRelativePath(string relativePath) {
            string normalizedRelativePath = NormalizeRelativePath(relativePath);
            return normalizedRelativePath;
        }

        /// <summary>
        /// Builds one cooked packaged-font relative path for an authored source-font reference.
        /// </summary>
        /// <param name="relativePath">Original project-relative source-font path.</param>
        /// <returns>Cooked packaged-font relative path.</returns>
        string BuildCookedFontRelativePath(string relativePath) {
            string normalizedRelativePath = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            string changedExtensionPath = Path.ChangeExtension(normalizedRelativePath, ".hefont");
            return NormalizeRelativePath(Path.Combine("cooked", changedExtensionPath));
        }

        /// <summary>
        /// Builds one cooked atlas-texture relative path for an authored source-font reference.
        /// </summary>
        /// <param name="relativePath">Original project-relative source-font path.</param>
        /// <returns>Cooked packaged atlas-texture relative path.</returns>
        string BuildCookedFontAtlasTextureRelativePath(string relativePath) {
            string normalizedRelativePath = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            string changedExtensionPath = Path.ChangeExtension(normalizedRelativePath, ".hetex");
            return NormalizeRelativePath(Path.Combine("cooked", changedExtensionPath));
        }

        /// <summary>
        /// Builds one cooked packaged-material relative path for an authored file-backed material reference.
        /// </summary>
        /// <param name="relativePath">Original project-relative material path.</param>
        /// <returns>Cooked packaged-material relative path.</returns>
        string BuildCookedMaterialRelativePath(string relativePath) {
            string normalizedRelativePath = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            return NormalizeRelativePath(Path.Combine("cooked", normalizedRelativePath));
        }

        /// <summary>
        /// Builds one cooked packaged-audio relative path for an authored source-audio reference.
        /// </summary>
        /// <param name="relativePath">Original project-relative audio path.</param>
        /// <returns>Cooked packaged-audio relative path.</returns>
        string BuildCookedAudioRelativePath(string relativePath) {
            string normalizedRelativePath = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            string changedExtensionPath = Path.ChangeExtension(normalizedRelativePath, ".hasset");
            return NormalizeRelativePath(Path.Combine("cooked", changedExtensionPath));
        }

        /// <summary>
        /// Reads one <see cref="float4"/> value from the current payload position.
        /// </summary>
        /// <param name="reader">Reader positioned at the vector payload.</param>
        /// <returns>Decoded <see cref="float4"/> value.</returns>
        float4 ReadFloat4(EngineBinaryReader reader) {
            if (reader == null) {
                throw new ArgumentNullException(nameof(reader));
            }

            return new float4(
                reader.ReadSingle(),
                reader.ReadSingle(),
                reader.ReadSingle(),
                reader.ReadSingle());
        }

        /// <summary>
        /// Writes one <see cref="float4"/> value into the current payload.
        /// </summary>
        /// <param name="writer">Writer receiving the vector payload.</param>
        /// <param name="value">Vector value to encode.</param>
        void WriteFloat4(EngineBinaryWriter writer, float4 value) {
            if (writer == null) {
                throw new ArgumentNullException(nameof(writer));
            }

            writer.WriteSingle((float)(value.X));
            writer.WriteSingle((float)(value.Y));
            writer.WriteSingle((float)(value.Z));
            writer.WriteSingle((float)(value.W));
        }

        /// <summary>
        /// Reads one camera clear-settings payload from the current reader position.
        /// </summary>
        /// <param name="reader">Reader positioned at the clear-settings payload.</param>
        /// <returns>Decoded camera clear settings.</returns>
        CameraClearSettings ReadClearSettings(EngineBinaryReader reader) {
            if (reader == null) {
                throw new ArgumentNullException(nameof(reader));
            }

            return new CameraClearSettings(
                reader.ReadByte() != 0,
                ReadFloat4(reader),
                reader.ReadByte() != 0,
                reader.ReadSingle(),
                reader.ReadByte() != 0,
                reader.ReadByte());
        }

        /// <summary>
        /// Writes one camera clear-settings payload into the current writer position.
        /// </summary>
        /// <param name="writer">Writer receiving the clear-settings payload.</param>
        /// <param name="settings">Camera clear settings to encode.</param>
        void WriteClearSettings(EngineBinaryWriter writer, CameraClearSettings settings) {
            if (writer == null) {
                throw new ArgumentNullException(nameof(writer));
            }

            writer.WriteByte(settings.ClearColorEnabled ? (byte)1 : (byte)0);
            WriteFloat4(writer, settings.ClearColor);
            writer.WriteByte(settings.ClearDepthEnabled ? (byte)1 : (byte)0);
            writer.WriteSingle(settings.ClearDepth);
            writer.WriteByte(settings.ClearStencilEnabled ? (byte)1 : (byte)0);
            writer.WriteByte(settings.ClearStencil);
        }

        /// <summary>
        /// Reads one camera render-settings payload from the current reader position.
        /// </summary>
        /// <param name="reader">Reader positioned at the render-settings payload.</param>
        /// <returns>Decoded camera render settings.</returns>
        CameraRenderSettings ReadRenderSettings(EngineBinaryReader reader) {
            if (reader == null) {
                throw new ArgumentNullException(nameof(reader));
            }

            return new CameraRenderSettings {
                DepthPrepassMode = (DepthPrepassMode)reader.ReadByte(),
                ShadowDistance = reader.ReadSingle(),
                PostProcessTier = (PostProcessTier)reader.ReadByte()
            };
        }

        /// <summary>
        /// Writes one camera render-settings payload into the current writer position.
        /// </summary>
        /// <param name="writer">Writer receiving the render-settings payload.</param>
        /// <param name="settings">Camera render settings to encode.</param>
        void WriteRenderSettings(EngineBinaryWriter writer, CameraRenderSettings settings) {
            if (writer == null) {
                throw new ArgumentNullException(nameof(writer));
            } else if (settings == null) {
                throw new ArgumentNullException(nameof(settings));
            }

            writer.WriteByte((byte)settings.DepthPrepassMode);
            writer.WriteSingle(settings.ShadowDistance);
            writer.WriteByte((byte)settings.PostProcessTier);
        }

        /// <summary>
        /// Normalizes one packaged scene-camera layer mask into the runtime scene layer used by the current Windows player loader.
        /// </summary>
        /// <param name="layerMask">Serialized authored camera layer mask.</param>
        /// <returns>Runtime layer mask used by packaged Windows players.</returns>
        ushort NormalizePackagedCameraLayerMask(ushort layerMask) {
            return RuntimeSceneLayerMask;
        }

        /// <summary>
        /// Normalizes one packaged scene-entity layer mask into the runtime scene layer used by packaged Windows players.
        /// </summary>
        /// <param name="layerMask">Serialized authored entity layer mask.</param>
        /// <returns>Runtime layer mask used by packaged Windows players.</returns>
        ushort NormalizePackagedEntityLayerMask(ushort layerMask) {
            if (layerMask == EditorLayerMasks.SceneObjects) {
                return RuntimeSceneLayerMask;
            }

            return layerMask;
        }

        /// <summary>
        /// Writes one serialized asset payload to disk.
        /// </summary>
        /// <param name="fullPath">Absolute output path.</param>
        /// <param name="asset">Serialized asset to write.</param>
        void WriteAsset(string fullPath, Asset asset) {
            RememberSceneCookedOutput(fullPath);
            if (string.IsNullOrWhiteSpace(fullPath)) {
                throw new ArgumentException("Output path must be provided.", nameof(fullPath));
            }
            if (asset == null) {
                throw new ArgumentNullException(nameof(asset));
            }

            string directoryPath = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directoryPath)) {
                throw new InvalidOperationException("Output directory could not be resolved.");
            }

            Directory.CreateDirectory(directoryPath);
            using FileStream stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None);
            AssetSerializer.Serialize(stream, asset, NumericPolicy);
        }

        /// <summary>
        /// Writes one cooked binary payload to disk and records it among the current scene's outputs.
        /// </summary>
        /// <param name="fullPath">Absolute output path.</param>
        /// <param name="data">Serialized asset bytes to write.</param>
        void WriteBytes(string fullPath, byte[] data) {
            RememberSceneCookedOutput(fullPath);
            if (string.IsNullOrWhiteSpace(fullPath)) {
                throw new ArgumentException("Output path must be provided.", nameof(fullPath));
            } else if (data == null) {
                throw new ArgumentNullException(nameof(data));
            }

            string directoryPath = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directoryPath)) {
                throw new InvalidOperationException("Output directory could not be resolved.");
            }

            Directory.CreateDirectory(directoryPath);
            File.WriteAllBytes(fullPath, data);
        }

        /// <summary>
        /// Copies one file into the packaged build root, creating parent folders when required.
        /// </summary>
        /// <param name="sourcePath">Absolute source file path.</param>
        /// <param name="targetPath">Absolute packaged output path.</param>
        void CopyFile(string sourcePath, string targetPath) {
            RememberSceneCookedOutput(targetPath);
            if (string.IsNullOrWhiteSpace(sourcePath)) {
                throw new ArgumentException("Source path must be provided.", nameof(sourcePath));
            }
            if (string.IsNullOrWhiteSpace(targetPath)) {
                throw new ArgumentException("Target path must be provided.", nameof(targetPath));
            }

            string directoryPath = Path.GetDirectoryName(targetPath);
            if (string.IsNullOrWhiteSpace(directoryPath)) {
                throw new InvalidOperationException("Copy target directory could not be resolved.");
            }

            Directory.CreateDirectory(directoryPath);
            File.Copy(sourcePath, targetPath, true);
        }

        /// <summary>Records a target-selected dependency even when its bytes were already emitted by another scene.</summary>
        /// <param name="relativePath">Canonical cooked path selected by the packaging operation.</param>
        void RememberSceneCookedPath(string relativePath) {
            if (CurrentSceneCookedPaths != null) {
                CurrentSceneCookedPaths.Add(CanonicalPackagedAssetPath.Normalize(relativePath));
            }
        }

        /// <summary>Records materialized runtime outputs while excluding temporary generated source inputs used by later platform cook work items.</summary>
        /// <param name="fullPath">Absolute file written by the active scene's packaging operation.</param>
        void RememberSceneCookedOutput(string fullPath) {
            if (CurrentSceneCookedPaths == null || string.IsNullOrWhiteSpace(fullPath)) {
                return;
            }
            string relativePath = Path.GetRelativePath(CurrentCookRootPath, fullPath);
            if (relativePath.Replace('\\', '/').StartsWith("generated/", StringComparison.Ordinal)) {
                return;
            }
            if (!Path.IsPathRooted(relativePath) && relativePath != ".." && !relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) {
                RememberSceneCookedPath(relativePath);
            }
        }

        /// <summary>
        /// Normalizes one relative path to use forward slashes for persisted scene references.
        /// </summary>
        /// <param name="relativePath">Relative path to normalize.</param>
        /// <returns>Normalized forward-slash relative path.</returns>
        string NormalizeRelativePath(string relativePath) {
            if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new ArgumentException("Relative path must be provided.", nameof(relativePath));
            }

            return CanonicalPackagedAssetPath.Normalize(relativePath);
        }

        /// <summary>
        /// Normalizes one project-relative source path to a stable slash direction without rewriting authored casing.
        /// </summary>
        /// <param name="relativePath">Project-relative source path to normalize.</param>
        /// <returns>Project-relative path that uses forward slashes.</returns>
        string NormalizeSourceRelativePath(string relativePath) {
            if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new ArgumentException("Relative path must be provided.", nameof(relativePath));
            }

            return relativePath.Replace('\\', '/');
        }

        /// <summary>
        /// Resolves one logical packaged asset path into the final runtime path form required by the active platform contract.
        /// </summary>
        /// <param name="relativePath">Logical packaged asset path relative to the build content root.</param>
        /// <returns>Final runtime asset path consumed by the active platform.</returns>
        string ResolveRuntimeReferencePath(string relativePath) {
            string normalizedRelativePath = CanonicalPackagedAssetPath.ValidateCanonical(relativePath);
            if (PlatformDefinition == null || PlatformDefinition.RuntimeGenerationContract == null) {
                return normalizedRelativePath;
            }

            return PlatformPackagedAssetPathResolver.ResolveRuntimeReferencePath(
                PlatformId,
                PlatformDefinition.RuntimeGenerationContract,
                normalizedRelativePath);
        }

        /// <summary>
        /// Ensures one directory path ends with a trailing separator before prefix comparisons occur.
        /// </summary>
        /// <param name="path">Directory path that should end with a separator.</param>
        /// <returns>Directory path with a trailing separator.</returns>
        string EnsureTrailingDirectorySeparator(string path) {
            if (path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar)) {
                return path;
            }

            return path + Path.DirectorySeparatorChar;
        }
    }
}


