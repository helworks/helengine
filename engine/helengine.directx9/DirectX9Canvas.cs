using System;
using SharpDX.Direct3D9;
using SharpDX.Mathematics.Interop;

namespace helengine.directx9;

/// <summary>Draws ordered, unlit textured triangles with hardware clipping and pixel-aligned HUD overlays.</summary>
public sealed class DirectX9Canvas {
    /// <summary>Borrowed device owned by the window's DirectX9Surface.</summary>
    readonly Device Device;
    /// <summary>Width of the active presentation target in pixels.</summary>
    readonly int Width;
    /// <summary>Height of the active presentation target in pixels.</summary>
    readonly int Height;

    /// <summary>Pairs the drawing context with the dimensions used to create the presentation target.</summary>
    public DirectX9Canvas(DirectX9Surface surface, int width, int height) {
        ArgumentNullException.ThrowIfNull(surface);
        if (width <= 0 || height <= 0) {
            throw new ArgumentOutOfRangeException(nameof(width), "The target must have a positive area.");
        }
        Width = width;
        Height = height;
        Device = surface.Device;
    }

    /// <summary>Builds a left-handed, zero-to-one depth projection. D3D9 addresses the center of pixel zero at zero.</summary>
    public static RawMatrix Perspective(int width, int height, float yScale, float zNear, float zFar) {
        if (width <= 0 || height <= 0 || !float.IsFinite(yScale) || !float.IsFinite(zNear) ||
            !float.IsFinite(zFar) || yScale <= 0 || zNear <= 0 || zFar <= zNear) {
            throw new ArgumentOutOfRangeException(nameof(yScale), "Invalid perspective frustum.");
        }
        float q = zFar / (zFar - zNear);
        return new RawMatrix {
            M11 = yScale * height / width, M22 = yScale,
            M31 = -1f / width, M32 = 1f / height, M33 = q, M34 = 1f,
            M43 = -zNear * q
        };
    }

    /// <summary>Maps upper-left aligned pixel boundaries to the center-based rasterizer of D3D9.</summary>
    public static RawMatrix Orthographic(int width, int height) {
        if (width <= 0 || height <= 0) {
            throw new ArgumentOutOfRangeException(nameof(width));
        }
        return new RawMatrix {
            M11 = 2f / width, M22 = -2f / height, M33 = 1, M44 = 1,
            M41 = -1f - 1f / width, M42 = 1f + 1f / height
        };
    }

    /// <summary>Restores the fixed function pass at every frame, including the first frame after a device reset.</summary>
    public void BeginView(float yScale, float zNear, float zFar) {
        RawMatrix projection = Perspective(Width, Height, yScale, zNear, zFar);
        RawMatrix identity = new RawMatrix { M11 = 1, M22 = 1, M33 = 1, M44 = 1 };
        Device.Clear(ClearFlags.Target | ClearFlags.ZBuffer, new RawColorBGRA(0, 0, 0, 255), 1, 0);
        Device.VertexShader = null;
        Device.PixelShader = null;
        Device.VertexFormat = VertexFormat.Position | VertexFormat.Diffuse | VertexFormat.Texture1;
        Device.SetTransform(TransformState.World, ref identity);
        Device.SetTransform(TransformState.View, ref identity);
        Device.SetTransform(TransformState.Projection, ref projection);
        Device.SetRenderState(RenderState.Lighting, false);
        Device.SetRenderState(RenderState.CullMode, Cull.None);
        Device.SetRenderState(RenderState.ZEnable, true);
        Device.SetRenderState(RenderState.ZFunc, Compare.LessEqual);
        Device.SetRenderState(RenderState.SourceBlend, Blend.One);
        Device.SetRenderState(RenderState.DestinationBlend, Blend.InverseSourceAlpha);
        Device.SetRenderState(RenderState.AlphaTestEnable, false);
        Device.SetRenderState(RenderState.FogEnable, false);
        Device.SetTextureStageState(0, TextureStage.ColorOperation, TextureOperation.Modulate);
        Device.SetTextureStageState(0, TextureStage.ColorArg1, TextureArgument.Texture);
        Device.SetTextureStageState(0, TextureStage.ColorArg2, TextureArgument.Diffuse);
        Device.SetTextureStageState(0, TextureStage.AlphaOperation, TextureOperation.Modulate);
        Device.SetTextureStageState(0, TextureStage.AlphaArg1, TextureArgument.Texture);
        Device.SetTextureStageState(0, TextureStage.AlphaArg2, TextureArgument.Diffuse);
        Device.SetTextureStageState(1, TextureStage.ColorOperation, TextureOperation.Disable);
        Device.SetSamplerState(0, SamplerState.AddressU, TextureAddress.Clamp);
        Device.SetSamplerState(0, SamplerState.AddressV, TextureAddress.Clamp);
        Device.SetSamplerState(0, SamplerState.MinFilter, TextureFilter.Linear);
        Device.SetSamplerState(0, SamplerState.MagFilter, TextureFilter.Linear);
        Device.SetSamplerState(0, SamplerState.MipFilter, TextureFilter.None);
    }

    /// <summary>Switches to a depth-independent canvas pass with straight alpha and unsmoothed pixel-aligned texture regions.</summary>
    public void BeginOverlay() {
        RawMatrix projection = Orthographic(Width, Height);
        Device.SetTransform(TransformState.Projection, ref projection);
        Device.SetRenderState(RenderState.ZEnable, false);
        Device.SetRenderState(RenderState.SourceBlend, Blend.SourceAlpha);
        Device.SetSamplerState(0, SamplerState.MinFilter, TextureFilter.Point);
        Device.SetSamplerState(0, SamplerState.MagFilter, TextureFilter.Point);
    }

    /// <summary>Submits a contiguous batch without retaining a reference to the caller's managed vertex array.</summary>
    public void Draw(Texture texture, DirectX9CanvasVertex[] vertices, int count, bool depthWrite, bool alphaBlend) {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(vertices);
        if (count <= 0 || count % 3 != 0 || count > vertices.Length) {
            throw new ArgumentOutOfRangeException(nameof(count), "Expected a nonempty integral triangle list.");
        }
        Device.SetRenderState(RenderState.ZWriteEnable, depthWrite);
        Device.SetRenderState(RenderState.AlphaBlendEnable, alphaBlend);
        Device.SetTexture(0, texture);
        Device.DrawUserPrimitives(PrimitiveType.TriangleList, 0, count / 3, vertices);
    }

    /// <summary>Breaks the device's last texture reference before the owner retires scene assets.</summary>
    public void Unbind() {
        Device.SetTexture(0, null);
    }
}
