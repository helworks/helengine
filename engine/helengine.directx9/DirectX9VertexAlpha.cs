using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Opt-in SM3 variant reading one more float in the detail stream. Uses the same light and RGB calculation.</summary>
sealed class DirectX9VertexAlpha : IDisposable {
    /// <summary>Perspective-correct interpolation of the auxiliary pair and unassociated opacity.</summary>
    const string Source = DirectX9DetailPipeline.Source + "\n" + """
        struct AlphaOut { float4 position:POSITION; float3 normal:TEXCOORD0; float2 uv:TEXCOORD1; float3 extra:TEXCOORD2; };
        AlphaOut AlphaVS(float3 p:POSITION, float3 n:NORMAL, float2 uv:TEXCOORD0, float3 extra:TEXCOORD1) {
            Out original = VS(p,n,uv);
            AlphaOut result;
            result.position = original.position;
            result.normal = original.normal;
            result.uv = original.uv;
            result.extra = extra;
            return result;
        }
        float4 AlphaPS(float3 normal:TEXCOORD0, float2 uv:TEXCOORD1, float3 extra:TEXCOORD2):COLOR0 {
            if (extra.z <= 0) discard;
            float4 color = ProductPS(normal,uv,extra.xy);
            color.a *= extra.z;
            return color;
        }
        """;
    /// <summary>Declares XYZ normal and UV0 in stream 0, then UV1 with scalar opacity in stream 1.</summary>
    internal readonly VertexDeclaration Declaration;
    /// <summary>Passes the extra scalar to the rasterizer.</summary>
    internal readonly VertexShader Vertex;
    /// <summary>Uses the unmodified product RGB and straight opacity.</summary>
    internal readonly PixelShader Pixel;

    /// <summary>Compiles a dedicated entry without changing any shader of the ordinary detail pipeline.</summary>
    internal static ShaderBytecode Compile(string entry, string profile) {
        using var result = SharpDX.D3DCompiler.ShaderBytecode.Compile(Source,entry,profile);
        return new ShaderBytecode(result.Bytecode.Data);
    }

    /// <summary>Creates the declaration and both shaders as one optional resource.</summary>
    internal DirectX9VertexAlpha(Device device) {
        using var vs = Compile("AlphaVS","vs_3_0");
        using var ps = Compile("AlphaPS","ps_3_0");
        try {
            Declaration = new VertexDeclaration(device, [
                new VertexElement(0,0,DeclarationType.Float3,DeclarationMethod.Default,DeclarationUsage.Position,0),
                new VertexElement(0,12,DeclarationType.Float3,DeclarationMethod.Default,DeclarationUsage.Normal,0),
                new VertexElement(0,24,DeclarationType.Float2,DeclarationMethod.Default,DeclarationUsage.TextureCoordinate,0),
                new VertexElement(1,0,DeclarationType.Float3,DeclarationMethod.Default,DeclarationUsage.TextureCoordinate,1),
                VertexElement.VertexDeclarationEnd
            ]);
            Vertex = new VertexShader(device,vs);
            Pixel = new PixelShader(device,ps);
        } catch {
            Dispose();
            throw;
        }
    }

    /// <summary>Releases solely the alpha variant, including a partial initialization.</summary>
    public void Dispose() {
        Pixel?.Dispose();
        Vertex?.Dispose();
        Declaration?.Dispose();
    }
}
