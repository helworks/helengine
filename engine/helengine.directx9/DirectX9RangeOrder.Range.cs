namespace helengine.directx9;

/// <summary>Keeps the queued range representation beside the transparent ordering implementation.</summary>
sealed partial class DirectX9RangeOrder {
    /// <summary>One visible draw range. The sequence breaks ties after the Core hierarchy.</summary>
    internal readonly struct Range {
        /// <summary>Original drawable, preserving planar depth and authored draw order.</summary>
        internal readonly IDrawable3D Drawable;
        /// <summary>Shared submesh and material slot index.</summary>
        internal readonly int Index;
        /// <summary>Visit order among transparent ranges of this camera.</summary>
        internal readonly int Sequence;

        /// <summary>Retains just the drawable and its range without copying geometry or transforms.</summary>
        internal Range(IDrawable3D drawable, int index, int sequence) {
            Drawable = drawable;
            Index = index;
            Sequence = sequence;
        }
    }
}
