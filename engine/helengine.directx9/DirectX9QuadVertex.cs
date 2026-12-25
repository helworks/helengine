namespace helengine.directx9;

/// <summary>Transformed screen-space vertex matching the D3D9 XYZRHW diffuse UV layout.</summary>
struct DirectX9QuadVertex {
    /// <summary>Horizontal and vertical pixel coordinates.</summary>
    public float X, Y;
    /// <summary>Depth and reciprocal homogeneous weight.</summary>
    public float Z, W;
    /// <summary>Bitwise packed ARGB tint.</summary>
    public float Color;
    /// <summary>Normalized atlas coordinates.</summary>
    public float U, V;
}
