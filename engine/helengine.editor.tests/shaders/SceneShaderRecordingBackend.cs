namespace helengine.editor.tests.shaders;

/// <summary>Records platform compile requests while retaining real HLSL binding inference for packaging isolation tests.</summary>
internal sealed class SceneShaderRecordingBackend : ShaderBackendBase {
    /// <summary>Captures requests in compilation order for target and define assertions.</summary>
    public List<ShaderCompileRequest> Requests { get; } = new List<ShaderCompileRequest>();

    /// <summary>Accepts both standard shader stages for the requested packaging target.</summary>
    public SceneShaderRecordingBackend(ShaderCompileTarget target)
        : base(target, new ShaderBackendCapabilities(new ShaderModel(4, 0), new ShaderModel(4, 0), new[] { ShaderStage.Vertex, ShaderStage.Pixel }, false), "Scene shader packaging test") {
    }

    /// <summary>Returns inert bytecode because these tests validate emitted program metadata and compilation selection.</summary>
    protected override byte[] CompileBytecode(ShaderCompileRequest request, IShaderIncludeResolver includeResolver, out ShaderCompileDiagnostic[] diagnostics) {
        Requests.Add(request);
        diagnostics = Array.Empty<ShaderCompileDiagnostic>();
        return new byte[] { 1 };
    }
}
