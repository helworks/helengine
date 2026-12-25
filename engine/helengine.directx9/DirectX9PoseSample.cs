namespace helengine.directx9;

/// <summary>Packed local vertex stream and original bounds for one immutable animation sample.</summary>
sealed class DirectX9PoseSample {
    /// <summary>Owned CPU copy uploaded when this sample becomes resident again.</summary>
    internal readonly float[] Vertices;
    /// <summary>Minimum source-space corner restored with the sample.</summary>
    internal readonly float3 Minimum;
    /// <summary>Maximum source-space corner restored with the sample.</summary>
    internal readonly float3 Maximum;

    /// <summary>Keeps the already packed stream and its bounds without another allocation or conversion.</summary>
    internal DirectX9PoseSample(float[] vertices, float3 minimum, float3 maximum) {
        Vertices = vertices;
        Minimum = minimum;
        Maximum = maximum;
    }
}
