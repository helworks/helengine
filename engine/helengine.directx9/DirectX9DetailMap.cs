namespace helengine.directx9;

/// <summary>Two-UV operation. The optional second base distinguishes mixing from multiplication.</summary>
sealed class DirectX9DetailMap {
    /// <summary>Texture sampled with the auxiliary coordinates.</summary>
    internal readonly DirectX9Texture Factor;
    /// <summary>Second base sampled with the primary coordinates, or null for a product.</summary>
    internal readonly DirectX9Texture Second;
    /// <summary>Selects auxiliary coordinates and wrap addressing for the second base.</summary>
    internal readonly bool SecondUsesFactorUv;
    /// <summary>Multiplier in linear RGB only, leaving the factor's alpha unchanged.</summary>
    internal readonly float Scale;
    /// <summary>Independent repeat factor for the linear alpha lookup. One keeps a single RGBA sample.</summary>
    internal readonly float AlphaScale;
    /// <summary>Use the interpolated scalar for straight alpha blending on product materials.</summary>
    internal readonly bool UseVertexAlpha;

    /// <summary>Validates the gain without initializing graphics hardware.</summary>
    internal static void ValidateScale(float factorScale) {
        if (!float.IsFinite(factorScale) || factorScale < 0)
            throw new ArgumentOutOfRangeException(nameof(factorScale), "Expected a nonnegative finite gain.");
    }

    /// <summary>Borrows validated resources from the player. No per-frame texture conversion is needed.</summary>
    internal DirectX9DetailMap(DirectX9Texture factor, DirectX9Texture second, float factorScale,
        bool secondUsesFactorUv = false, float factorAlphaScale = 1f, bool useVertexAlpha = false) {
        ValidateScale(factorScale);
        if (!(factorAlphaScale > 0 && float.IsFinite(factorAlphaScale)))
            throw new ArgumentOutOfRangeException(nameof(factorAlphaScale));
        if (factorAlphaScale != 1 && second == null)
            throw new ArgumentException("An independent alpha scale is meaningful only when mixing two sources.");
        if (second != null && useVertexAlpha)
            throw new ArgumentException("Vertex alpha is available on product materials only.");
        UseVertexAlpha = useVertexAlpha;
        AlphaScale = factorAlphaScale;
        Factor = factor;
        Second = second;
        Scale = factorScale;
        SecondUsesFactorUv = secondUsesFactorUv;
    }
}
