using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Two-stream SM3 program for optional detail maps. The normal shader source is reused unchanged.</summary>
sealed class DirectX9DetailPipeline : IDisposable {
    /// <summary>Auxiliary coordinates enter stream 1. The base shader still produces the primary projection and light.</summary>
    internal const string Source = DirectX9Renderer3D.Source + "\n" + """
        sampler2D factorImage : register(s1);
        sampler2D secondBase : register(s2);
        float4 gain : register(c21);
        struct DetailOut { float4 position:POSITION; float3 normal:TEXCOORD0; float2 uv:TEXCOORD1; float2 extra:TEXCOORD2; };
        DetailOut DetailVS(float3 p:POSITION, float3 n:NORMAL, float2 uv:TEXCOORD0, float2 extra:TEXCOORD1) {
            Out original = VS(p,n,uv);
            DetailOut result;
            result.position = original.position;
            result.normal = original.normal;
            result.uv = original.uv;
            result.extra = extra;
            return result;
        }
        float3 DecodeRGB(float3 s) {
            return lerp(s/12.92, pow((s+0.055)/1.055, 2.4), step(0.04045,s));
        }
        float3 EncodeRGB(float3 x) {
            return lerp(x*12.92, 1.055*pow(max(x,1e-10),1.0/2.4)-0.055, step(0.0031308,x));
        }
        float4 Finish(float3 baseLinear, float3 factorRGB, float3 normal) {
            float3 value = baseLinear * DecodeRGB(factorRGB) * gain.x;
            return float4(EncodeRGB(value)*tint.rgb*illumination(normal),tint.a);
        }
        float4 ProductPS(float3 normal:TEXCOORD0, float2 uv:TEXCOORD1, float2 extra:TEXCOORD2):COLOR0 {
            return Finish(DecodeRGB(tex2D(diffuse,uv).rgb), tex2D(factorImage,extra).rgb, normal);
        }
        float4 MixPS(float3 normal:TEXCOORD0, float2 uv:TEXCOORD1, float2 extra:TEXCOORD2):COLOR0 {
            float4 factor = tex2D(factorImage,extra);
            float3 primary = DecodeRGB(tex2D(diffuse,uv).rgb);
            float2 uvSecond = gain.y > 0.5 ? extra : uv;
            float3 secondary = DecodeRGB(tex2D(secondBase,uvSecond).rgb);
            return Finish(lerp(primary,secondary,factor.a),factor.rgb,normal);
        }
        float4 MixScaledPS(float3 normal:TEXCOORD0, float2 uv:TEXCOORD1, float2 extra:TEXCOORD2):COLOR0 {
            float3 factor = tex2D(factorImage,extra).rgb;
            float alpha = tex2D(factorImage,extra*gain.z).a;
            float3 primary = DecodeRGB(tex2D(diffuse,uv).rgb);
            float2 uvSecond = gain.y > 0.5 ? extra : uv;
            float3 secondary = DecodeRGB(tex2D(secondBase,uvSecond).rgb);
            return Finish(lerp(primary,secondary,alpha),factor,normal);
        }
        """;
    /// <summary>Only materials using interpolated opacity require this extra shader pair.</summary>
    DirectX9VertexAlpha Alpha;
    /// <summary>Loads the two shaders before mutating the requesting material.</summary>
    internal void PrepareVertexAlpha() => Alpha ??= new DirectX9VertexAlpha(Device);

    /// <summary>Device borrowed from the renderer.</summary>
    readonly Device Device;
    /// <summary>Original vertex shader borrowed for restoration.</summary>
    readonly VertexShader NormalVertex;
    /// <summary>Original pixel shader borrowed for restoration.</summary>
    readonly PixelShader NormalPixel;
    /// <summary>Two-stream vertex input used only during a detail draw.</summary>
    readonly VertexDeclaration Declaration;
    /// <summary>Vertex shader passing the second UV pair without transformation.</summary>
    readonly VertexShader Vertex;
    /// <summary>Two-sample product program.</summary>
    readonly PixelShader Product;
    /// <summary>Three-sample interpolation program.</summary>
    readonly PixelShader Mix;
    /// <summary>Uses an additional sample only for materials with independently tiled alpha.</summary>
    readonly PixelShader MixScaled;
    /// <summary>Reusable gain register.</summary>
    readonly float[] Gain = new float[4];
    /// <summary>Current material operation, null when using normal 3D or overlay shaders.</summary>
    DirectX9DetailMap Current;
    /// <summary>Borrowed auxiliary stream, which can change independently of the material.</summary>
    VertexBuffer Stream;
    /// <summary>Addressing for the second base follows the primary material.</summary>
    TextureAddress SecondAddress = TextureAddress.Wrap;

    /// <summary>Produces SM3 bytecode even on a headless CPU-only test run.</summary>
    internal static ShaderBytecode Compile(string entry, string profile) {
        using var result = SharpDX.D3DCompiler.ShaderBytecode.Compile(Source, entry, profile);
        return new ShaderBytecode(result.Bytecode.Data);
    }

    /// <summary>Creates the additional programs on first opt-in. A failure retains the original path.</summary>
    internal DirectX9DetailPipeline(Device device, VertexShader normalVertex, PixelShader normalPixel) {
        Device = device;
        NormalVertex = normalVertex;
        NormalPixel = normalPixel;
        using var vs = Compile("DetailVS","vs_3_0");
        using var product = Compile("ProductPS","ps_3_0");
        using var mix = Compile("MixPS","ps_3_0");
        using var scaled = Compile("MixScaledPS","ps_3_0");
        try {
            Declaration = new VertexDeclaration(device, [
                new VertexElement(0,0,DeclarationType.Float3,DeclarationMethod.Default,DeclarationUsage.Position,0),
                new VertexElement(0,12,DeclarationType.Float3,DeclarationMethod.Default,DeclarationUsage.Normal,0),
                new VertexElement(0,24,DeclarationType.Float2,DeclarationMethod.Default,DeclarationUsage.TextureCoordinate,0),
                new VertexElement(1,0,DeclarationType.Float2,DeclarationMethod.Default,DeclarationUsage.TextureCoordinate,1),
                VertexElement.VertexDeclarationEnd
            ]);
            Vertex = new VertexShader(device, vs);
            Product = new PixelShader(device, product);
            Mix = new PixelShader(device, mix);
            MixScaled = new PixelShader(device, scaled);
        } catch {
            Dispose();
            throw;
        }
    }

    /// <summary>Binds only the state changes needed by the next submesh, even for a new model sharing the same material.</summary>
    internal void Bind(DirectX9Model model, DirectX9DetailMap map, DirectX9Texture primary, TextureAddress address) {
        if (map == null) {
            Restore();
            return;
        }
        if (primary == null) throw new InvalidOperationException("Detail material has lost its primary texture.");
        if (model.DetailBuffer == null) throw new InvalidOperationException("Install auxiliary UVs with SetDetailCoordinates before drawing.");
        ObjectDisposedException.ThrowIf(model.DetailBuffer.IsDisposed, model);
        ObjectDisposedException.ThrowIf(map.Factor.IsDisposed || map.Second?.IsDisposed == true || primary.IsDisposed, map);
        if (!ReferenceEquals(primary.OwnerDevice, Device)) throw new InvalidOperationException("Primary texture has changed device.");
        if (map.UseVertexAlpha && !model.HasVertexAlpha)
            throw new InvalidOperationException("This product requires SetDetailCoordinates with vertexAlpha.");
        var previous = Current;
        Current = map;
        if (previous == null) Filter(TextureFilter.Linear);
        if (previous == null || previous.UseVertexAlpha != map.UseVertexAlpha) {
            Device.VertexDeclaration = map.UseVertexAlpha ? Alpha.Declaration : Declaration;
            Device.VertexShader = map.UseVertexAlpha ? Alpha.Vertex : Vertex;
        }
        if (!ReferenceEquals(Stream, model.DetailBuffer)) {
            Device.SetStreamSource(1, model.DetailBuffer, 0, model.DetailStreamStride);
            Stream = model.DetailBuffer;
        }
        if (previous == null || (previous.Second == null) != (map.Second == null) ||
            (previous.AlphaScale == 1) != (map.AlphaScale == 1) || previous.UseVertexAlpha != map.UseVertexAlpha)
            Device.PixelShader = map.UseVertexAlpha ? Alpha.Pixel : map.Second == null ? Product : map.AlphaScale == 1 ? Mix : MixScaled;
        if (!ReferenceEquals(previous?.Factor, map.Factor)) Device.SetTexture(1, map.Factor.Resource);
        if (!ReferenceEquals(previous?.Second, map.Second)) Device.SetTexture(2, map.Second?.Resource);
        if (map.Second != null) Address(map.SecondUsesFactorUv ? TextureAddress.Wrap : address);
        if (previous == null || previous.Scale != map.Scale || previous.SecondUsesFactorUv != map.SecondUsesFactorUv ||
            previous.AlphaScale != map.AlphaScale) {
            Gain[0] = map.Scale;
            Gain[1] = map.SecondUsesFactorUv ? 1 : 0;
            Gain[2] = map.AlphaScale;
            Device.SetPixelShaderConstant(21, Gain);
        }
    }

    /// <summary>Sets the auxiliary samplers together. The first one retains default wrap addressing.</summary>
    void Filter(TextureFilter value) {
        for (int i = 1; i <= 2; ++i) {
            Device.SetSamplerState(i, SamplerState.MinFilter, value);
            Device.SetSamplerState(i, SamplerState.MagFilter, value);
        }
    }

    /// <summary>Mirrors the primary address policy onto the second base only.</summary>
    void Address(TextureAddress value) {
        if (SecondAddress == value) return;
        Device.SetSamplerState(2, SamplerState.AddressU, value);
        Device.SetSamplerState(2, SamplerState.AddressV, value);
        SecondAddress = value;
    }

    /// <summary>Returns to the original one-UV shader pair and clears every extra stream, binding and sampler override.</summary>
    internal void Restore() {
        if (Current == null) return;
        Device.VertexFormat = VertexFormat.Position | VertexFormat.Normal | VertexFormat.Texture1;
        Device.VertexShader = NormalVertex;
        Device.PixelShader = NormalPixel;
        Device.SetStreamSource(1, null, 0, 0);
        Device.SetTexture(1, null);
        if (Current.Second != null) Device.SetTexture(2, null);
        Filter(TextureFilter.Point);
        Address(TextureAddress.Wrap);
        Gain[0] = Gain[1] = Gain[2] = 0;
        Device.SetPixelShaderConstant(21, Gain);
        Current = null;
        Stream = null;
    }

    /// <summary>Disposes only the additional shader objects and declaration owned by this path.</summary>
    public void Dispose() {
        Alpha?.Dispose();
        MixScaled?.Dispose();
        Mix?.Dispose();
        Product?.Dispose();
        Vertex?.Dispose();
        Declaration?.Dispose();
    }
}
