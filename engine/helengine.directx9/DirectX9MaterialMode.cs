using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Immutable D3D9 settings supplementing the shared Core material state in this player.</summary>
sealed class DirectX9MaterialMode {
    /// <summary>Original alpha factors and full RGBA writes for regular opaque and blended draws.</summary>
    internal static readonly DirectX9MaterialMode Ordinary = new(false, Blend.SourceAlpha, Blend.InverseSourceAlpha);
    /// <summary>Depth-writing cutout with the same default factors as opaque materials.</summary>
    internal static readonly DirectX9MaterialMode Mask = new(true, Blend.SourceAlpha, Blend.InverseSourceAlpha);
    /// <summary>Multiplies destination RGB by source RGB.</summary>
    internal static readonly DirectX9MaterialMode Transmission = new(false, Blend.Zero, Blend.SourceColor);
    /// <summary>Emits the source over the unattenuated destination without requiring constant blending.</summary>
    static readonly DirectX9MaterialMode Additive = new(false, Blend.One, Blend.One);

    /// <summary>Optional opaque detail layer. Its textures are borrowed from the material owner.</summary>
    internal DirectX9DetailMap Detail { get; private init; }

    /// <summary>Keeps conventional factors while selecting the dedicated opaque shader.</summary>
    internal static DirectX9MaterialMode WithDetail(DirectX9DetailMap map) =>
        new(false, Blend.SourceAlpha, Blend.InverseSourceAlpha) { Detail = map };

    /// <summary>Reject alpha below the reference value before writing depth.</summary>
    internal readonly bool Test;
    /// <summary>Blend factor for the incoming fragment.</summary>
    internal readonly Blend Source;
    /// <summary>Blend factor for the existing render target content.</summary>
    internal readonly Blend Destination;
    /// <summary>Packed ARGB, with white as the D3D9 default.</summary>
    internal readonly int Factor;
    /// <summary>Keep destination alpha for transmission and emission, including the additive case.</summary>
    internal readonly ColorWriteEnable Channels;

    /// <summary>Only the source-alpha and opaque paths write alpha in the local renderer.</summary>
    DirectX9MaterialMode(bool test, Blend source, Blend destination, int factor = -1) {
        Test = test;
        Source = source;
        Destination = destination;
        Factor = factor;
        Channels = ColorWriteEnable.Red | ColorWriteEnable.Green | ColorWriteEnable.Blue;
        if (source == Blend.SourceAlpha) Channels |= ColorWriteEnable.Alpha;
    }

    /// <summary>Encodes a constant per-channel destination gain. White also works without BLENDFACTOR support.</summary>
    internal static DirectX9MaterialMode Emission(byte red, byte green, byte blue) {
        int factor = unchecked((int)0xff000000) | (red << 16) | (green << 8) | blue;
        return factor == -1 ? Additive : new DirectX9MaterialMode(false, Blend.One, Blend.BlendFactor, factor);
    }

    /// <summary>Checks the selected HAL once at material setup and fails explicitly before changing the material.</summary>
    internal void RequireSupport(in Capabilities caps) {
        if (Detail != null) {
            if (caps.MaxStreams < 2 || caps.MaxStreamStride < DirectX9Model.Stride)
                throw new NotSupportedException("Two D3D9 vertex streams are required for detail UVs.");
            return;
        }
        if (Test) {
            // AlpaCompareCaps is the spelling in SharpDX 4.0.1.
            if ((caps.AlpaCompareCaps & CompareCaps.GreaterEqual) == 0)
                throw new NotSupportedException("D3D9 GREATER_EQUAL alpha test is required for binary masks.");
            return;
        }
        var src = Source == Blend.Zero ? BlendCaps.Zero : BlendCaps.One;
        var dst = Destination switch {
            Blend.SourceColor => BlendCaps.SourceColor,
            Blend.One => BlendCaps.One,
            Blend.BlendFactor => BlendCaps.BlendFactor,
            _ => throw new InvalidOperationException("Unexpected destination blend factor.")
        };
        if ((caps.PrimitiveMiscCaps & PrimitiveMiscCaps.ColorWriteEnable) == 0 ||
            (caps.SourceBlendCaps & src) == 0 || (caps.DestinationBlendCaps & dst) == 0)
            throw new NotSupportedException($"D3D9 RGB write mask and blend factors {Source}, {Destination} required.");
    }
}
