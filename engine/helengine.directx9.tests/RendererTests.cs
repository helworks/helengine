using helengine.editor.tests.testing;
using SharpDX.Direct3D9;
using System.Runtime.InteropServices;

namespace helengine.directx9.tests;

/// <summary>Exercises an invisible window and synthetic data without reading any render targets.</summary>
static class RendererTests {
    /// <summary>Runs on the same thread as the Direct3D device and the hidden test form.</summary>
    [STAThread]
    static int Main() {
        try {
            Run();
            return 0;
        } catch (Exception failure) {
            Console.Error.WriteLine(failure);
            return 1;
        }
    }

    /// <summary>Runs the hidden device checks and reports failures to the invoking harness.</summary>
    static void Run() {
        using var form = new Form { ShowInTaskbar = false, ClientSize = new Size(320, 240) };
        TextureCheck(form.Handle);
        SyntheticProbe.Run(form.Handle);
        using var core = new Core(new CoreInitializationOptions { ContentStreamSource = new FakeContentStreamSource() });
        var renderer = new DirectX9Renderer3D { Visible = true, MeasureSamples = true };
        renderer.AddWindow(form.Handle, 320, 240);
        core.Initialize(renderer, renderer.Render2D, new TestInputBackend(), new PlatformInfo("d3d9-test", "1"));
        using var cam = Node(core, "Camera");
        cam.AddComponent(new CameraComponent {
            LayerMask = 1, Viewport = new float4(0,0,1,1), FieldOfView = 1f, NearPlaneDistance = .03f,
            FarPlaneDistance = 100f, ClearSettings = new CameraClearSettings(true, new float4(0,0,0,1), true, 1, false, 0)
        });
        cam.InitializeHierarchy();
        using var raw = new ModelAsset {
            Positions = [new(-.5f,-.5f,-2), new(0,.5f,-2), new(.5f,-.5f,-2)],
            Normals = [new(0,0,1), new(0,0,1), new(0,0,1)],
            TexCoords = [new(0,0), new(.5f,1), new(1,0)], Indices16 = [0,1,3],
            Submeshes = [new ModelSubmeshAsset { IndexStart = 0, IndexCount = 3, MaterialSlotName = "sample" }]
        };
        try {
            using var invalid = renderer.BuildModelFromRaw(raw);
            throw new InvalidOperationException("Accepted an invalid triangle index.");
        } catch (InvalidDataException) { }
        raw.Indices16[2] = 2;
        using var model = (DirectX9Model)renderer.BuildModelFromRaw(raw);
        using var material = new RuntimeMaterial();
        material.RenderState.CullMode = MaterialCullMode.None;
        using var mesh = Node(core, "Triangle");
        mesh.AddComponent(new MeshComponent { Model = model, Materials = [material] });
        mesh.InitializeHierarchy();
        core.Update(1d/30);
        core.Draw();
        if (renderer.Samples < 100 || renderer.Nonempty != 1 || renderer.Triangles != 1)
            throw new InvalidOperationException("No visible triangle.");
        var buffer = model.VertexBuffer.NativePointer;
        raw.Positions[1] = new(0,.2f,-2);
        if (!model.TryUpdateSkinnedVertices(raw) || model.VertexBuffer.NativePointer != buffer)
            throw new InvalidOperationException("Pose buffer was replaced.");
        mesh.LocalPosition = new float3(0,0,5);
        for (int i = 0; i < 30; ++i) {
            core.Update(1d/30);
            core.Draw();
        }
        if (renderer.Nonempty != 1 || renderer.Measurements != 2 || renderer.Presented != 31 || form.Visible)
            throw new InvalidOperationException("Moving behind camera did not suppress the triangle.");
        Console.WriteLine($"D3D9_OK samples={renderer.Samples} presentations={renderer.Presented}");
    }

    /// <summary>Builds an unparented node on the camera-visible layer.</summary>
    static Entity Node(Core core, string name) {
        var node = core.EntityFactory.Create(name);
        node.LayerMask = 1;
        node.InitComponents();
        node.InitChildren();
        node.LocalScale = new float3(1,1,1);
        return node;
    }

    /// <summary>Checks channel order and subrectangle validation using only the synthetic source texture.</summary>
    static void TextureCheck(IntPtr hwnd) {
        using var surface = new DirectX9Surface(hwnd, 320, 240);
        using var larger = surface.Upload(new byte[7 * 3 * 4], 7, 3);
        byte[] rgba = Enumerable.Range(0, 43).Select(i => (byte)(i * 5)).ToArray();
        byte[] original = rgba.ToArray();
        DirectX9Surface.Update(larger, rgba, 1, 1, 5, 2, 23);
        var pixels = larger.LockRectangle(0, LockFlags.ReadOnly);
        try {
            for (int row = 0; row < 3; ++row) {
                for (int x = 0; x < 7; ++x) {
                    int index = (row - 1) * 23 + (x - 1) * 4;
                    int expected = row == 0 || x == 0 || x == 6 ? 0 :
                        original[index + 3] << 24 | original[index] << 16 | original[index + 1] << 8 | original[index + 2];
                    if (Marshal.ReadInt32(pixels.DataPointer + row * pixels.Pitch + 4 * x) != expected)
                        throw new InvalidOperationException("Strided BGRA upload changed an unrelated pixel.");
                }
            }
        } finally {
            larger.UnlockRectangle(0);
        }
        if (!original.SequenceEqual(rgba)) throw new InvalidOperationException("Source colors were changed.");
        using var texture = surface.Upload(new byte[16], 2, 2);
        DirectX9Surface.Update(texture, [1,2,3,4], 1, 1, 1, 1, 4);
        var data = texture.LockRectangle(0, LockFlags.ReadOnly);
        try {
            if (Marshal.ReadInt32(data.DataPointer + data.Pitch + 4) != 0x04010203)
                throw new InvalidOperationException("Unexpected BGRA byte order.");
        } finally {
            texture.UnlockRectangle(0);
        }
        try {
            DirectX9Surface.Update(texture, [1,2,3,4], 2, 1, 1, 1, 4);
            throw new InvalidOperationException("Accepted an out-of-range texture update.");
        } catch (ArgumentException) { }
    }
}
