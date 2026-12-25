using SharpDX.Direct3D9;
using SharpDX.Mathematics.Interop;

namespace helengine.directx9;

/// <summary>Single-window Shader Model 3 renderer for textured Core scene queues.</summary>
public partial class DirectX9Renderer3D : RenderManager3D, IRenderVisitor3D {
    /// <summary>Row vectors preserve the Core world, view and projection convention.</summary>
    internal const string Source = """
        row_major float4x4 world : register(c0);
        row_major float4x4 vp : register(c8);
        row_major float4x4 normalMatrix : register(c4);
        float4 directions[4] : register(c12);
        float4 colors[4] : register(c16);
        float4 tint : register(c19);
        float4 unlit : register(c20);
        sampler2D diffuse : register(s0);
        struct Out { float4 position:POSITION; float3 normal:TEXCOORD0; float2 uv:TEXCOORD1; };
        float3 unitSafe(float3 n) {
            return n * rsqrt(max(dot(n,n),1e-18));
        }
        // Keep the material switch in the pixel stage. Vertex c20 may be part of a skin palette.
        float3 illumination(float3 interpolated) { return lerp(interpolated, 1, unlit.x); }
        Out VS(float3 p:POSITION, float3 n:NORMAL, float2 uv:TEXCOORD0) {
            Out result;
            result.position = mul(mul(float4(p,1),world),vp);
            n = unitSafe(mul(n,(float3x3)normalMatrix));
            float3 light = 0.22;
            [unroll] for (int i=0;i<4;i++) light += saturate(dot(n,directions[i].xyz))*colors[i].rgb*0.32;
            result.normal = sqrt(light);
            result.uv = uv;
            return result;
        }
        float4 PS(float3 normal:TEXCOORD0,float2 uv:TEXCOORD1):COLOR0 {
            float4 texel = tex2D(diffuse,uv)*tint;
            return float4(texel.rgb*illumination(normal),texel.a);
        }
        """;
    /// <summary>The device and presentation state are shared with the 2D renderer.</summary>
    DirectX9Surface Surface;
    /// <summary>Transforms positions and evaluates the default four-light vertex illumination.</summary>
    VertexShader Vertex;
    /// <summary>Modulates the diffuse sample and keeps the material alpha channel.</summary>
    PixelShader Pixel;
    /// <summary>Allocated only when a material explicitly requests an auxiliary UV layer.</summary>
    DirectX9DetailPipeline Detail;
    /// <summary>Vertex constants c12 through c19 retain the default four directional lights.</summary>
    readonly float[] Lights = new float[32];
    /// <summary>Pixel constants c19 and c20 for straight tint and the unlit switch.</summary>
    readonly float[] ColorAndMode = new float[8];
    /// <summary>Optional material colors remain weakly referenced for scene lifetime isolation.</summary>
    System.Runtime.CompilerServices.ConditionalWeakTable<RuntimeMaterial, DirectX9BaseColor> BaseColors;
    /// <summary>Identifies the default four-light vertex shading program.</summary>
    public const string EffectName = "DX9 Basic Lambert 4x per vertex";
    /// <summary>Number of eligible directional lights used for the most recent camera.</summary>
    public int ActiveDirectionalLights {get;private set;}
    /// <summary>Lifetime submitted ranges using directional illumination.</summary>
    public long LitDraws {get;private set;}
    /// <summary>Lifetime submitted ranges using source-alpha blending.</summary>
    public long AlphaDraws {get;private set;}
    /// <summary>Lifetime untextured ranges with an explicit color multiplier.</summary>
    public long FlatColorDraws {get;private set;}

    /// <summary>Assigns a finite straight color multiplier without changing the lighting or shader policy.</summary>
    public void SetBaseColor(RuntimeMaterial material, float4 rgba) {
        ArgumentNullException.ThrowIfNull(material);
        var color = new DirectX9BaseColor((float)rgba.X, (float)rgba.Y, (float)rgba.Z, (float)rgba.W);
        (BaseColors ??= new()).AddOrUpdate(material,color);
    }
    /// <summary>Lazy weak keys allow different materials on the same texture without keeping them alive.</summary>
    System.Runtime.CompilerServices.ConditionalWeakTable<RuntimeMaterial, DirectX9MaterialMode> MaterialModes;
    /// <summary>Adapter features checked once per configuration rather than queried for each draw.</summary>
    Capabilities Features;
    /// <summary>Current camera transform used by the optional conservative bounds check.</summary>
    float4x4 ViewProjection;
    /// <summary>Camera whose queue is currently visited.</summary>
    ICamera Camera;
    /// <summary>World and normal matrices occupy consecutive sets of four vertex constants.</summary>
    readonly RawMatrix[] Transforms = new RawMatrix[2];
    /// <summary>Track only bindings issued within the current camera's 3D queue.</summary>
    DirectX9PassState Bindings;
    /// <summary>Number of submesh draws in this frame.</summary>
    int Calls;

    /// <summary>Adapter identified at device creation, available after AddWindow.</summary>
    public string AdapterName => Surface?.AdapterName ?? throw new InvalidOperationException("Add a window first.");
    /// <summary>Reports the initialized hardware path and the compiled shader profiles.</summary>
    public string GraphicsApi => $"Direct3D 9.0c {Surface.Device.CreationParameters.DeviceType} vs_3_0 ps_3_0";
    /// <summary>Overlay renderer created with the registered window.</summary>
    public DirectX9Renderer2D Render2D { get; private set; }
    /// <summary>Completed D3D9 scenes, including test frames without presentation.</summary>
    public int Submitted { get; private set; }
    /// <summary>Direct3D presentations completed for this window.</summary>
    public int Presented { get; private set; }
    /// <summary>Whether to submit to the registered window after drawing.</summary>
    public bool Visible { get; init; }
    /// <summary>Enables periodic GPU occlusion queries around only the geometry pass.</summary>
    public bool MeasureSamples { get; init; }
    /// <summary>Total samples passing depth tests for selected frames.</summary>
    public long Samples { get; private set; }
    /// <summary>Number of measurements with at least one surviving sample.</summary>
    public int Nonempty { get; private set; }
    /// <summary>Number of completed measurements.</summary>
    public int Measurements { get; private set; }
    /// <summary>Opt-in only. Uncertified meshes and updated poses are always submitted.</summary>
    public bool FrustumCullingEnabled { get; set; }
    /// <summary>Lifetime count of eligible triangles after camera and layer selection, before frustum testing.</summary>
    public long CandidateTriangles => Triangles + CulledTriangles;
    /// <summary>Lifetime count of eligible nonempty submeshes before frustum testing.</summary>
    public long CandidateDraws => SubmittedDraws + CulledDraws;
    /// <summary>Lifetime count of submesh calls submitted to Direct3D.</summary>
    public long SubmittedDraws { get; private set; }
    /// <summary>Number of eligible draw calls suppressed by the optional bounds check.</summary>
    public long CulledDraws { get; private set; }
    /// <summary>Number of eligible triangles suppressed by the optional bounds check.</summary>
    public long CulledTriangles { get; private set; }
    /// <summary>Lifetime count of submitted triangles excluding overlays.</summary>
    public long Triangles { get; private set; }
    /// <summary>Lifetime count of textured geometry draws.</summary>
    public long Textured { get; private set; }
    /// <summary>Submesh draw count consumed by the Core profiler.</summary>
    public override int LastDrawCallCount => Calls;

    /// <summary>Creates the windowed hardware device and compiles both Shader Model 3 stages.</summary>
    public override void AddWindow(IntPtr handle, int width, int height) {
        if (Surface != null) throw new NotSupportedException("One window per renderer.");
        base.AddWindow(handle, width, height);
        Surface = new DirectX9Surface(handle, width, height);
        try {
            Features = Surface.Device.Capabilities;
            Render2D = new DirectX9Renderer2D(Surface);
            using var vs = Compile("VS", "vs_3_0");
            using var ps = Compile("PS", "ps_3_0");
            Vertex = new VertexShader(Surface.Device, vs);
            Pixel = new PixelShader(Surface.Device, ps);
        } catch {
            Dispose();
            throw;
        }
    }

    /// <summary>Uses the Windows compiler to produce a D3D9 bytecode blob.</summary>
    static ShaderBytecode Compile(string entry, string profile) {
        using var result = SharpDX.D3DCompiler.ShaderBytecode.Compile(Source, entry, profile);
        return new ShaderBytecode(result.Bytecode.Data);
    }

    /// <summary>Installs an independent transformed UV channel on the model. Does not replace or resize the pose stream.</summary>
    public void SetDetailCoordinates(DirectX9Model model, float2[] coordinates) {
        ArgumentNullException.ThrowIfNull(model);
        if (!ReferenceEquals(model.OwnerDevice, Surface?.Device))
            throw new ArgumentException("Model belongs to a different D3D9 renderer.", nameof(model));
        model.InstallDetail(coordinates);
    }

    /// <summary>Installs shared auxiliary coordinates and an optional-per-material scalar, independent of pose changes.</summary>
    public void SetDetailCoordinates(DirectX9Model model, float2[] coordinates, float[] vertexAlpha) {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(vertexAlpha);
        if (!ReferenceEquals(model.OwnerDevice, Surface?.Device))
            throw new ArgumentException("Model belongs to a different D3D9 renderer.", nameof(model));
        model.InstallDetail(coordinates, vertexAlpha);
    }

    /// <summary>Base times auxiliary RGB in linear space. Only opted-in products blend by interpolated vertex alpha.</summary>
    public void EnableDetailProduct(RuntimeMaterial material, RuntimeTexture factor, float factorScale = 1f,
        bool useVertexAlpha = false) {
        ConfigureDetail(material, new DirectX9DetailMap(RequireDetailTexture(factor, nameof(factor)), null, factorScale,
            useVertexAlpha: useVertexAlpha));
    }

    /// <summary>Opaque interpolation of two base images by auxiliary alpha, multiplied by scaled auxiliary RGB.</summary>
    public void EnableDetailMix(RuntimeMaterial material, RuntimeTexture second, RuntimeTexture factor,
        float factorScale = 1f, bool secondUsesFactorUv = false, float factorAlphaScale = 1f) {
        ConfigureDetail(material, new DirectX9DetailMap(RequireDetailTexture(factor, nameof(factor)),
            RequireDetailTexture(second, nameof(second)), factorScale, secondUsesFactorUv, factorAlphaScale));
    }

    /// <summary>Rejects missing, cross-device and released resources before they enter the render queue.</summary>
    DirectX9Texture RequireDetailTexture(RuntimeTexture texture, string parameter) {
        ArgumentNullException.ThrowIfNull(texture, parameter);
        if (texture is not DirectX9Texture image || !ReferenceEquals(image.OwnerDevice, Surface?.Device))
            throw new ArgumentException("Expected a texture on this D3D9 device.", parameter);
        ObjectDisposedException.ThrowIf(image.IsDisposed || image.Resource.IsDisposed, image);
        return image;
    }

    /// <summary>Initializes the opt-in path before changing any public Core state.</summary>
    void ConfigureDetail(RuntimeMaterial material, DirectX9DetailMap map) {
        ArgumentNullException.ThrowIfNull(material);
        RequireDetailTexture(material.ResolvePrimaryTexture(), nameof(material));
        var mode = DirectX9MaterialMode.WithDetail(map);
        mode.RequireSupport(Features);
        Detail ??= new DirectX9DetailPipeline(Surface.Device, Vertex, Pixel);
        if (map.UseVertexAlpha) Detail.PrepareVertexAlpha();
        var state = material.RenderState;
        state.DepthTestEnabled = true;
        state.DepthWriteEnabled = !map.UseVertexAlpha;
        state.BlendMode = map.UseVertexAlpha ? MaterialBlendMode.AlphaBlend : MaterialBlendMode.Opaque;
        (MaterialModes ??= new()).AddOrUpdate(material, mode);
    }

    /// <summary>Call after assigning the primary texture. Accepted texels write opaque color and depth while sampling, lighting and winding remain unchanged.</summary>
    public void EnableBinaryMask(RuntimeMaterial material) => ConfigureMode(material, DirectX9MaterialMode.Mask);

    /// <summary>Multiplies destination RGB by the unlit texture without changing alpha or depth.</summary>
    public void EnableTransmission(RuntimeMaterial material) => ConfigureMode(material, DirectX9MaterialMode.Transmission);

    /// <summary>Adds unlit source RGB to destination RGB attenuated by (r,g,b)/255. Alpha and depth remain intact.</summary>
    public void EnableEmissionOver(RuntimeMaterial material, byte r, byte g, byte b) =>
        ConfigureMode(material, DirectX9MaterialMode.Emission(r,g,b));

    /// <summary>Opt-in after primary texture assignment, before drawing. Regular Core materials remain untouched.</summary>
    void ConfigureMode(RuntimeMaterial material, DirectX9MaterialMode mode) {
        ArgumentNullException.ThrowIfNull(material);
        if (material.ResolvePrimaryTexture() is not DirectX9Texture { IsDisposed: false })
            throw new ArgumentException("This material mode requires an active D3D9 texture.", nameof(material));
        mode.RequireSupport(Features);
        var state = material.RenderState;
        state.BlendMode = mode.Test ? MaterialBlendMode.Opaque : MaterialBlendMode.AlphaBlend;
        state.DepthTestEnabled = true;
        state.DepthWriteEnabled = mode.Test;
        if (!mode.Test) material.LightingModel = RuntimeMaterialLightingModel.Unlit;
        (MaterialModes ??= new()).AddOrUpdate(material, mode);
    }

    /// <summary>Uploads indexed geometry into the current managed resource pool.</summary>
    public override RuntimeModel BuildModelFromRaw(ModelAsset asset) => new DirectX9Model(Surface.Device, asset);

    /// <summary>Explicit conversion at the 32-bit GPU register boundary.</summary>
    static RawMatrix Matrix(float4x4 m) => new RawMatrix {
        M11=(float)m.M11, M12=(float)m.M12, M13=(float)m.M13, M14=(float)m.M14,
        M21=(float)m.M21, M22=(float)m.M22, M23=(float)m.M23, M24=(float)m.M24,
        M31=(float)m.M31, M32=(float)m.M32, M33=(float)m.M33, M34=(float)m.M34,
        M41=(float)m.M41, M42=(float)m.M42, M43=(float)m.M43, M44=(float)m.M44
    };

    /// <summary>Visits the scene in camera priority order and presents a single frame.</summary>
    public override void Draw() {
        Calls = 0;
        if (!Surface.Begin()) return;
        var device = Surface.Device;
        device.SetRenderState(RenderState.CullMode, Cull.None);
        device.SetRenderState(RenderState.SourceBlend, Blend.SourceAlpha);
        device.SetRenderState(RenderState.DestinationBlend, Blend.InverseSourceAlpha);
        device.SetSamplerState(0, SamplerState.MinFilter, TextureFilter.Linear);
        device.SetSamplerState(0, SamplerState.MagFilter, TextureFilter.Linear);
        var cameras = OwnerCore.ObjectManager.Cameras;
        try {
            if (cameras.Count == 1) DrawCamera(cameras[0]);
            else foreach (var camera in cameras.OrderBy(c => c.CameraDrawOrder)) DrawCamera(camera);
        } catch {
            Surface.End(false);
            throw;
        }
        Surface.End(Visible);
        if (!Visible) OnUnpresentedFrame(Surface);
        Submitted++;
        if (Visible) Presented++;
    }

    /// <summary>Isolates cached bindings from overlays, other cameras, hooks and device resets.</summary>
    void DrawCamera(ICamera camera) {
        var device = Surface.Device;
        if (!camera.Parent.IsHierarchyEnabled) return;
        if (camera.RenderTarget != null || camera.Viewport.X != 0 || camera.Viewport.Y != 0 ||
            camera.Viewport.Z != 1 || camera.Viewport.W != 1) throw new NotSupportedException("Only full-window cameras are supported.");
        Camera = camera;
        CullInCurrentCamera = IsFrustumCullingEnabled(camera);
        Prepare(camera);
        Bindings = default;
        using var query = MeasureSamples && Submitted % 30 == 0 ? new Query(device, QueryType.Occlusion) : null;
        query?.Issue(Issue.Begin);
        try {
            VisitCameraRanges(camera);
        } finally {
            Detail?.Restore();
            Bindings.EndMaterials(device);
            Bindings = default;
            CullInCurrentCamera = false;
        }
        if (query != null) {
            query.Issue(Issue.End);
            long limit = Environment.TickCount64 + 5000;
            int samples;
            while (!query.GetData(out samples, true)) {
                if (Environment.TickCount64 > limit) throw new TimeoutException("Direct3D 9 occlusion query.");
                Thread.Yield();
            }
            Samples += samples;
            Measurements++;
            if (samples > 0) Nonempty++;
        }
        Render2D.Overlay(camera.RenderQueue2D);
    }

    /// <summary>Allows an offline renderer to consume its own completed target before reuse.
    /// The device belongs to this renderer. The callback runs after EndScene, before Submitted increments,
    /// and is never invoked for a presented frame.</summary>
    protected virtual void OnUnpresentedFrame(DirectX9Surface surface) { }

    /// <summary>Applies camera state and the original four directional lights in world space.</summary>
    void Prepare(ICamera camera) {
        var device = Surface.Device;
        var clear = camera.ClearSettings;
        var rgb = clear.ClearColor;
        ClearFlags flags = (clear.ClearColorEnabled ? ClearFlags.Target : 0) |
            (clear.ClearDepthEnabled ? ClearFlags.ZBuffer : 0) | (clear.ClearStencilEnabled ? ClearFlags.Stencil : 0);
        if (flags != 0) device.Clear(flags, new RawColorBGRA((byte)(255f * rgb.Z), (byte)(255f * rgb.Y),
            (byte)(255f * rgb.X), (byte)(255f * rgb.W)), clear.ClearDepth, clear.ClearStencil);
        device.SetRenderState(RenderState.AlphaTestEnable, false);
        device.SetRenderState(RenderState.AlphaFunc, (int)Compare.GreaterEqual);
        device.SetRenderState(RenderState.AlphaRef, 128);
        device.VertexShader = Vertex;
        device.PixelShader = Pixel;
        device.VertexFormat = VertexFormat.Position | VertexFormat.Normal | VertexFormat.Texture1;
        var eye = camera.Parent.Position;
        var look = camera.Parent.Orientation;
        var target = eye + float4.RotateVector(new float3(0,0,-1), look);
        var up = float4.RotateVector(new float3(0,1,0), look);
        float4x4.CreateLookAt(ref eye, ref target, ref up, out var view);
        float4x4.CreatePerspectiveFieldOfView(camera.FieldOfView, (float)MainWindowSize.X / MainWindowSize.Y,
            camera.NearPlaneDistance, camera.FarPlaneDistance, out var projection);
        float4x4.Multiply(ref view, ref projection, out var vp);
        ViewProjection = vp;
        device.SetVertexShaderConstant(8, Matrix(vp));
        Array.Clear(Lights);
        ActiveDirectionalLights = 0;
        int j = 0;
        foreach (var light in OwnerCore.ObjectManager.DirectionalLights) {
            if (!light.Parent.IsHierarchyEnabled || (light.Parent.LayerMask & camera.LayerMask) == 0) continue;
            var direction = LightDirectionUtility.GetLightDirection(light);
            Lights[j] = -(float)direction.X;
            Lights[j+1] = -(float)direction.Y;
            Lights[j+2] = -(float)direction.Z;
            Lights[j+16] = (float)light.Color.X * light.Intensity;
            Lights[j+17] = (float)light.Color.Y * light.Intensity;
            Lights[j+18] = (float)light.Color.Z * light.Intensity;
            ActiveDirectionalLights++;
            j += 4;
            if (j == 16) break;
        }
        device.SetVertexShaderConstant(12, Lights);
    }

    /// <summary>Binds one model and submits its ordered ranges with their primary texture and render state.</summary>
    public void Visit(IDrawable3D drawable) {
        if (!drawable.Parent.IsHierarchyEnabled || (drawable.Parent.LayerMask & Camera.LayerMask) == 0) return;
        var model = (DirectX9Model)drawable.Model;
        var world = drawable.Parent.WorldTransformMatrix;
        if (CullInCurrentCamera && model.StaticBoundsValid &&
            DirectX9Frustum.Outside(in world, in ViewProjection, model.StaticMin, model.StaticMax)) {
            foreach (var range in model.Submeshes) {
                if (range.IndexCount == 0) continue;
                CulledDraws++;
                CulledTriangles += range.IndexCount / 3;
            }
            return;
        }
        SubmitCameraRanges(drawable,model,ref world);
    }

    /// <summary>Releases the shaders and window resources on the rendering thread.</summary>
    public override void Dispose() {
        Detail?.Dispose();
        Vertex?.Dispose();
        Pixel?.Dispose();
        Surface?.Dispose();
        base.Dispose();
    }
}
