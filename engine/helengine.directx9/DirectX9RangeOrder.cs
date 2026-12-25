namespace helengine.directx9;

/// <summary>Reusable transparent submesh queue for one D3D9 camera. Opaque slots stay in registration order.</summary>
sealed partial class DirectX9RangeOrder {
    /// <summary>Capacity follows the busiest camera. Clear releases references without shrinking storage.</summary>
    readonly List<Range> Pending = new();
    /// <summary>Bind once so sorting the same scene does not allocate a delegate on every frame.</summary>
    readonly Comparison<Range> CompareRanges;
    /// <summary>World-space camera forward vector for the current sort.</summary>
    float3 Forward;
    /// <summary>Camera position for planar depth on the central ray.</summary>
    float3 Eye;

    /// <summary>Cache the stable Core comparison callback for this renderer.</summary>
    internal DirectX9RangeOrder() {
        CompareRanges = Compare;
    }

    /// <summary>Ranges awaiting submission in this camera.</summary>
    internal int Count => Pending.Count;
    /// <summary>Allocated range slots available without another resize.</summary>
    internal int Capacity => Pending.Capacity;
    /// <summary>Number of list growths since renderer construction.</summary>
    internal int Growths { get; private set; }
    /// <summary>Maximum transparent range count observed in one camera.</summary>
    internal int Peak { get; private set; }
    /// <summary>Cameras with at least two ranges requiring comparison.</summary>
    internal long Sorts { get; private set; }
    /// <summary>Range at the given position in the current camera's draw order.</summary>
    internal Range this[int index] => Pending[index];

    /// <summary>Defer only the nonempty blended slot. Masks and opaque slots of the same model stay in the depth pass.</summary>
    internal bool Defer(IDrawable3D drawable, int index, RuntimeMaterial material) {
        if (material.RenderState.BlendMode != MaterialBlendMode.AlphaBlend) return false;
        int count = Pending.Count;
        if (count == Pending.Capacity) Growths++;
        Pending.Add(new Range(drawable, index, count));
        return true;
    }

    /// <summary>Keep authored render bands, compare far to near in each band, then preserve Core hierarchy and slot order.</summary>
    int Compare(Range left, Range right) {
        int order = ReferenceEquals(left.Drawable, right.Drawable) ? 0 :
            CameraDepthOrder.CompareTransparent(left.Drawable, right.Drawable, Forward, Eye);
        return order != 0 ? order : left.Sequence.CompareTo(right.Sequence);
    }

    /// <summary>Use the current camera orientation. A second camera must calculate its own order.</summary>
    internal void Sort(float4 orientation, float3 eye) {
        Peak = Math.Max(Peak, Count);
        if (Count < 2) return;
        Forward = float4.RotateVector(new float3(0, 0, -1), orientation);
        Eye = eye;
        Pending.Sort(CompareRanges);
        Sorts++;
    }

    /// <summary>Release references when the camera ends, including on aborted submissions.</summary>
    internal void Clear() => Pending.Clear();
}
