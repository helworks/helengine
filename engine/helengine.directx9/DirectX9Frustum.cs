[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("helengine.directx9.tests")]

namespace helengine.directx9;

/// <summary>Conservative per-camera rejection of verified local bounds before D3D9 state submission.</summary>
static class DirectX9Frustum {
    /// <summary>Check imported bounds against the entire vertex stream once, before caching a static model.</summary>
    internal static bool ValidBounds(ModelAsset source) {
        if (source == null || source.Positions == null || source.Positions.Length < 3 ||
            source.Normals == null || source.Normals.Length != source.Positions.Length ||
            source.Submeshes == null || source.Submeshes.Length == 0 ||
            !(source.Indices16 is {Length: >= 3} || source.Indices32 is {Length: >= 3}) ||
            !Ordered(source.BoundsMin, source.BoundsMax)) return false;
        var min = source.BoundsMin;
        var max = source.BoundsMax;
        foreach (var p in source.Positions) {
            if (!(min.X <= p.X && p.X <= max.X && min.Y <= p.Y && p.Y <= max.Y &&
                  min.Z <= p.Z && p.Z <= max.Z)) return false;
        }
        return true;
    }

    /// <summary>Permit flat surfaces but reject absent, inverted or non-finite bounds at GPU precision.</summary>
    static bool Ordered(float3 min, float3 max) {
        return min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z &&
            (min.X < max.X || min.Y < max.Y || min.Z < max.Z) &&
            float.IsFinite((float)min.X) && float.IsFinite((float)min.Y) && float.IsFinite((float)min.Z) &&
            float.IsFinite((float)max.X) && float.IsFinite((float)max.Y) && float.IsFinite((float)max.Z);
    }

    /// <summary>Largest absolute register value in a row, propagating non-finite input.</summary>
    static float Peak(float x, float y, float z, float w) {
        return MathF.Max(MathF.Max(MathF.Abs(x), MathF.Abs(y)), MathF.Max(MathF.Abs(z), MathF.Abs(w)));
    }

    /// <summary>Bound each transformed component even when large translations cancel in the clip matrix.</summary>
    static float Magnitude(in float4x4 m, float x, float y, float z) {
        return x * Peak((float)m.M11, (float)m.M12, (float)m.M13, (float)m.M14)
            + y * Peak((float)m.M21, (float)m.M22, (float)m.M23, (float)m.M24)
            + z * Peak((float)m.M31, (float)m.M32, (float)m.M33, (float)m.M34)
            + Peak((float)m.M41, (float)m.M42, (float)m.M43, (float)m.M44);
    }

    /// <summary>Only reject when the box corner furthest inside this half-space still lies strictly outside.</summary>
    static bool Excluded(float3 min, float3 max, float a, float b, float c, float d, float margin) {
        float best = a * (float)(a < 0 ? min.X : max.X) + b * (float)(b < 0 ? min.Y : max.Y)
            + c * (float)(c < 0 ? min.Z : max.Z) + d;
        return float.IsFinite(best) && best < -margin;
    }

    /// <summary>Use the actual row-vector shader transforms. D3D clips x,y to ±w and z to [0,w].</summary>
    internal static bool Outside(in float4x4 world, in float4x4 vp, float3 min, float3 max) {
        if (!Ordered(min, max) || world.M14 != 0 || world.M24 != 0 || world.M34 != 0 || world.M44 != 1) return false;
        float size = Magnitude(world, MathF.Max(MathF.Abs((float)min.X), MathF.Abs((float)max.X)),
            MathF.Max(MathF.Abs((float)min.Y), MathF.Abs((float)max.Y)),
            MathF.Max(MathF.Abs((float)min.Z), MathF.Abs((float)max.Z)));
        // Leave 64 single-precision epsilons of the absolute product bound for the two
        // shader products, CPU reassociation and plane subtraction. Keep all uncertain cases.
        float bound = Magnitude(vp, size, size, size);
        if (!float.IsFinite(bound) || bound > float.MaxValue / 4f) return false;
        float margin = MathF.Max(1f, bound) * (64f / 8388608f);
        var w = world;
        var v = vp;
        float4x4.Multiply(ref w, ref v, out var m);
        return Excluded(min, max, (float)(m.M14 + m.M11), (float)(m.M24 + m.M21), (float)(m.M34 + m.M31), (float)(m.M44 + m.M41), margin)
            || Excluded(min, max, (float)(m.M14 - m.M11), (float)(m.M24 - m.M21), (float)(m.M34 - m.M31), (float)(m.M44 - m.M41), margin)
            || Excluded(min, max, (float)(m.M14 + m.M12), (float)(m.M24 + m.M22), (float)(m.M34 + m.M32), (float)(m.M44 + m.M42), margin)
            || Excluded(min, max, (float)(m.M14 - m.M12), (float)(m.M24 - m.M22), (float)(m.M34 - m.M32), (float)(m.M44 - m.M42), margin)
            || Excluded(min, max, (float)m.M13, (float)m.M23, (float)m.M33, (float)m.M43, margin)
            || Excluded(min, max, (float)(m.M14 - m.M13), (float)(m.M24 - m.M23), (float)(m.M34 - m.M33), (float)(m.M44 - m.M43), margin);
    }
}
