using System.Diagnostics;
using System.Runtime.InteropServices;
using helengine.editor.tests.testing;
using SharpDX.Direct3D9;

namespace helengine.directx9.tests;

/// <summary>Uses the synthetic test's own 64x64 render target to check color and command submission.</summary>
sealed class SyntheticProbe : DirectX9Renderer3D {
    /// <summary>Number of shared instances used by each timing run.</summary>
    const int InstanceCount = 384;
    /// <summary>Number of independent triangle ranges per mesh.</summary>
    const int PartCount = 6;
    /// <summary>Switches off pixel transfers for timing.</summary>
    bool CheckPixels = true;
    /// <summary>One RGB sample of the synthetic mesh, with alpha discarded.</summary>
    int Sample;
    /// <summary>Seeds the palette after the first sample and checks it after the second.</summary>
    int PaletteStep;
    /// <summary>Measures batches including GPU completion without presenting.</summary>
    Query Completion;

    /// <summary>Executes color checks before measuring stable and changing state workloads.</summary>
    internal static void Run(IntPtr hwnd) {
        using var core = new Core(new CoreInitializationOptions { ContentStreamSource = new FakeContentStreamSource() });
        var renderer = new SyntheticProbe();
        renderer.AddWindow(hwnd, 64, 64);
        core.Initialize(renderer, renderer.Render2D, new TestInputBackend(), new PlatformInfo("d3d9-probe", "1"));
        using var cam = Node(core);
        cam.AddComponent(new CameraComponent {
            LayerMask = 1, Viewport = new float4(0,0,1,1), FieldOfView = 1f,
            NearPlaneDistance = .01f, FarPlaneDistance = 20f,
            ClearSettings = new CameraClearSettings(true, new float4(0,0,0,1), true, 1, false, 0)
        });
        cam.InitializeHierarchy();
        using var light = Node(core);
        light.AddComponent(new DirectionalLightComponent { Color = new float4(1,1,1,1), Intensity = 1 });
        light.InitializeHierarchy();
        using var source = new TextureAsset {
            Width = 2, Height = 2, ColorFormat = TextureAssetColorFormat.Rgba32,
            Colors = [240,32,16,255, 10,96,210,255, 40,52,64,0, 160,80,10,128]
        };
        using var texture = renderer.Render2D.BuildTextureFromRaw(source);
        using var diffuse = new RuntimeMaterial();
        diffuse.RenderState.CullMode = MaterialCullMode.None;
        diffuse.SetPrimaryTexture(texture);
        using var raw = Triangle(1);
        using var model = renderer.BuildModelFromRaw(raw);
        using var actor = Node(core);
        actor.AddComponent(new MeshComponent { Model = model, Materials = [diffuse] });
        actor.InitializeHierarchy();
        core.Update(1d/30);
        renderer.Expect(240,32,16);
        // The triangle runs from bottom left to top center to bottom right (clockwise on screen).
        diffuse.RenderState.CullMode = MaterialCullMode.Back;
        renderer.Expect(0,0,0);
        diffuse.RenderState.CullMode = MaterialCullMode.Front;
        renderer.Expect(240,32,16);
        diffuse.RenderState.CullMode = MaterialCullMode.None;
        UV(model, raw, .75f, .25f);
        renderer.Expect(10,96,210);
        UV(model, raw, 1.25f, .25f);
        renderer.Expect(240,32,16);
        diffuse.TextureSampling = MaterialTextureSampling.ClampAnisotropic16;
        renderer.Expect(10,96,210);
        diffuse.RenderState.BlendMode = MaterialBlendMode.AlphaBlend;
        diffuse.RenderState.DepthWriteEnabled = false;
        UV(model, raw, .25f, .75f);
        renderer.Expect(0,0,0);
        UV(model, raw, .75f, .75f);
        renderer.Expect(80,40,5);
        UV(model, raw, .25f, .25f);
        renderer.Expect(240,32,16);
        diffuse.LightingModel = RuntimeMaterialLightingModel.MetalRoughPbr;
        renderer.Expect(176,24,12);
        light.Enabled = false;
        renderer.Expect(113,15,8);
        diffuse.LightingModel = RuntimeMaterialLightingModel.Unlit;
        renderer.Expect(240,32,16);
        actor.LocalPosition = new float3(0, 0, -2);
        actor.LocalScale = new float3(1, 1, 0);
        renderer.Expect(240,32,16);
        actor.Enabled = false;
        renderer.Expect(0,0,0);
        renderer.LayerCheck(core, diffuse);
        renderer.OverlayCheck(core);
        renderer.CheckPixels = false;
        Console.WriteLine("D3D9_DIFFUSE_OK rgba uv wrap clamp alpha lighting");
        using var plain = new RuntimeMaterial();
        plain.RenderState.CullMode = MaterialCullMode.None;
        using var geometry = Triangle(PartCount);
        using var shared = renderer.BuildModelFromRaw(geometry);
        renderer.Measure(core, shared, plain, plain, "shared");
        renderer.Measure(core, shared, plain, diffuse, "alternating");
    }

    /// <summary>Changes texture and blend mode between overlapping ranges within a single draw queue.</summary>
    void LayerCheck(Core core, RuntimeMaterial translucent) {
        using var raw = Triangle(2);
        Array.Fill(raw.TexCoords, new float2(.75f, .75f));
        using var model = BuildModelFromRaw(raw);
        using var white = new RuntimeMaterial();
        white.RenderState.CullMode = MaterialCullMode.None;
        using var item = Node(core);
        item.AddComponent(new MeshComponent { Model = model, Materials = [white, translucent] });
        item.InitializeHierarchy();
        core.Update(1d/30);
        // Half coverage of (160,80,10) over opaque white.
        Expect(207,167,132);
        translucent.RenderState.BlendMode = MaterialBlendMode.Opaque;
        Expect(160,80,10);
        translucent.RenderState.BlendMode = MaterialBlendMode.AlphaBlend;
    }

    /// <summary>Checks order across two different textures and a run crossing the 256-quad boundary.</summary>
    void OverlayCheck(Core core) {
        using var source = new TextureAsset { Width = 1, Height = 1, Colors = [255,255,255,255], ColorFormat = TextureAssetColorFormat.Rgba32 };
        using var atlas = Render2D.BuildTextureFromRaw(source);
        using var font = new FontAsset(new FontInfo("probe", 1, 1f), atlas,
            new Dictionary<char,FontChar> { ['I'] = new FontChar(new float4(0,0,1,1), 0, 1, 0, 0) }, 1, 1, 1);
        using var panel = Node(core);
        panel.AddComponent(new RoundedRectComponent { Size = new int2(64,64), FillColor = new byte4(48,120,219,255), Radius = 2 });
        panel.InitializeHierarchy();
        using var text = Node(core);
        text.LocalPosition = new float3(0, 4, .1f);
        text.AddComponent(new TextComponent {
            Text = new string('I', 300), Font = font, Color = new byte4(200,10,10,255), FontScale = 1,
            Size = new int2(500,1), Alignment = TextAlignment.Left, WrapText = false
        });
        text.InitializeHierarchy();
        core.Update(1d/30);
        long glyphs = Render2D.Glyphs;
        long batches = Render2D.Batches;
        Expect(48,120,219);
        if (Render2D.Glyphs - glyphs != 300 || Render2D.Batches - batches != 3)
            throw new InvalidOperationException($"Overlay had {Render2D.Glyphs - glyphs} glyphs in {Render2D.Batches - batches} draws.");
        Console.WriteLine($"D3D9_HUD_OK glyphs=300 batches=3 adapter={AdapterName}");
    }

    /// <summary>Creates one front-facing mesh with repeated, independently addressable index ranges.</summary>
    static ModelAsset Triangle(int parts) {
        return new ModelAsset {
            Positions = [new(-.15f,-.15f,-2),new(0,.15f,-2),new(.15f,-.15f,-2)],
            Normals = [new(0,0,1),new(0,0,1),new(0,0,1)],
            TexCoords = [new(.25f,.25f),new(.25f,.25f),new(.25f,.25f)],
            Indices16 = Enumerable.Range(0, 3 * parts).Select(i => (ushort)(i % 3)).ToArray(),
            Submeshes = Enumerable.Range(0, parts).Select(i => new ModelSubmeshAsset {
                IndexStart = i * 3, IndexCount = 3, MaterialSlotName = "slot" + i
            }).ToArray()
        };
    }

    /// <summary>Exercises pose uploads with a constant sample location over the whole triangle.</summary>
    static void UV(RuntimeModel model, ModelAsset data, float u, float v) {
        Array.Fill(data.TexCoords, new float2(u,v));
        if (!model.TryUpdateSkinnedVertices(data)) throw new InvalidOperationException("Pose upload failed.");
    }

    /// <summary>Creates an unparented node on the test layer.</summary>
    static Entity Node(Core core) {
        var item = core.EntityFactory.Create("probe");
        item.LayerMask = 1;
        item.InitComponents();
        item.InitChildren();
        item.LocalScale = new float3(1,1,1);
        return item;
    }

    /// <summary>Asserts the center texel within two code values for shader and blend rounding.</summary>
    void Expect(int red, int green, int blue) {
        OwnerCore.Draw();
        if (Math.Abs(red - (Sample >> 16 & 255)) > 2 || Math.Abs(green - (Sample >> 8 & 255)) > 2 ||
            Math.Abs(blue - (Sample & 255)) > 2)
            throw new InvalidOperationException($"Expected {red:X2}{green:X2}{blue:X2}, got {Sample:X8}.");
    }

    /// <summary>Copies only the private synthetic target for color checks, never the front buffer.</summary>
    protected override void OnUnpresentedFrame(DirectX9Surface surface) {
        Completion ??= new Query(surface.Device, QueryType.Event);
        if (!CheckPixels) return;
        Sample = Center(surface);
        if (PaletteStep++ == 0) {
            surface.Device.SetVertexShaderConstant(20, new float[] { .25f, .5f, .75f, 1 });
        } else if (PaletteStep == 2) {
            DrawPaletteRow(surface);
            int color = Center(surface);
            if (Math.Abs((color >> 16 & 255) - 64) > 1 || Math.Abs((color >> 8 & 255) - 128) > 1 ||
                Math.Abs((color & 255) - 191) > 1)
                throw new InvalidOperationException($"Material changed vertex c20. Read {color:X8}.");
        }
    }

    /// <summary>Reads one sample of the test's own non-presented texture.</summary>
    static int Center(DirectX9Surface surface) {
        using var source = surface.Device.GetRenderTarget(0);
        using var copy = Surface.CreateOffscreenPlain(surface.Device, 64, 64, source.Description.Format, Pool.SystemMemory);
        surface.Device.GetRenderTargetData(source, copy);
        var data = copy.LockRectangle(LockFlags.ReadOnly);
        try { return Marshal.ReadInt32(data.DataPointer + 32 * data.Pitch + 32 * 4); }
        finally { copy.UnlockRectangle(); }
    }

    /// <summary>Read vertex c20 through a private shader, just as a skinned mesh consumes its palette.</summary>
    static void DrawPaletteRow(DirectX9Surface surface) {
        const string source = """
            float4 row : register(c20);
            void VS(float3 p:POSITION, out float4 position:POSITION, out float4 color:COLOR0) {
                position = float4(p, 1);
                color = row;
            }
            float4 PS(float4 color:COLOR0):COLOR0 { return color; }
            """;
        var device = surface.Device;
        using var vertex = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "VS", "vs_3_0");
        using var pixel = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "PS", "ps_3_0");
        using var vertexCode = new ShaderBytecode(vertex.Bytecode.Data);
        using var pixelCode = new ShaderBytecode(pixel.Bytecode.Data);
        using var vs = new VertexShader(device, vertexCode);
        using var ps = new PixelShader(device, pixelCode);
        using var saved = new StateBlock(device, StateBlockType.All);
        saved.Capture();
        if (!surface.Begin()) throw new InvalidOperationException("Device unavailable during palette test.");
        try {
            device.VertexFormat = VertexFormat.Position;
            device.VertexShader = vs;
            device.PixelShader = ps;
            device.SetRenderState(RenderState.CullMode, Cull.None);
            device.SetRenderState(RenderState.ZEnable, false);
            device.SetRenderState(RenderState.AlphaBlendEnable, false);
            device.DrawUserPrimitives(PrimitiveType.TriangleList, 1, new SharpDX.Mathematics.Interop.RawVector3[] {
                new(-1, -1, 0), new(0, 1, 0), new(1, -1, 0)
            });
        } finally {
            surface.End(false);
            saved.Apply();
        }
    }

    /// <summary>Fences a complete batch, including driver work queued by the last draw.</summary>
    void WaitForGpu() {
        Completion.Issue(Issue.End);
        long limit = Environment.TickCount64 + 5000;
        while (!Completion.GetData(out bool done, true)) {
            if (Environment.TickCount64 > limit) throw new TimeoutException("D3D9 event.");
            Thread.Yield();
        }
    }

    /// <summary>Reports median batch time after warmup and requires every expected draw to reach the GPU.</summary>
    void Measure(Core core, RuntimeModel shared, RuntimeMaterial first, RuntimeMaterial second, string label) {
        var objects = new List<Entity>();
        try {
            for (int i = 0; i < InstanceCount; ++i) {
                var item = Node(core);
                objects.Add(item);
                item.LocalPosition = new float3((i % 24 - 12) * .06f, (i / 24 - 8) * .06f, 0);
                item.AddComponent(new MeshComponent { Model = shared,
                    Materials = Enumerable.Range(0, PartCount).Select(k => k % 2 == 0 ? first : second).ToArray() });
                item.InitializeHierarchy();
            }
            core.Update(1d/30);
            const int frames = 10;
            double[] times = new double[7];
            long start = 0, triangles = 0;
            for (int batch = -2; batch < times.Length; ++batch) {
                if (batch == 0) {
                    triangles = Triangles;
                    start = GC.GetAllocatedBytesForCurrentThread();
                }
                long timestamp = Stopwatch.GetTimestamp();
                for (int frame = 0; frame < frames; ++frame) core.Draw();
                WaitForGpu();
                if (batch >= 0) times[batch] = Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds / frames;
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Array.Sort(times);
            if (Triangles - triangles != InstanceCount * PartCount * frames * times.Length)
                throw new InvalidOperationException("Draw coverage changed.");
            Console.WriteLine($"D3D9_COST {label} draws={LastDrawCallCount} medianMs={times[3]:F4} bytesPerFrame={bytes / (frames * times.Length)}");
        } finally {
            foreach (var item in objects) item.Dispose();
        }
    }

    /// <summary>Releases the event before retiring the device.</summary>
    public override void Dispose() {
        Completion?.Dispose();
        base.Dispose();
    }
}
