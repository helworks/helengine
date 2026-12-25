using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Consumes Core's ordered 2D command list after each camera's 3D pass.</summary>
public sealed class DirectX9Renderer2D : RenderManager2D {
    /// <summary>Shared layout, font and glyph reuse logic in Core.</summary>
    readonly RenderCommandListBuilder2D Builder = new();
    /// <summary>Single borrowed window for this renderer.</summary>
    readonly DirectX9Surface Surface;
    /// <summary>Two independent triangles per quad in painter order, with a bounded staging area.</summary>
    readonly DirectX9QuadVertex[] Vertices = new DirectX9QuadVertex[256 * 6];
    /// <summary>Only adjacent commands sharing the same texture can be merged.</summary>
    RuntimeTexture PendingTexture;
    /// <summary>Number of vertices currently staged for this texture.</summary>
    int VertexCount;

    /// <summary>Binds the overlay to the same device as the 3D passes.</summary>
    internal DirectX9Renderer2D(DirectX9Surface surface) { Surface = surface; }

    /// <summary>Number of completed overlay batches over the lifetime of this renderer.</summary>
    public long Batches { get; private set; }

    /// <summary>Counts atlas glyphs submitted to D3D9 across frames.</summary>
    public long Glyphs { get; private set; }

    /// <summary>Creates a GPU texture from CPU RGBA8 pixels.</summary>
    public override RuntimeTexture BuildTextureFromRaw(TextureAsset asset) => new DirectX9Texture(Surface, asset);

    /// <summary>Copies a strided RGBA8 subregion to GPU storage.</summary>
    protected override void UpdateTextureRegionCore(RuntimeTexture texture, int x, int y, int width, int height, byte[] pixels, int stride) =>
        DirectX9Surface.Update(((DirectX9Texture)texture).Resource, pixels, x, y, width, height, stride);

    /// <summary>Requires ordered queues for clip and glyph state.</summary>
    public override void DrawSprite(ISpriteDrawable2D sprite) => throw new NotSupportedException("Use camera queue.");
    /// <summary>Requires ordered queues for font layout.</summary>
    public override void DrawText(ITextDrawable2D text) => throw new NotSupportedException("Use camera queue.");
    /// <summary>Requires ordered queues to respect panel depth order.</summary>
    public override void DrawRoundedRect(IRoundedRectDrawable2D rect) => throw new NotSupportedException("Use camera queue.");

    /// <summary>Sets pretransformed screen coordinates and submits the Core HUD in painter order.</summary>
    internal void Overlay(IRenderQueue2D queue) {
        if (queue.Count == 0) return;
        Builder.SystemTextBackend = SystemTextBackend;
        var list = Builder.Build(queue);
        var device = Surface.Device;
        device.VertexShader = null;
        device.PixelShader = null;
        device.VertexFormat = VertexFormat.PositionRhw | VertexFormat.Diffuse | VertexFormat.Texture1;
        device.SetRenderState(RenderState.CullMode, Cull.None);
        device.SetRenderState(RenderState.Lighting, false);
        device.SetRenderState(RenderState.ZEnable, false);
        device.SetRenderState(RenderState.ZWriteEnable, false);
        device.SetRenderState(RenderState.AlphaBlendEnable, true);
        device.SetSamplerState(0, SamplerState.AddressU, TextureAddress.Clamp);
        device.SetSamplerState(0, SamplerState.AddressV, TextureAddress.Clamp);
        device.SetTextureStageState(0, TextureStage.AlphaOperation, TextureOperation.Modulate);
        device.SetTextureStageState(0, TextureStage.AlphaArg1, TextureArgument.Texture);
        device.SetTextureStageState(0, TextureStage.AlphaArg2, TextureArgument.Diffuse);
        for (int i = 0; i < list.Count; ++i) {
            switch (list.GetCommandType(i)) {
                case RenderCommand2DType.RoundedRect:
                    int r = list.GetRoundedRectPayloadIndex(i);
                    var bounds = list.GetRoundedRectBounds(r);
                    var color = list.GetRoundedRectFillColor(r);
                    int radius = (int)MathF.Min((float)list.GetRoundedRectRadius(r), MathF.Min((float)bounds.Z, (float)bounds.W) / 2);
                    if ((float)list.GetRoundedRectBorderThickness(r) != 0) throw new NotSupportedException("Panel border.");
                    Quad(PixelTexture, new float4(bounds.X, bounds.Y + radius, bounds.Z, bounds.W - 2 * radius), default, color);
                    for (int y = 0; y < radius; y++) {
                        float dy = radius - y - .5f;
                        float margin = radius - MathF.Sqrt(radius * radius - dy * dy);
                        Quad(PixelTexture, new float4(bounds.X + margin, bounds.Y + y, bounds.Z - 2 * margin, 1), default, color);
                        Quad(PixelTexture, new float4(bounds.X + margin, bounds.Y + bounds.W - 1 - y, bounds.Z - 2 * margin, 1), default, color);
                    }
                    break;
                case RenderCommand2DType.GlyphQuad:
                    int g = list.GetGlyphQuadPayloadIndex(i);
                    Quad(list.GetGlyphQuadTexture(g), list.GetGlyphQuadBounds(g), list.GetGlyphQuadSourceRect(g), list.GetGlyphQuadColor(g));
                    Glyphs++;
                    break;
                case RenderCommand2DType.TexturedQuad:
                    int q = list.GetTexturedQuadPayloadIndex(i);
                    if ((float)list.GetTexturedQuadRotation(q) != 0) throw new NotSupportedException("Sprite rotation.");
                    Quad(list.GetTexturedQuadTexture(q), list.GetTexturedQuadBounds(q), list.GetTexturedQuadSourceRect(q), list.GetTexturedQuadColor(q));
                    break;
                default: throw new NotSupportedException(list.GetCommandType(i).ToString());
            }
        }
        Flush();
    }

    /// <summary>Uses D3D9 pixel centers and normalized source rectangles from the font atlas.</summary>
    void Quad(RuntimeTexture atlas, float4 bounds, float4 uv, byte4 color) {
        if (VertexCount == Vertices.Length || !ReferenceEquals(atlas, PendingTexture)) Flush();
        PendingTexture = atlas;
        for (int i = 0; i < 4; ++i) {
            int x = i & 1, y = i >> 1;
            ref var vertex = ref Vertices[VertexCount + (i == 3 ? 5 : i)];
            vertex.X = (float)bounds.X + x * (float)bounds.Z - .5f;
            vertex.Y = (float)bounds.Y + y * (float)bounds.W - .5f;
            vertex.Z = 0;
            vertex.W = 1;
            vertex.Color = BitConverter.Int32BitsToSingle(color.W << 24 | color.X << 16 | color.Y << 8 | color.Z);
            vertex.U = (float)uv.X + x * (float)uv.Z;
            vertex.V = (float)uv.Y + y * (float)uv.W;
        }
        Vertices[VertexCount + 3] = Vertices[VertexCount + 2];
        Vertices[VertexCount + 4] = Vertices[VertexCount + 1];
        VertexCount += 6;
    }

    /// <summary>Commits an ordered run without retaining the borrowed atlas across cameras.</summary>
    void Flush() {
        if (VertexCount == 0) return;
        Surface.Device.SetTexture(0, ((DirectX9Texture)PendingTexture).Resource);
        Surface.Device.DrawUserPrimitives(PrimitiveType.TriangleList, 0, VertexCount / 3, Vertices);
        VertexCount = 0;
        PendingTexture = null;
        Batches++;
    }

    /// <summary>Releases cached glyph runs before the device is retired.</summary>
    public override void Dispose() {
        Builder.Dispose();
        base.Dispose();
    }
}
