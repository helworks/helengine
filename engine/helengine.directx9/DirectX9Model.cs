using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Indexed triangle data retained across device resets and actor pose uploads.</summary>
public sealed class DirectX9Model : RuntimeModel {
    /// <summary>XYZ position, XYZ normal and one UV pair per vertex.</summary>
    internal const int Stride = 8 * sizeof(float);
    /// <summary>Staging array reused for an animated mesh.</summary>
    readonly float[] Vertices;

    /// <summary>Copies and validates raw model data while the caller owns the source asset.</summary>
    internal DirectX9Model(Device device, ModelAsset source) {
        OwnerDevice = device;
        Count = source.Positions.Length;
        if (Count == 0) throw new InvalidDataException("Empty model.");
        uint[] indices = source.Indices32 is { Length: > 0 } ? source.Indices32 :
            Array.ConvertAll(source.Indices16, index => (uint)index);
        if (indices.Length == 0 || indices.Any(index => index >= Count))
            throw new InvalidDataException("Invalid triangle index.");
        SetSubmeshes(Array.ConvertAll(source.Submeshes, part => {
            if (part.IndexStart < 0 || part.IndexCount < 0 || part.IndexCount % 3 != 0 ||
                part.IndexStart > indices.Length - part.IndexCount)
                throw new InvalidDataException("Invalid triangle range.");
            return new RuntimeSubmesh {
                IndexStart = part.IndexStart, IndexCount = part.IndexCount, MaterialSlotName = part.MaterialSlotName
            };
        }));
        Vertices = new float[checked(Count * 8)];
        try {
            IndexBuffer = new IndexBuffer(device, checked(indices.Length * 4), Usage.WriteOnly, Pool.Managed, false);
            using (var data = IndexBuffer.Lock(0, 0, LockFlags.None)) {
                try { data.WriteRange(indices); }
                finally { IndexBuffer.Unlock(); }
            }
            VertexBuffer = new VertexBuffer(device, checked(Count * Stride), Usage.WriteOnly,
                VertexFormat.Position | VertexFormat.Normal | VertexFormat.Texture1, Pool.Managed);
            if (!TryUpdateSkinnedVertices(source)) throw new InvalidDataException("Invalid vertex channels.");
            StaticMin = source.BoundsMin;
            StaticMax = source.BoundsMax;
            StaticBoundsValid = DirectX9Frustum.ValidBounds(source);
        } catch {
            Dispose();
            throw;
        }
    }

    /// <summary>Creation-time bounds cannot follow mutable external changes to RuntimeModel.SetBounds.</summary>
    internal float3 StaticMin { get; }
    /// <summary>Maximum corner used only for a certified static vertex set.</summary>
    internal float3 StaticMax { get; }
    /// <summary>Disabled permanently after a pose upload, even when bounds happen to match.</summary>
    internal bool StaticBoundsValid { get; private set; }

    /// <summary>Original device borrowed to reject cross-device installation.</summary>
    internal Device OwnerDevice { get; }
    /// <summary>Independent UV stream, present only on explicitly configured models.</summary>
    internal VertexBuffer DetailBuffer { get; private set; }
    /// <summary>Two single-precision components. This stride is independent of the packed pose.</summary>
    internal const int DetailStride = 2 * sizeof(float);
    /// <summary>Optional scalar immediately following both coordinates in the second stream.</summary>
    internal bool HasVertexAlpha { get; private set; }
    /// <summary>All submeshes advance by this stride, including opaque draws that ignore the scalar.</summary>
    internal int DetailStreamStride => HasVertexAlpha ? DetailStride + sizeof(float) : DetailStride;

    /// <summary>Validates and copies an auxiliary channel without altering the original vertex layout.</summary>
    internal static float[] PackDetail(int count, float2[] coordinates, float[] vertexAlpha = null) {
        ArgumentNullException.ThrowIfNull(coordinates);
        if (count <= 0 || coordinates.Length != count)
            throw new ArgumentException("Expected one auxiliary UV pair per vertex.", nameof(coordinates));
        if (vertexAlpha != null && count != vertexAlpha.Length)
            throw new ArgumentException("Expected one scalar per vertex.", nameof(vertexAlpha));
        int stride = vertexAlpha == null ? 2 : 3;
        var packed = new float[checked(count * stride)];
        for (int i = 0; i < count; ++i) {
            float u = (float)coordinates[i].X, v = (float)coordinates[i].Y;
            if (!float.IsFinite(u) || !float.IsFinite(v))
                throw new ArgumentException("Non-finite auxiliary UV.", nameof(coordinates));
            packed[i*stride] = u;
            packed[i*stride+1] = v;
            if (vertexAlpha != null) {
                float a = vertexAlpha[i];
                if (!(a >= 0 && a <= 1))
                    throw new ArgumentOutOfRangeException(nameof(vertexAlpha), "Expected alpha in [0,1].");
                packed[i*stride+2] = a;
            }
        }
        return packed;
    }

    /// <summary>Replaces only the managed auxiliary buffer after successful validation and upload.</summary>
    internal void InstallDetail(float2[] coordinates, float[] vertexAlpha = null) {
        ObjectDisposedException.ThrowIf(VertexBuffer.IsDisposed, this);
        float[] packed = PackDetail(Count, coordinates, vertexAlpha);
        var next = new VertexBuffer(OwnerDevice, checked(packed.Length * sizeof(float)), Usage.WriteOnly, VertexFormat.None, Pool.Managed);
        try {
            using var data = next.Lock(0, 0, LockFlags.None);
            try { data.WriteRange(packed); }
            finally { next.Unlock(); }
        } catch {
            next.Dispose();
            throw;
        }
        DetailBuffer?.Dispose();
        DetailBuffer = next;
        HasVertexAlpha = vertexAlpha != null;
    }

    /// <summary>Vertex buffer borrowed for stream binding and identity checks.</summary>
    public VertexBuffer VertexBuffer { get; }
    /// <summary>Stable 32-bit index buffer shared by all parts of this model.</summary>
    public IndexBuffer IndexBuffer { get; }
    /// <summary>Vertex count supplied to indexed draw calls.</summary>
    internal int Count { get; }

    /// <summary>Updates positions, normals and UVs while keeping the topology and GPU buffers alive.</summary>
    public override bool TryUpdateSkinnedVertices(ModelAsset source) {
        if (source.Positions.Length != Count || source.Normals.Length != Count ||
            (source.TexCoords is { Length: > 0 } && source.TexCoords.Length != Count)) return false;
        for (int i = 0, j = 0; i < Count; i++) {
            var p = source.Positions[i];
            var n = source.Normals[i];
            float2 uv = source.TexCoords is { Length: > 0 } ? source.TexCoords[i] : default;
            Vertices[j++] = (float)p.X;
            Vertices[j++] = (float)p.Y;
            Vertices[j++] = (float)p.Z;
            Vertices[j++] = (float)n.X;
            Vertices[j++] = (float)n.Y;
            Vertices[j++] = (float)n.Z;
            Vertices[j++] = (float)uv.X;
            Vertices[j++] = (float)uv.Y;
        }
        Upload(Vertices, source.BoundsMin, source.BoundsMax);
        return true;
    }

    /// <summary>Tracks successful uploads, including those from another animation source.</summary>
    internal ulong Revision { get; private set; }

    /// <summary>Copies staging data immediately after sampling a new immutable clip key.</summary>
    internal void CopySample(float[] storage) => Vertices.CopyTo(storage, 0);

    /// <summary>Restores the exact packed stream and bounds without reallocating a device buffer.</summary>
    internal void Upload(float[] packed, float3 min, float3 max) {
        if (packed.Length != Vertices.Length) throw new ArgumentException("Pose vertex count changed.");
        ObjectDisposedException.ThrowIf(VertexBuffer.IsDisposed, this);
        StaticBoundsValid = false;
        using var data = VertexBuffer.Lock(0, 0, LockFlags.None);
        try { data.WriteRange(packed); }
        finally { VertexBuffer.Unlock(); }
        SetBounds(min, max);
        Revision++;
    }

    /// <summary>Releases all owned GPU buffers and Core draw ranges.</summary>
    public override void Dispose() {
        DetailBuffer?.Dispose();
        IndexBuffer?.Dispose();
        VertexBuffer?.Dispose();
        base.Dispose();
    }
}
