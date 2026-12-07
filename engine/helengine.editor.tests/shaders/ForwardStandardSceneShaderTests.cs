using helengine.vulkan;

namespace helengine.editor.tests.shaders;

/// <summary>Locks the Vulkan scene ABI and its isolation from legacy shader programs.</summary>
public sealed class ForwardStandardSceneShaderTests {
    /// <summary>Compiles the real Vulkan asset and verifies independent scene program metadata and authored variant names.</summary>
    [Fact]
    public void VulkanAsset_PublishesSceneProgramsWithoutReplacingLegacyPrograms() {
        ShaderBackendRegistry registry = new ShaderBackendRegistry();
        registry.Register(new VulkanShaderBackend());
        using EditorBuiltInShaderAssetLibrary library = new EditorBuiltInShaderAssetLibrary(registry);
        ShaderAsset asset = library.Load(ShaderCompileTarget.Vulkan, "ForwardStandardShader.hlsl");
        Assert.Equal(4, asset.Programs.Length);
        Assert.Equal(16, asset.Binaries.Length);
        foreach (ShaderStage stage in new[] { ShaderStage.Vertex, ShaderStage.Pixel }) {
            string suffix = stage == ShaderStage.Vertex ? ".vs" : ".ps";
            using ShaderProgramDefinition legacy = Assert.Single(asset.Programs, program => program.Name == "ForwardStandardShader" + suffix).ToDefinition();
            using ShaderProgramDefinition scene = Assert.Single(asset.Programs, program => program.Name == "ForwardStandardShader.scene" + suffix).ToDefinition();
            Assert.Equal(legacy.EntryPoint, scene.EntryPoint);
            AssertLegacyBindings(legacy.Bindings);
            AssertSceneBindings(scene.Bindings);
            Assert.Equal(new[] { "ForwardStandard", "ForwardStandardShadowed", "default" }, asset.Binaries.Where(binary => binary.ProgramName == scene.Name).Select(binary => binary.Variant).OrderBy(name => name, StringComparer.Ordinal));
            Assert.Equal(new[] { "ForwardStandard", "ForwardStandardShadowed", "Mesh", "ShadowDepth", "default" }, asset.Binaries.Where(binary => binary.ProgramName == legacy.Name).Select(binary => binary.Variant).OrderBy(name => name, StringComparer.Ordinal));
            foreach (ShaderBinding binding in legacy.Bindings.Where(binding => binding.Name != "TransformBuffer")) {
                ShaderBinding sceneBinding = Assert.Single(scene.Bindings, candidate => candidate.Name == binding.Name);
                Assert.Equal(binding.Slot, sceneBinding.Slot);
                Assert.Equal(binding.Set, sceneBinding.Set);
                Assert.Equal(binding.Size, sceneBinding.Size);
                Assert.Equal(binding.Type, sceneBinding.Type);
            }
        }
        Assert.All(asset.Binaries, binary => Assert.NotEmpty(binary.Bytecode));
    }

    /// <summary>Exercises the real library for every non-Vulkan target with a recording compiler to verify packaging isolation.</summary>
    [Fact]
    public void NonVulkanAssets_DoNotRequestOrPublishScenePrograms() {
        foreach (ShaderCompileTarget target in Enum.GetValues<ShaderCompileTarget>().Where(target => target != ShaderCompileTarget.Vulkan)) {
            ShaderBackendRegistry registry = new ShaderBackendRegistry();
            SceneShaderRecordingBackend backend = new SceneShaderRecordingBackend(target);
            registry.Register(backend);
            using EditorBuiltInShaderAssetLibrary library = new EditorBuiltInShaderAssetLibrary(registry);
            ShaderAsset asset = library.Load(target, "ForwardStandardShader.hlsl");
            Assert.Equal(2, asset.Programs.Length);
            Assert.Equal(10, asset.Binaries.Length);
            Assert.Equal(10, backend.Requests.Count);
            Assert.All(backend.Requests, request => {
                Assert.DoesNotContain(".scene.", request.ProgramName);
                Assert.DoesNotContain(request.Defines, define => define.Name == "HELENGINE_VULKAN_SEPARATED_SCENE");
            });
            foreach (ShaderProgramAsset program in asset.Programs) {
                using ShaderProgramDefinition definition = program.ToDefinition();
                AssertLegacyBindings(definition.Bindings);
            }
        }
    }

    /// <summary>Checks the source ABI without requiring native compilers for other targets.</summary>
    [Fact]
    public void SourceBindings_KeepLegacyLayoutUnlessSceneDefineIsEnabled() {
        string source = File.ReadAllText(Path.Combine(GeneratedHelengineSourceRoot.Path, "engine", "helengine.editor", "shaders", "builtin", "ForwardStandardShader.hlsl"));
        foreach (ShaderCompileTarget target in Enum.GetValues<ShaderCompileTarget>()) {
            ShaderDefine[] defines = ShaderPlatformDefines.BuildDefines(target, new ShaderModel(4, 0), Array.Empty<ShaderDefine>());
            AssertLegacyBindings(HlslShaderBindingParser.ParseBindings(source, ShaderBindingPolicies.Default, defines));
        }
        AssertSceneBindings(HlslShaderBindingParser.ParseBindings(source, ShaderBindingPolicies.Default, new[] { new ShaderDefine("HELENGINE_VULKAN_SEPARATED_SCENE", "1") }));
    }

    /// <summary>Checks legacy transforms retain camera and texture-presence flags at their original offsets.</summary>
    static void AssertLegacyBindings(ShaderBinding[] bindings) {
        ShaderBinding transform = Assert.Single(bindings, binding => binding.Name == "TransformBuffer");
        Assert.Equal(224, transform.Size);
        Assert.Equal(new[] { 0, 64, 128, 192, 208 }, transform.Members.Select(member => member.Offset));
        Assert.DoesNotContain(bindings, binding => binding.Name == "SceneFrameBuffer" || binding.Name == "SceneMaterialFlagsBuffer");
    }

    /// <summary>Checks every byte and slot of the three independently updated scene buffers.</summary>
    static void AssertSceneBindings(ShaderBinding[] bindings) {
        ShaderBinding transform = Assert.Single(bindings, binding => binding.Name == "TransformBuffer");
        Assert.Equal(0, transform.Slot);
        Assert.Equal(0, transform.Set);
        Assert.Equal(192, transform.Size);
        Assert.Equal(new[] { "world", "worldViewProj", "normalMatrix" }, transform.Members.Select(member => member.Name));
        Assert.Equal(new[] { 0, 64, 128 }, transform.Members.Select(member => member.Offset));
        Assert.All(transform.Members, member => Assert.Equal(64, member.Size));
        AssertSingleVectorBuffer(bindings, "SceneFrameBuffer", "cameraPosition", 8);
        AssertSingleVectorBuffer(bindings, "SceneMaterialFlagsBuffer", "materialFlags", 9);
    }

    /// <summary>Checks a scene vector occupies one complete sixteen-byte constant buffer.</summary>
    static void AssertSingleVectorBuffer(ShaderBinding[] bindings, string bufferName, string memberName, int slot) {
        ShaderBinding binding = Assert.Single(bindings, candidate => candidate.Name == bufferName);
        Assert.Equal(ShaderResourceType.ConstantBuffer, binding.Type);
        Assert.Equal(slot, binding.Slot);
        Assert.Equal(0, binding.Set);
        Assert.Equal(16, binding.Size);
        ShaderConstantMember member = Assert.Single(binding.Members);
        Assert.Equal(memberName, member.Name);
        Assert.Equal(0, member.Offset);
        Assert.Equal(16, member.Size);
    }
}
