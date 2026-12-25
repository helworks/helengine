namespace helengine.directx9;

/// <summary>
/// Reuses integer samples of one immutable local-space clip on one Direct3D 9 model.
/// The sampler must depend only on the requested key. Keep world motion outside it.
/// Call from the render thread. A changed rig or a changed clip needs a fresh cache.
/// </summary>
public sealed class DirectX9PoseCache {
    /// <summary>Model owning the single resident vertex buffer.</summary>
    readonly DirectX9Model Model;
    /// <summary>Samples the source only when no packed copy exists.</summary>
    readonly Func<int, ModelAsset> Sampler;
    /// <summary>Cached entries keyed by the source clip index.</summary>
    readonly Dictionary<int, DirectX9PoseSample> Frames = new();
    /// <summary>Valid range of the immutable source clip.</summary>
    readonly int Length;
    /// <summary>Maximum number of packed streams, excluding the model's own staging array.</summary>
    readonly int Capacity;
    /// <summary>Optional preallocated buffers. Only the render thread writes them, once per distinct key.</summary>
    float[][] Reserved;
    /// <summary>Stream currently on the device, or -1 before the first call.</summary>
    int Current = -1;
    /// <summary>Detects uploads made outside this cache.</summary>
    ulong Revision;

    /// <summary>Creates a bounded, lazy cache. A zero byte budget permits consecutive reuse only.</summary>
    public DirectX9PoseCache(DirectX9Model model, int frameCount, long byteBudget, Func<int, ModelAsset> sampler) {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(sampler);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfNegative(byteBudget);
        Model = model;
        Length = frameCount;
        Capacity = (int)Math.Min(frameCount, byteBudget / ((long)model.Count * DirectX9Model.Stride));
        Sampler = sampler;
    }

    /// <summary>Allocates the bounded working set during loading, before the first measured frame.</summary>
    public void Reserve() {
        if (Reserved != null) return;
        if (Frames.Count != 0) throw new InvalidOperationException("Reserve before evaluating a pose.");
        Frames.EnsureCapacity(Capacity);
        var slots = new float[Capacity][];
        for (int i = 0; i < slots.Length; i++)
            slots[i] = GC.AllocateUninitializedArray<float>(checked(Model.Count * (DirectX9Model.Stride / sizeof(float))));
        Reserved = slots;
    }

    /// <summary>Total packed bytes allocated on the CPU, excluding object metadata.</summary>
    public long Bytes => (long)(Reserved?.Length ?? Frames.Count) * Model.Count * DirectX9Model.Stride;
    /// <summary>Bytes currently containing initialized local-space samples.</summary>
    public long UsedBytes => (long)Frames.Count * Model.Count * DirectX9Model.Stride;
    /// <summary>Samples evaluated by the engine animation API.</summary>
    public int Evaluated { get; private set; }
    /// <summary>Transfers from an already packed local pose.</summary>
    public int Restored { get; private set; }
    /// <summary>Calls served without touching the vertex buffer.</summary>
    public int Resident { get; private set; }

    /// <summary>Ensures the requested sample is resident. The same key can have different world transforms.</summary>
    public void Apply(int key) {
        if ((uint)key >= (uint)Length) throw new ArgumentOutOfRangeException(nameof(key));
        ObjectDisposedException.ThrowIf(Model.VertexBuffer.IsDisposed, Model);
        if (Current == key && Revision == Model.Revision) {
            Resident++;
            return;
        }
        if (Frames.TryGetValue(key, out var sample)) {
            Model.Upload(sample.Vertices, sample.Minimum, sample.Maximum);
            Restored++;
        } else {
            var raw = Sampler(key);
            if (!Model.TryUpdateSkinnedVertices(raw)) throw new InvalidDataException("Invalid animation sample.");
            if (Frames.Count < Capacity) {
                var slot = Reserved == null
                    ? GC.AllocateUninitializedArray<float>(checked(Model.Count * (DirectX9Model.Stride / sizeof(float))))
                    : Reserved[Frames.Count];
                Model.CopySample(slot);
                Frames.Add(key, new DirectX9PoseSample(slot, raw.BoundsMin, raw.BoundsMax));
            }
            Evaluated++;
        }
        Current = key;
        Revision = Model.Revision;
    }
}
