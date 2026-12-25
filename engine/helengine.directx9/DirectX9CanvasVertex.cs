using System.Runtime.InteropServices;

namespace helengine.directx9;

/// <summary>Texture coordinates, an ARGB diffuse color and a position in view space or canvas pixels.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DirectX9CanvasVertex {
    /// <summary>Horizontal coordinate, increasing to the right.</summary>
    public readonly float X;
    /// <summary>Vertical coordinate, increasing upwards in the camera and downwards in a canvas.</summary>
    public readonly float Y;
    /// <summary>Positive distance along the forward camera axis, or normalized depth when drawing the canvas.</summary>
    public readonly float Z;
    /// <summary>Packed ARGB multiplier in the native D3DCOLOR layout.</summary>
    public readonly int Diffuse;
    /// <summary>Normalized horizontal texture coordinate.</summary>
    public readonly float U;
    /// <summary>Normalized vertical texture coordinate.</summary>
    public readonly float V;

    /// <summary>Assigns the fields in the exact order required by the fixed function vertex format.</summary>
    public DirectX9CanvasVertex(float x, float y, float z, int diffuse, float u, float v) {
        X = x;
        Y = y;
        Z = z;
        Diffuse = diffuse;
        U = u;
        V = v;
    }
}
