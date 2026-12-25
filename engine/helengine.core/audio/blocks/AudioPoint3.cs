namespace helengine.audio.blocks {
    /// <summary>Finite audio-space vector: +X right, +Y up, +Z forward in the default listener pose.</summary>
    public readonly struct AudioPoint3 {
        /// <summary>Initializes a finite position or direction.</summary>
        public AudioPoint3(float x, float y, float z) {
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) { throw new ArgumentOutOfRangeException(nameof(x)); }
            X = x; Y = y; Z = z;
        }
        /// <summary>Horizontal component.</summary>
        public float X { get; }
        /// <summary>Vertical component.</summary>
        public float Y { get; }
        /// <summary>Forward component.</summary>
        public float Z { get; }
    }
}
