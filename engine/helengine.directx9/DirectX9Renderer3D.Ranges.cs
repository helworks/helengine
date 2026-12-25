using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Draw opaque and masked ranges first, followed by the current camera's blended ranges.</summary>
public partial class DirectX9Renderer3D {
    /// <summary>Reusable range storage, drained before any HUD or subsequent camera.</summary>
    readonly DirectX9RangeOrder CameraRanges = new();

    /// <summary>Current number of transparent range slots available without resizing.</summary>
    public int TransparentRangeCapacity => CameraRanges.Capacity;
    /// <summary>Largest transparent range count for a single camera since initialization.</summary>
    public int TransparentRangePeak => CameraRanges.Peak;
    /// <summary>Number of backing array growths across all draws.</summary>
    public int TransparentRangeGrowths => CameraRanges.Growths;
    /// <summary>Camera passes that required two or more transparent ranges to be ordered.</summary>
    public long TransparentSorts => CameraRanges.Sorts;

    /// <summary>Keep the normal visibility checks in Visit and flush blended ranges inside the same camera pass.</summary>
    void VisitCameraRanges(ICamera camera) {
        try {
            camera.RenderQueue3D.VisitOrdered(this);
            if (CameraRanges.Count == 0) return;
            CameraRanges.Sort(camera.Parent.Orientation, camera.Parent.Position);
            IDrawable3D previous = null;
            for (int i = 0; i < CameraRanges.Count; i++) {
                var range = CameraRanges[i];
                var drawable = range.Drawable;
                var model = (DirectX9Model)drawable.Model;
                if (!ReferenceEquals(previous, drawable)) {
                    var world = drawable.Parent.WorldTransformMatrix;
                    BindCameraModel(model, ref world);
                    previous = drawable;
                }
                DrawCameraRange(model, model.Submeshes[range.Index], drawable.Materials[range.Index]);
            }
        } finally {
            CameraRanges.Clear();
        }
    }

    /// <summary>Bind each visible model lazily. A fully translucent object uploads no constants during the depth pass.</summary>
    void SubmitCameraRanges(IDrawable3D drawable, DirectX9Model model, ref float4x4 world) {
        bool bound = false;
        var parts = model.Submeshes;
        var materials = drawable.Materials;
        for (int i = 0; i < parts.Length; i++) {
            var part = parts[i];
            if (part.IndexCount == 0) continue;
            var material = materials[i];
            if (CameraRanges.Defer(drawable, i, material)) continue;
            if (!bound) {
                BindCameraModel(model, ref world);
                bound = true;
            }
            DrawCameraRange(model, part, material);
        }
    }

    /// <summary>Preserve the Core normal fallback for singular transforms, including flattened planes.</summary>
    void BindCameraModel(DirectX9Model model, ref float4x4 world) {
        float4x4.TryInverseTranspose(ref world, out var normal);
        var device = Surface.Device;
        Transforms[0] = Matrix(world);
        Transforms[1] = Matrix(normal);
        device.SetVertexShaderConstant(0, Transforms);
        Bindings.BindModel(device, model);
    }

    /// <summary>Use the same texture, material path, shader registers and diagnostics for both passes.</summary>
    void DrawCameraRange(DirectX9Model model, RuntimeSubmesh part, RuntimeMaterial material) {
        var device = Surface.Device;
        var texture = material.ResolvePrimaryTexture();
        Bindings.BindMaterial(device, material, (DirectX9Texture)texture, Render2D.PixelTexture, ColorAndMode, MaterialModes, Detail, BaseColors);
        device.DrawIndexedPrimitive(PrimitiveType.TriangleList, 0, 0, model.Count, part.IndexStart, part.IndexCount / 3);
        if (material.LightingModel != RuntimeMaterialLightingModel.Unlit) LitDraws++;
        if (material.RenderState.BlendMode == MaterialBlendMode.AlphaBlend) AlphaDraws++;
        if (texture == null && Bindings.Tinted) FlatColorDraws++;
        Calls++;
        SubmittedDraws++;
        Triangles += part.IndexCount / 3;
        if (texture != null) Textured++;
    }
}
