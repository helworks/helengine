# Scene import and animation plugin Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Import a glTF/glb as a hierarchy (Blueprint + one model per mesh) and let optional engine plugins consume more of the file. The first plugin is `helengine.animation`, which turns glTF node animations into its own hierarchical clip asset played by one component. The result must run on WebGPU, and the keychain box comparison (`C:\dev\helprojs\caixinha`) is the acceptance scene.

**Architecture:** The model importer stops interpreting while it reads. It produces a neutral `ImportedSceneData`, and registered `IImportedSceneContributor`s turn it into authored files in a `<source>.generated/` folder next to the source. The core contributor handles meshes, materials and nodes. Plugins add their own. Plugin assets follow the proven `helengine.timeline` pattern:
- an editor payload serializer;
- a runtime `ContentManager` processor registered by a `GeneratedRuntimeModuleManifest`;
- a payload-owned layout byte.

A new packaged-asset cook hook lets a plugin cook its own file extension. The current single-model import stays the default and does not change. The existing simple animation in core does not change either, so PS1 and the other platforms are unaffected.

**Tech Stack:** C# (.NET 9, xUnit), AssimpNet in `helengine.editor.assimp`, csharpcodegen C++ transpile, Emscripten/WebGPU platform `C:\dev\helworks\helengine-webgpu`.

**Spec:** Decided with Helena in conversation on 2026-11-06. The decisions are recorded here, because there is no separate spec document:
1. Animation has two levels. The simple level (core `AnimationClipAsset` and `AnimationPlayerComponent`) stays as it is. The advanced level is a new optional plugin, `helengine.animation`.
2. glTF gives generic data, and each plugin lets the editor import more of it ("contributors"). Nothing the plugins do not consume disappears silently: unconsumed data is reported in the import log.
3. Import mode is set per file in the model import settings. `SingleModel` is the default and behaves exactly as today. `Scene` is new.
4. Scene mode writes real files into `<source>.generated/`: a Blueprint, one model per mesh, and plugin assets. Do not use `#` sub-asset references, because the resolver and packager do not support them. The files are regenerated on every reimport, keep stable asset ids, and are read-only by convention.
5. Plugin asset types are option "A": serializer registration, not data embedded in components.
6. Node TRS goes onto blueprint entities. Mesh vertices stay in mesh-local space.
7. The model import settings sidecar moves from v5 to v6 with a read branch for v5, so per-platform settings are kept.

## Global Constraints

- Obey `C:\dev\helworks\helengine\AGENTS.md`:
  - one class per file;
  - substantive XML comments on every member;
  - PascalCase fields, no tuples, no nullable annotations;
  - TypeScript-style braces;
  - no local helper functions (helpers go in Utils classes or related types);
  - throw instead of inventing defaults;
  - never hand-edit generated code;
  - byte-cap command output.
- Code that is transpiled (`helengine.core`, `helengine.animation.runtime`) stays inside the subset core already uses: no LINQ, no switch expressions, no static mutable registries.
- No git worktrees. Commit only the files of the task, one commit per task, ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Do not push.
- Other sessions left uncommitted TextMesh and font-paging work in `helengine` (`TextMesh*`, `FontAsset*`, `RuntimeMaterial*`, `ShaderRuntimeMaterial*`). Never stage those files.
- Builds go to `C:\dev\helworks\builds\caixinha\webgpu` (and its `cache`). Overwrite them each time and keep no history. Temporary files go under `C:\temp\<task>` and are deleted at the end.
- Run tests with the pinned SDK from the `helengine` root (`dotnet test <project> --filter ...`). Prefer the smallest test set that covers the task.

## Review Focus

1. Reimport after the source changes must keep the asset ids of the generated blueprint and models, otherwise scenes that reference them break. (Task 5 test `Reimport_keepsGeneratedAssetIds`.)
2. Two glTF nodes or meshes with the same name, or names with `/`, `\` or `:`, must produce distinct, valid file names and target paths. (Task 3 test `DuplicateAndUnsafeNames_areDisambiguated`.)
3. A v5 model settings sidecar must load with its per-platform settings intact and `Mode == SingleModel`. (Task 4 test `V5Sidecar_readsWithSingleModelMode`.)
4. A clip track whose `TargetPath` does not exist under the player's entity must fail with an error naming the path, not animate nothing. (Task 7 test `MissingTarget_throwsNamingPath`.)
5. Seeking outside `[0, Duration]` clamps, and seeking twice to the same time gives identical transforms (scrubbing back and forth must be stable). (Task 7 test `Seek_clampsAndIsIdempotent`.)

---

## Phase 1: Plugin asset pipeline

### Task 1: Packaged asset cook hook and plugin startup registration

The packager (`EditorWindowsBuildScenePackager.RewriteSceneAssetReference`, about line 1197) dispatches by a fixed extension list and copies unknown files raw. Plugins need to cook their own extensions.

Plugins also need one explicit startup point for registration. Today `TimelineSerialization.Register()` runs lazily, which is too late.

**Files:**
- Create: `engine/helengine.editor/managers/project/cooking/IPackagedAssetCooker.cs`
- Create: `engine/helengine.editor/managers/project/cooking/PackagedAssetCookContext.cs`
- Modify: `engine/helengine.editor/managers/asset/AssetImporterRegistry.cs` (add cooker and scene-contributor lists)
- Modify: `engine/helengine.editor/managers/project/EditorWindowsBuildScenePackager.cs` (consult the cookers before the fixed list, FileSystem branch)
- Modify: the construction sites that already receive `IReadOnlyList<IAssetImporterRegistration>` (`EditorCliBuildRunner`, `EditorPlatformBuildGraphRunner`, `EditorPlatformBuildExecutor`), so that the packager gets the frozen `AssetImporterRegistry`. Follow the existing threading and do not add a new global.
- Test: `engine/helengine.editor.tests/managers/project/PackagedAssetCookerHookTests.cs`

**Interfaces:**
- Produces:
  - `public interface IPackagedAssetCooker { string Extension { get; } SceneAssetReference Cook(SceneAssetReference reference, PackagedAssetCookContext context); }`. `Extension` includes the dot and is compared case-insensitively.
  - `public sealed class PackagedAssetCookContext` with:
    - `string ProjectAssetFullPath`;
    - `string BuildRootPath`;
    - `string TargetPlatformId`;
    - `string EnvironmentId`;
    - `void WriteAsset(string buildRelativePath, Asset asset)`;
    - `SceneAssetReference CreatePackagedReference(string buildRelativePath)`.
  - On `AssetImporterRegistry`:
    - `void RegisterPackagedAssetCooker(IPackagedAssetCooker cooker)`, which throws on a duplicate extension or when the registry is frozen;
    - `IPackagedAssetCooker FindPackagedAssetCooker(string extension)`, which returns null when none is registered.

- [ ] **Step 1: Write the failing tests**
  - `RegisteredCooker_handlesItsExtensionBeforeRawCopy`: a fake cooker for `.hfake` receives the reference, and the packaged reference it returns is the one the scene keeps.
  - `DuplicateExtension_throws`: registering a second cooker for `.HFAKE` throws `InvalidOperationException`.
  - `UnknownExtension_keepsRawCopy`: with no cooker, today's behavior is unchanged.
- [ ] **Step 2: Run the tests and confirm they fail** with `dotnet test engine/helengine.editor.tests --filter FullyQualifiedName~PackagedAssetCookerHookTests`. Expected: compile failure, because the types are missing.
- [ ] **Step 3: Implement.** Thread the registry to the packager. In the FileSystem branch, call `FindPackagedAssetCooker(fullExtension)` before `IsModelExtension`.
- [ ] **Step 4: Run the tests and confirm they pass.** Also run the existing packager tests: `--filter FullyQualifiedName~ScenePackager`.
- [ ] **Step 5: Commit** with message `feat(editor): plugin cook hook for packaged assets`.

### Task 2: Optional runtime assemblies on WebGPU

Plugins ship as a separate transpiled project, the same shape as `helengine.timeline.runtime`. The webgpu `platform-plugin.json` has no `generatedCoreProjectPaths`, and `ResolveGeneratedRuntimeModuleManifestAssemblies` (`EditorGeneratedCoreRegenerationService.cs` about line 1108) only discovers assemblies that are already loaded in the editor.

**Files:**
- Modify: `engine/helengine.editor/managers/project/EditorGeneratedCoreRegenerationService.cs`. Load the manifest assemblies of every project in `GeneratedCoreProjectPaths` explicitly, by assembly name next to the editor, so that discovery does not depend on what happens to be loaded.
- Modify: `C:\dev\helworks\helengine-webgpu\platform-plugin.json`. Add `generatedCoreProjectPaths` with `helengine.timeline.runtime`, which proves the path with an existing module. Task 7 adds `helengine.animation.runtime` later.
- Test: `engine/helengine.editor.tests/managers/project/GeneratedRuntimeModuleDiscoveryTests.cs`

**Interfaces:**
- Produces: none new. Uses the existing `GeneratedRuntimeModuleManifestAttribute` and `RegisterGeneratedRuntimeModules(Core*)`.

- [ ] **Step 1: Write the failing test** `ManifestFromConfiguredProject_isDiscoveredWithoutPriorLoad`. Given `GeneratedCoreProjectPaths = [timeline.runtime csproj]` and a used type `TimelinePlayerComponent`, the resolved manifests contain `"timeline-runtime-module"`.
- [ ] **Step 2: Run it and confirm it fails.**
- [ ] **Step 3: Implement**, then run the test to make sure it passes.
- [ ] **Step 4: Build check.**
  1. Build caixinha (official command in `helengine-webgpu/README.md`, with output and cache paths from Global Constraints). The webgpu build must still succeed, and an empty `RegisterGeneratedRuntimeModules` stays empty because no timeline component is used.
- [ ] **Step 5: Commit** both repos. Message for `helengine`: `feat(editor): discover runtime modules of configured generated-core projects`. Message for `helengine-webgpu`: `feat(webgpu): transpile optional runtime module projects`.

---

## Phase 2: glTF scene import

### Task 3: Neutral scene data and the Assimp reader

**Files:**
- Create in `engine/helengine.editor/content/scene/`:
  - `ImportedSceneData.cs`
  - `ImportedSceneNode.cs`
  - `ImportedSceneMesh.cs`
  - `ImportedSceneMaterial.cs`
  - `ImportedSceneAnimation.cs`
  - `ImportedSceneAnimationChannel.cs`
  - `ImportedSceneVectorKey.cs`
  - `ImportedSceneRotationKey.cs`
  - `ISceneSourceImporter.cs`
  - `ImportedSceneNameUtils.cs`
- Create: `engine/helengine.editor.fbximporter/AssimpSceneDataReader.cs`
- Modify: `engine/helengine.editor.fbximporter/HelengineAssimpImporter.cs`. It implements `ISceneSourceImporter` too. For scene reads, add `CalcTangentSpace`, which Task 9 will use. Do not add it to the existing single-model path.
- Test:
  - `engine/helengine.editor.tests/content/scene/AssimpSceneDataReaderTests.cs`
  - fixture `engine/helengine.editor.tests/fixtures/scene/hinged_box.gltf` (hand-written glTF: a root, two children (one nested), one shared mesh, one animation that rotates the nested child, and two nodes both named `Flap`)

**Interfaces:**
- Produces:
  - `ImportedSceneData`:
    - `ImportedSceneNode RootNode`
    - `ImportedSceneMesh[] Meshes`
    - `ImportedSceneMaterial[] Materials`
    - `ImportedSceneAnimation[] Animations`
    - `string SourceFileName`
  - `ImportedSceneNode`:
    - `string Name`, which is unique within the scene after disambiguation
    - `string Path`, slash-joined unique names from the child of the root down, for example `Base/Lid/Flap`
    - `float3 LocalPosition`, `float4 LocalRotation` (xyzw), `float3 LocalScale`
    - `int[] MeshIndices`
    - `ImportedSceneNode[] Children`
  - `ImportedSceneMesh`:
    - `string Name`
    - `float3[] Positions`, `float3[] Normals`, `float2[] TexCoords`, `float4[] Tangents` (empty when absent)
    - `uint[] Indices`
    - `int MaterialIndex`
  - `ImportedSceneMaterial`:
    - `string Name`
    - `float4 BaseColor`, `float Roughness`, `float Metallic`
    - `string BaseColorTexturePath`, `string NormalTexturePath`, `string RoughnessTexturePath` (empty when absent)
  - `ImportedSceneAnimation`:
    - `string Name`
    - `double DurationSeconds`
    - `ImportedSceneAnimationChannel[] Channels`
  - `ImportedSceneAnimationChannel`:
    - `string NodePath`
    - `ImportedSceneVectorKey[] PositionKeys`
    - `ImportedSceneRotationKey[] RotationKeys`
    - `ImportedSceneVectorKey[] ScaleKeys`
    - Keys are in seconds. Convert from ticks with `TicksPerSecond`; use 25 when Assimp reports 0, which is the Assimp convention.
  - `ISceneSourceImporter { ImportedSceneData ImportScene(Stream stream); }`
  - `ImportedSceneNameUtils.MakeSafeName(string)` replaces `/`, `\`, `:` and the other invalid file-name characters with `_`. An empty name becomes `Node`.
  - `ImportedSceneNameUtils.Disambiguate(string, HashSet<string>)` appends `_2`, `_3` and so on to repeated names, in order.

- [ ] **Step 1: Write the failing tests:**
  - `HierarchyAndLocalTransforms_arePreserved`: child local TRS equals the glTF values, and positions are not baked.
  - `SharedMesh_isReadOnce`
  - `AnimationChannels_targetNodePathsInSeconds`
  - `DuplicateAndUnsafeNames_areDisambiguated`: the two `Flap` nodes become `Flap` and `Flap_2`, and the paths stay unique.
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement `AssimpSceneDataReader.Read(Scene scene, string sourceFileName)`.** Use the Assimp node tree directly. Decompose `node.Transform` into TRS; Assimp matrices are row-major and transposed relative to `float4x4`, so check against the fixture.
- [ ] **Step 4: Run the tests and confirm they pass.**
- [ ] **Step 5: Commit** with message `feat(editor): neutral glTF scene data read through Assimp`.

### Task 4: Import mode in the model settings (sidecar v6)

**Files:**
- Create: `engine/helengine.editor/managers/asset/ModelImportMode.cs`, an enum `SingleModel = 0, Scene = 1`.
- Modify: `engine/helengine.editor/managers/asset/ModelAssetImportSettings.cs`, adding `ModelImportMode Mode { get; set; }` with default `SingleModel`.
- Modify: `engine/helengine.editor/serialization/ModelAssetImportSettingsBinarySerializer.cs`:
  - `CurrentVersion = 6`;
  - write `Mode` as one byte after `ImporterId`;
  - read version 5 without the byte, giving `SingleModel`;
  - any other version still throws as today.
- Test: extend the existing serializer tests (find them with `grep -rl ModelAssetImportSettingsBinarySerializer engine/helengine.editor.tests`).

- [ ] **Step 1: Write the failing tests:**
  - `RoundTrip_preservesSceneMode`
  - `V5Sidecar_readsWithSingleModelMode`: build v5 bytes with the current writer logic inline in the test, then check that per-platform entries survive.
  - `UnknownMode_throws`
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.** The v5 read branch must live in the existing versioned header handling, because `VersionedBinaryPayload` currently enforces exact equality. Add an accepted-versions overload rather than a special case.
- [ ] **Step 4: Run the tests and confirm they pass.**
- [ ] **Step 5: Commit** with message `feat(editor): per-file model import mode (settings v6)`.

### Task 5: Scene contributors and the core contributor

**Files:**
- Create in `engine/helengine.editor/content/scene/`:
  - `IImportedSceneContributor.cs`
  - `ImportedSceneOutput.cs`
  - `ImportedSceneGeneratedFile.cs`
  - `CoreImportedSceneContributor.cs`
- Modify:
  - `engine/helengine.editor/managers/asset/AssetImporterRegistry.cs`: `RegisterSceneContributor` and `GetSceneContributors()`, ordered by registration with the core contributor always first.
  - `engine/helengine.editor/managers/asset/AssetImportManager.cs`: in `ImportModel`, when `settings.Mode == Scene`, read with `ISceneSourceImporter`, run the contributors, write the outputs and report unconsumed data.
- Test: `engine/helengine.editor.tests/content/scene/SceneModeImportTests.cs` (uses the Task 3 fixture)

**Interfaces:**
- Consumes: Task 3 types, Task 4 `ModelImportMode`, and the existing `GeneratedSceneComponentAuthoringService.CreateMeshPayload(model, material)`.
- Produces:
  - `public interface IImportedSceneContributor { string ContributorId { get; } void Contribute(ImportedSceneData scene, ImportedSceneOutput output); }`
  - `ImportedSceneOutput` has:
    - `string GeneratedFolderRelativePath`: `<source relative path>.generated`
    - `SceneEntityAsset GetNodeEntity(string nodePath)`: entities are created by the core contributor before any plugin runs. The root has path `""`.
    - `void AddGeneratedFile(string relativePathInFolder, Asset asset)`
    - `SceneAssetReference ReferenceGeneratedFile(string relativePathInFolder, AssetEntryKind kind)`
    - `void MarkAnimationConsumed(int animationIndex)`, `void MarkMaterialConsumed(int materialIndex)`, `void MarkMeshConsumed(int meshIndex)`
    - `IReadOnlyList<string> DescribeUnconsumed()`, which returns lines such as `"2 animations not imported: no animation plugin in the project"`
  - The core contributor writes:
    - `mesh/<SafeMeshName>.hasset`: a `ModelAsset` in mesh-local space, id `<processedAssetId>#mesh/<name>`;
    - the existing `.helmat` materials (same code path as today);
    - `<SourceName>.hblueprint`: a `BlueprintAsset` whose entities mirror the node tree with local TRS, a `MeshComponent` per mesh index, and `AssetReferences` for every model and material.
  - Generated asset ids are deterministic. They are derived from the processed asset id plus the relative path inside the folder, so a reimport keeps them.
  - Stale files in `.generated` that the new import did not produce are deleted. Files outside the folder are never touched.

- [ ] **Step 1: Write the failing tests:**
  - `SceneMode_writesBlueprintAndOneModelPerMesh`
  - `Blueprint_entitiesCarryLocalTransforms`
  - `Reimport_keepsGeneratedAssetIds`
  - `RemovedMesh_deletesStaleGeneratedFile`
  - `SingleModelMode_isUnchanged`: the bytes match today's output for the fixture.
  - `UnconsumedAnimations_areReported`
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.** Write through the existing `EditorProjectWriteLock` and the `AssetSerializer` paths that `ImportModel` already uses.
- [ ] **Step 4: Run the tests and confirm they pass.** Also run the existing model import tests: `--filter FullyQualifiedName~ModelImport`.
- [ ] **Step 5: Commit** with message `feat(editor): glTF scene import mode with plugin contributors`.

### Task 6: Package a scene that instantiates the generated blueprint

**Files:**
- Test: `engine/helengine.editor.tests/managers/project/GeneratedBlueprintPackagingTests.cs`
- Modify: only what the test proves is missing. The likely spot is the packager's FileSystem branch, which must treat `.generated/mesh/*.hasset` as native serialized models and not re-import them. Check `IsModelExtension` and `TryLoadSerializedProjectAsset`.

- [ ] **Step 1: Write the failing test** `SceneWithGeneratedBlueprintInstance_packagesHierarchyAndModels`. Import the fixture in scene mode, then author a scene containing a `BlueprintInstanceComponent` pointing at the generated blueprint and package it for `webgpu`. Expected:
  - the packaged scene contains the expanded entity tree with the fixture's local TRS;
  - every mesh reference resolves to a packaged model file.
- [ ] **Step 2: Run it and fix the gap**, then run it again and confirm it passes.
- [ ] **Step 3: Commit** with message `fix(editor): package generated scene-import blueprints`.

---

## Phase 3: `helengine.animation` plugin

### Task 7: Runtime: hierarchical clip, reader, player, registration

**Files:**
- Create: `engine/helengine.animation.runtime/helengine.animation.runtime.csproj`. Copy the shape of `helengine.timeline.runtime.csproj`: references `nativeownership`, `core` and `curves`, with the same transpile-subset comment.
- Create in `engine/helengine.animation.runtime/`:
  - `AssemblyInfo.cs`
  - `HierarchyAnimationClipAsset.cs`
  - `HierarchyAnimationTrack.cs`
  - `HierarchyAnimationClipReader.cs`
  - `HierarchyAnimationEvaluator.cs`
  - `HierarchyAnimationPlayerComponent.cs`
  - `AnimationRuntimeRegistration.cs`
- Modify:
  - `engine/helengine.core/assets/EditorAssetBinaryValueKind.cs`: add `HierarchyAnimationClipAsset = 16`. Do not change `CurrentVersion`.
  - `C:\dev\helworks\helengine-webgpu\platform-plugin.json`: add the project to `generatedCoreProjectPaths`.
  - The solution file.
- Test:
  - `engine/helengine.animation.runtime.tests/` (new xUnit project, same shape as `helengine.timeline.runtime.tests`)
  - `HierarchyAnimationPlayerTests.cs`
  - `HierarchyAnimationClipReaderTests.cs`

**Interfaces:**
- Consumes: `Asset`, `EngineBinaryReader`, `ContentManager.RegisterProcessor`, `BinaryContentProcessor<T>`, `GeneratedRuntimeModuleManifestAttribute` and `RuntimeFeatureRequirementAttribute` (all existing).
- Produces:
  - `HierarchyAnimationClipAsset : Asset, IDisposable`:
    - `const string FileExtension = ".hanimclip"`
    - `const byte LayoutVersion = 1`
    - `double Duration`
    - `HierarchyAnimationTrack[] Tracks`
  - `HierarchyAnimationTrack`:
    - `string TargetPath`
    - `double[] PositionTimes`, `float3[] PositionValues`
    - `double[] RotationTimes`, `float4[] RotationValues`
    - `double[] ScaleTimes`, `float3[] ScaleValues`
    - `AnimationInterpolationMode Interpolation` (existing enum; linear for position and scale, spherical-linear for rotation)
  - `HierarchyAnimationClipReader`:
    - `[NativeOwnedReturn] static HierarchyAnimationClipAsset Deserialize(Stream stream)` validates the HELE header (`PackagedAssetBinarySerializer.FormatId`, `RecordKind`, value kind 16), then the layout byte, then reads.
    - `static void Write(EngineBinaryWriter writer, HierarchyAnimationClipAsset clip)` writes the payload only (layout byte and tracks). The editor serializer in Task 8 calls it.
  - `HierarchyAnimationEvaluator.Apply(HierarchyAnimationClipAsset clip, Entity[] targets, double time)` with `targets` aligned to `clip.Tracks`. It sets local position, orientation and scale.
  - `[RuntimeFeatureRequirement("animation.hierarchy", "Plays hierarchical animation clips imported from glTF.")] public sealed class HierarchyAnimationPlayerComponent : UpdateComponent`:
    - `string ClipPath { get; set; }`: the packaged relative path, loaded through the `ContentManager` processor id `AnimationRuntimeRegistration.ClipProcessorId = "runtime.hierarchy-animation-clip"`.
    - `bool Playing { get; set; }`, `bool Loop { get; set; }`, `double Speed { get; set; } = 1`.
    - `double Time { get; }`.
    - `void Seek(double seconds)`: clamps to `[0, Duration]`, applies immediately and does not advance.
    - `Update()` advances by `core.DeltaTime` only while `Playing`.
    - The targets are resolved once in `ComponentInitialized`, by walking `TargetPath` segments through child entity names from the player's entity. A missing segment throws `InvalidOperationException` with the full path.
  - `AnimationRuntimeRegistration.Register(Core core)` registers the processor for `.hanimclip`.
  - `[assembly: GeneratedRuntimeModuleManifest("animation-runtime-module", typeof(AnimationRuntimeRegistration), nameof(AnimationRuntimeRegistration.Register), typeof(HierarchyAnimationPlayerComponent))]`

- [ ] **Step 1: Write the failing tests:**
  - `Seek_appliesInterpolatedTrsToNamedDescendants`: two-level hierarchy; position halfway between keys, rotation slerped.
  - `Seek_clampsAndIsIdempotent`: `Seek(-1)` equals `Seek(0)`, `Seek(99)` equals `Seek(Duration)`, and `Seek(t)` twice gives identical transforms.
  - `MissingTarget_throwsNamingPath`
  - `Update_advancesOnlyWhilePlaying_andLoops`
  - `Reader_roundTripsThroughWrite`
  - `Reader_rejectsUnknownLayoutVersion`
- [ ] **Step 2: Run them and confirm they fail** with `dotnet test engine/helengine.animation.runtime.tests`.
- [ ] **Step 3: Implement** within the transpile subset. Keyframe search uses binary search over the times arrays. Use the existing quaternion slerp on `float4` (find it in core math). If it is missing, add it to `float4`; do not write a local helper.
- [ ] **Step 4: Run the tests and confirm they pass.**
- [ ] **Step 5: Commit** both repos. Message for `helengine`: `feat(animation): hierarchical clip runtime plugin`. Message for `helengine-webgpu`: `feat(webgpu): transpile helengine.animation.runtime`.

### Task 8: Editor: serializer, cooker and glTF contributor

**Files:**
- Create: `engine/helengine.animation/helengine.animation.csproj`. It is editor-side, references `helengine.editor` and `helengine.animation.runtime`, and is not transpiled.
- Create in `engine/helengine.animation/`:
  - `HierarchyAnimationClipPayloadSerializer.cs`: the `IEditorAssetPayloadSerializer` for kind 16, delegating to `HierarchyAnimationClipReader.Write` and `Read`.
  - `HierarchyAnimationClipCooker.cs`: the `IPackagedAssetCooker` for `.hanimclip`. It copies the clip into the build root and returns the packaged reference.
  - `GltfAnimationSceneContributor.cs`
  - `AnimationEditorRegistration.cs`: the `IAssetImporterRegistration` that registers the serializer into `EditorAssetPayloadSerializerRegistry`, the cooker and the contributor.
- Modify:
  - `engine/helengine.editor/managers/asset/EditorAssetPathClassifier.cs`: map `.hanimclip` to the right `AssetEntryKind`. Use `File` if no better kind exists; check how `.hanim` is classified.
  - The places that build the registration list (`EditorSession.RegisterAssetImporters`, `EditorCliBuildRunner`'s caller, the authoring session factory) must include `AnimationEditorRegistration`. Follow how `helengine.editor.assimp`'s registration is supplied, and do not hard-code it inside the editor.
- Test: `engine/helengine.animation.tests/GltfAnimationSceneContributorTests.cs`, a new project that uses the Task 3 fixture.

**Interfaces:**
- Consumes: Task 1 (`IPackagedAssetCooker`, `RegisterPackagedAssetCooker`), Task 5 (`IImportedSceneContributor`, `ImportedSceneOutput`) and Task 7 (the clip, its reader and writer, and the player).
- Produces, for each `ImportedSceneAnimation`:
  - a clip `anim/<SafeAnimationName>.hanimclip` whose tracks have `TargetPath = channel.NodePath`, with times in seconds;
  - `MarkAnimationConsumed(i)`;
  - for the first animation, a `HierarchyAnimationPlayerComponent` on the blueprint root entity with `ClipPath` referencing the generated clip, `Playing = false` and `Loop = false`.

- [ ] **Step 1: Write the failing tests:**
  - `Animations_becomeClipsWithNodePathTargets`
  - `RootEntity_getsPausedPlayerForFirstAnimation`
  - `WithoutPlugin_animationsAreReportedUnconsumed`: a counter-test with only the core contributor.
  - `Cooker_packagesClipForWebgpu`
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the tests and confirm they pass.** Also run `helengine.animation.runtime.tests` and the Task 5 tests.
- [ ] **Step 5: Commit** with message `feat(animation): glTF animation import and cook`.

---

## Phase 4: Keychain box on WebGPU

### Task 9: The caixinha project with the four versions

The project is not in git. Validate it in the browser and do not commit it.

**Files (all under `C:\dev\helprojs\caixinha`):**
- `assets/models/caixinha.glb`: copy of `C:\dev\beatriz\padaria\caixinha3d\caixinha.glb`, with the import settings in `Scene` mode.
- `assets/textures/versao_1..4.jpg`: copies of `C:\dev\beatriz\padaria\caixinha3d\texturas\versao_N.jpg`.
- `assets/materials/versao_N.helmat`: standard material, using roughness only.
- `assets/codebase/Caixinha/ComparisonController.cs`, which replaces `HostEchoComponent`. It subscribes to `HostMessages`:
  - `"tempo"`: seconds, calls `Seek` on the four players;
  - `"virar"`: `"0"` or `"1"`, flips the boxes like the three.js page does;
  - `"focar"`: index, or `-1` for all; moves the camera.
  - After handling messages, it sends `"estado"` with the current time.
- `tools/scene-writer/CaixinhaSceneGenerator.cs`:
  - four `BlueprintInstanceComponent` entities spaced 13 units apart on X, each with its own art material on the `Art` slot;
  - a camera with normalized viewport `(0,0,1,1)`;
  - a directional light with shadows and a floor.
- `C:\dev\helworks\helengine-webgpu\web\index.html` is the shared template, so do not change it. The slider, the step labels and the buttons go in a page in the project output instead: build the project, then write `C:\dev\helworks\builds\caixinha\webgpu\caixinha.html`. That page reuses the build's scripts and adds the UI, which uses `helengineHost.post`. Generate it from `C:\dev\helprojs\caixinha\tools\page\caixinha.template.html` with a small script, as part of the project build script `tools\build.ps1`.

- [ ] **Step 1: Import the glb in scene mode.** Check that `.generated/` holds the blueprint, the meshes and `anim/*.hanimclip`, and that the import log reports nothing unconsumed except materials the core contributor did not map.
- [ ] **Step 2: Generate the scene and build** (official command, output to `C:\dev\helworks\builds\caixinha\webgpu`).
- [ ] **Step 3: Validate in Chrome on port 8201:**
  - the four boxes render;
  - posting `tempo` at 0, at the end (Duration) and at 3 intermediate step times matches the three.js page poses at the same times (compare screenshots side by side);
  - the engine runs at 60 fps;
  - there are no console errors.
- [ ] **Step 4: Report to Helena with screenshots.** Note what is still missing compared with the three.js version (normal map, tone mapping, GTAO), which are the next plans.

---

## Phase 5: Gaps found during acceptance (added 2026-11-06, approved by Helena)

Task 9 stopped on two engine gaps. Both are needed by any real project, so they are fixed here. Task 9 then resumes with the four-glb approach. Per-instance material overrides on blueprints are a separate future plan.

### Task 10: Game code modules can reference optional engine plugins

Project code modules are compiled against a hard-coded list of engine assemblies (`EditorPlatformCodeCookService`, about line 338). Dependency ids starting with `helengine.` are skipped. A project script therefore cannot use `HierarchyAnimationPlayerComponent`, failing with CS0246 / CS0234.

**Files:**
- Modify: the code-module manifest model (find the `code.module.json` reader). Add `string[] EngineModules`, an optional JSON array `"engineModules"` whose entries are engine plugin project names, for example `"helengine.animation.runtime"`.
- Modify: `engine/helengine.editor/managers/project/EditorPlatformCodeCookService.cs`, plus whatever builds the module compile references and the generated module csproj. When a module declares `engineModules`, add each plugin assembly as a compile reference and include the plugin in the module's codegen and transpile dependency graph. A declared plugin must also be listed in the target platform's `GeneratedCoreProjectPaths`; otherwise throw `InvalidOperationException` naming the module, the plugin and the platform.
- Test: `engine/helengine.editor.tests/managers/project/CodeModuleEngineModuleReferenceTests.cs`

- [ ] **Step 1: Write the failing tests:**
  - `ModuleDeclaringEngineModule_compilesAgainstPluginTypes`: a module whose script uses `HierarchyAnimationPlayerComponent.Seek` compiles for webgpu.
  - `UndeclaredEngineModule_failsToCompile`: unchanged behaviour.
  - `EngineModuleNotTranspiledByPlatform_throwsNamingIt`: a platform without the plugin in `GeneratedCoreProjectPaths`.
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the tests and confirm they pass.** Also run `EditorPlatformCodeCookService`'s existing tests.
- [ ] **Step 5: Commit** with message `feat(editor): code modules may reference optional engine plugins`.

### Task 11: Scene import brings glTF textures

In scene mode the generated material gets `texture-id = "*0"`, Assimp's raw path for an image embedded in a glb. Nothing extracts or imports it.

**Files:**
- Modify:
  - `engine/helengine.editor/content/scene/ImportedSceneData.cs`: add `ImportedSceneTexture[] Textures`.
  - `ImportedSceneMaterial`: texture fields refer to a texture index or an external relative path.
  - Create `ImportedSceneTexture.cs` with `string Name`, `string FormatHint` (`"png"`/`"jpg"`), `byte[] EncodedBytes` (embedded) and `string ExternalRelativePath` (external, resolved against the source folder).
- Modify:
  - `engine/helengine.editor.fbximporter/AssimpSceneDataReader.cs`: read `scene.Textures`, mapping `*N` to an embedded index; keep relative external paths.
  - `engine/helengine.editor/content/scene/CoreImportedSceneContributor.cs`: write each used texture as `textures/<SafeName>.<ext>` in the generated folder (embedded bytes as-is, external files copied), and import it through the existing texture import path. Generated materials reference that texture for base colour. Normal and roughness are kept in the data for the normal-map plan, but are not wired into the material yet.
- Test: extend `SceneModeImportTests` with a fixture glb or glTF that embeds a small PNG (`fixtures/scene/textured_quad.glb`, written by the test or committed small) and one with an external PNG.

- [ ] **Step 1: Write the failing tests:**
  - `EmbeddedTexture_isExtractedImportedAndBound`
  - `ExternalTexture_isCopiedAndBound`
  - `Reimport_keepsTextureIds`
- [ ] **Step 2: Run them and confirm they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the tests and confirm they pass.** Also run the ModelImport, SceneModeImportTests and AssimpScene filters.
- [ ] **Step 5: Commit** with message `feat(editor): scene import extracts and binds glTF textures`.

---

## Follow-up plans (not in this plan)

- **Normal maps:** tangents in `ModelAsset`, `NormalTexture` in `ForwardStandardShader`, the WebGPU cooker and binding.
- **WebGPU post-processing:** an HDR target, Neutral tone mapping, and the GTAO port from `helengine-windows/src/platform/windows/win32/win32_camera_gtao_shader.hpp`.
- **csharpcodegen:** reading an event into a delegate local (`Action<…> h = SomeEvent;`).
- **Optional:** a "bake to simple" cooker so platforms without `animation.hierarchy` (PS1) can play glTF TRS animation as per-entity core clips.
