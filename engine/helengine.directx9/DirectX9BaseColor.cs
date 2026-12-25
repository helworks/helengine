namespace helengine.directx9;

/// <summary>Validated straight RGBA multiplier stored separately from a material's shared textures.</summary>
sealed class DirectX9BaseColor {
    /// <summary>Red multiplier in the inclusive unit range.</summary>
    internal readonly float R;
    /// <summary>Green multiplier in the inclusive unit range.</summary>
    internal readonly float G;
    /// <summary>Blue multiplier in the inclusive unit range.</summary>
    internal readonly float B;
    /// <summary>Opacity multiplier in the inclusive unit range.</summary>
    internal readonly float A;

    /// <summary>Rejects non-finite and out-of-range channels before storing a color.</summary>
    internal DirectX9BaseColor(float r, float g, float b, float a) {
        if (!(r >= 0 && r <= 1 && g >= 0 && g <= 1 && b >= 0 && b <= 1 && a >= 0 && a <= 1))
            throw new ArgumentOutOfRangeException(nameof(r), "Expected finite RGBA channels in [0,1].");
        R = r;
        G = g;
        B = b;
        A = a;
    }
}
