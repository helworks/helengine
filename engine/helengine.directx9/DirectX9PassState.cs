using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Tracks actual values bound within one ordered 3D queue. No material or draw is skipped.</summary>
struct DirectX9PassState {
    /// <summary>Last mesh whose vertex and index buffers were bound together.</summary>
    DirectX9Model Model;
    /// <summary>Resolved diffuse resource, including the Core white texture when untextured.</summary>
    DirectX9Texture Texture;
    /// <summary>Previously issued address policy for both axes.</summary>
    TextureAddress Address;
    /// <summary>Snapshot of fixed-function flags last applied, independent of mutable material references.</summary>
    MaterialCullMode CullMode;
    /// <summary>Depth testing enabled during the previous draw.</summary>
    bool TestDepth;
    /// <summary>Depth writes enabled during the previous draw.</summary>
    bool WriteDepth;
    /// <summary>Blend policy last applied to the destination.</summary>
    MaterialBlendMode BlendMode;
    /// <summary>Consecutive uses of the same material need only one mode lookup.</summary>
    RuntimeMaterial LastMaterial;
    /// <summary>Current extension state, null for ordinary Core draws.</summary>
    DirectX9MaterialMode Mode;
    /// <summary>Whether the last material bypassed directional lighting.</summary>
    bool Unlit;
    /// <summary>Last explicitly authored multiplier; null selects white.</summary>
    DirectX9BaseColor Tint;
    /// <summary>Whether the current range has an explicit color multiplier.</summary>
    internal readonly bool Tinted => Tint != null;

    /// <summary>Restore all nonstandard state before the overlay and next camera.</summary>
    internal void EndMaterials(Device device) {
        if (Mode != null) SetMode(device, null);
    }

    /// <summary>Issue only changes, including constant factor transitions between two emissive materials.</summary>
    void SetMode(Device device, DirectX9MaterialMode next) {
        var before = Mode ?? DirectX9MaterialMode.Ordinary;
        var after = next ?? DirectX9MaterialMode.Ordinary;
        if (before.Test != after.Test) device.SetRenderState(RenderState.AlphaTestEnable, after.Test);
        if (before.Source != after.Source) device.SetRenderState(RenderState.SourceBlend, after.Source);
        if (before.Destination != after.Destination) device.SetRenderState(RenderState.DestinationBlend, after.Destination);
        if (before.Factor != after.Factor) device.SetRenderState(RenderState.BlendFactor, after.Factor);
        if (before.Channels != after.Channels) device.SetRenderState(RenderState.ColorWriteEnable, (int)after.Channels);
        Mode = next;
    }

    /// <summary>Binds stable handles on changes, even when poses update the same vertex buffer in place.</summary>
    internal void BindModel(Device device, DirectX9Model model) {
        if (ReferenceEquals(Model, model)) return;
        device.SetStreamSource(0, model.VertexBuffer, 0, DirectX9Model.Stride);
        device.Indices = model.IndexBuffer;
        Model = model;
    }

    /// <summary>Reads mutable material values before each draw and issues only the required state transitions.</summary>
    internal void BindMaterial(Device device, RuntimeMaterial material, DirectX9Texture texture, RuntimeTexture white, float[] register,
        System.Runtime.CompilerServices.ConditionalWeakTable<RuntimeMaterial, DirectX9MaterialMode> modes, DirectX9DetailPipeline detail,
        System.Runtime.CompilerServices.ConditionalWeakTable<RuntimeMaterial, DirectX9BaseColor> colors) {
        bool first = Texture == null;
        bool changedTint = false;
        if (!ReferenceEquals(LastMaterial, material)) {
            DirectX9MaterialMode next = null;
            modes?.TryGetValue(material, out next);
            if (!ReferenceEquals(Mode, next)) SetMode(device, next);
            DirectX9BaseColor color = null;
            colors?.TryGetValue(material, out color);
            changedTint = !ReferenceEquals(color, Tint);
            Tint = color;
            LastMaterial = material;
        }
        var address = material.TextureSampling == MaterialTextureSampling.ClampAnisotropic16 ? TextureAddress.Clamp : TextureAddress.Wrap;
        if (first || Address != address) {
            device.SetSamplerState(0, SamplerState.AddressU, address);
            device.SetSamplerState(0, SamplerState.AddressV, address);
            Address = address;
        }
        detail?.Bind(Model, Mode?.Detail, texture, address);
        texture ??= (DirectX9Texture)white;
        var state = material.RenderState;
        if (first || CullMode != state.CullMode) {
            device.SetRenderState(RenderState.CullMode, (int)(state.CullMode switch {
                MaterialCullMode.None => Cull.None,
                // Core's Direct3D front faces are counterclockwise. D3D9 names the rejected winding.
                MaterialCullMode.Back => Cull.Clockwise,
                MaterialCullMode.Front => Cull.Counterclockwise,
                _ => throw new NotSupportedException(state.CullMode.ToString())
            }));
            CullMode = state.CullMode;
        }
        if (first || TestDepth != state.DepthTestEnabled) {
            device.SetRenderState(RenderState.ZEnable, state.DepthTestEnabled);
            TestDepth = state.DepthTestEnabled;
        }
        if (first || WriteDepth != state.DepthWriteEnabled) {
            device.SetRenderState(RenderState.ZWriteEnable, state.DepthWriteEnabled);
            WriteDepth = state.DepthWriteEnabled;
        }
        if (first || BlendMode != state.BlendMode) {
            device.SetRenderState(RenderState.AlphaBlendEnable, state.BlendMode == MaterialBlendMode.AlphaBlend);
            BlendMode = state.BlendMode;
        }
        bool unlit = material.LightingModel == RuntimeMaterialLightingModel.Unlit;
        if (first || changedTint || Unlit != unlit) {
            register[0] = Tint?.R ?? 1;
            register[1] = Tint?.G ?? 1;
            register[2] = Tint?.B ?? 1;
            register[3] = Tint?.A ?? 1;
            register[4] = unlit ? 1 : 0;
            device.SetPixelShaderConstant(19, register);
            Unlit = unlit;
        }
        if (!ReferenceEquals(Texture, texture)) {
            device.SetTexture(0, texture.Resource);
            Texture = texture;
        }
    }
}
