namespace helengine.painting {
    /// <summary>Immutable operation metadata sharing content-addressed samples and behavior inputs.</summary>
    public sealed class PaintOperationRevision : IDisposable {
        /// <summary>Fixed schema-one payload length, including reserved fields.</summary>
        const int PayloadLength = 192;
        /// <summary>Prevents reuse after an owning native scope has ended.</summary>
        bool Disposed;
        /// <summary>Requires complete immutable inputs; the replay contract identifies sampler, PRNG, blend and clip versions.</summary>
        public PaintOperationRevision(string strokeId, PaintOperationKind kind, string samples, string brushDefinition, string parameters, string transform, string replayContract, ulong seed) {
            if (!PaintStoreBinary.IsId(strokeId) || (int)kind < 1 || (int)kind > 3 || !Reference(samples) || !Reference(brushDefinition) || !Reference(parameters) || !Reference(transform) || !Reference(replayContract)) throw new ArgumentException("Operation requires supported semantics and immutable resource references.");
            StrokeId = strokeId; Kind = kind; Samples = samples; BrushDefinition = brushDefinition; Parameters = parameters; Transform = transform; ReplayContract = replayContract; Seed = seed;
        }
        /// <summary>Conceptual stroke identity shared by all its immutable parameter revisions.</summary>
        public string StrokeId { get; }
        /// <summary>Composition behavior, independent of physical record order.</summary>
        public PaintOperationKind Kind { get; }
        /// <summary>Content identity of the authored sample stream or its chunk manifest.</summary>
        public string Samples { get; }
        /// <summary>Versioned brush definition including its immutable resource dependencies.</summary>
        public string BrushDefinition { get; }
        /// <summary>Immutable typed parameter payload, including diameter and other brush inputs.</summary>
        public string Parameters { get; }
        /// <summary>Versioned geometry, clipping and coordinate transform reference.</summary>
        public string Transform { get; }
        /// <summary>Exact declared algorithm versions; existence alone does not imply backend support.</summary>
        public string ReplayContract { get; }
        /// <summary>Exact unsigned random seed consumed under the referenced PRNG version.</summary>
        public ulong Seed { get; }
        /// <summary>Creates a new revision sharing samples and all unchanged inputs; never mutates this instance.</summary>
        [NativeOwnedReturn] public PaintOperationRevision WithParameters(string parameters) {
            CheckAlive(); return new PaintOperationRevision(StrokeId, Kind, Samples, BrushDefinition, parameters, Transform, ReplayContract, Seed);
        }
        /// <summary>Encodes metadata into its typed content identity; no samples or brush images are copied.</summary>
        [NativeOwnedReturn] public PaintResourceBlock ToResource(int maximumBytes) {
            CheckAlive();
            if (maximumBytes < PaintResourceBlock.PrefixLength + PayloadLength) throw new ArgumentException("Operation exceeds resource policy.");
            byte[] bytes = new byte[PayloadLength];
            try {
                PaintStoreBinary.WriteId(bytes, 0, StrokeId); PaintStoreBinary.Write32(bytes, 16, (uint)Kind);
                PaintStoreHashBytes.Write(bytes, 24, Samples); PaintStoreHashBytes.Write(bytes, 56, BrushDefinition); PaintStoreHashBytes.Write(bytes, 88, Parameters); PaintStoreHashBytes.Write(bytes, 120, Transform); PaintStoreHashBytes.Write(bytes, 152, ReplayContract);
                PaintStoreBinary.Write32(bytes, 184, (uint)Seed); PaintStoreBinary.Write32(bytes, 188, (uint)(Seed >> 32));
                return new PaintResourceBlock(PaintResourceKind.OperationRevision, 1, bytes, maximumBytes);
            } finally { NativeOwnership.Release(ref bytes); }
        }
        /// <summary>Decodes supported metadata without substituting unavailable definitions or algorithms.</summary>
        [NativeOwnedReturn] public static PaintOperationRevision FromResource([NativeNoEscape] PaintResourceBlock resource) {
            if (resource == null || resource.Kind != PaintResourceKind.OperationRevision || resource.Schema != 1 || resource.PayloadLength != PayloadLength) throw new FormatException("Unsupported operation revision.");
            byte[] bytes = resource.CopyPayload();
            try {
                string stroke = PaintStoreBinary.ReadId(bytes, 0); PaintOperationKind kind = (PaintOperationKind)PaintStoreBinary.Read32(bytes, 16);
                string samples = PaintStoreHashBytes.Read(bytes, 24), brush = PaintStoreHashBytes.Read(bytes, 56), parameters = PaintStoreHashBytes.Read(bytes, 88), transform = PaintStoreHashBytes.Read(bytes, 120), replay = PaintStoreHashBytes.Read(bytes, 152);
                if (PaintStoreBinary.Read32(bytes, 20) != 0 || !PaintStoreBinary.IsId(stroke) || (int)kind < 1 || (int)kind > 3 || !Reference(samples) || !Reference(brush) || !Reference(parameters) || !Reference(transform) || !Reference(replay)) throw new FormatException("Invalid operation metadata.");
                ulong seed = PaintStoreBinary.Read32(bytes, 184) | ((ulong)PaintStoreBinary.Read32(bytes, 188) << 32);
                return new PaintOperationRevision(stroke, kind, samples, brush, parameters, transform, replay, seed);
            } finally { NativeOwnership.Release(ref bytes); }
        }
        /// <summary>Requires an explicitly present canonical content identity.</summary>
        static bool Reference(string value) { return PaintStoreHashBytes.IsHash(value) && value != PaintStoreHashBytes.ZeroHash; }
        /// <summary>Ends this metadata handle without deleting referenced resources.</summary>
        public void Dispose() { Disposed = true; }
        /// <summary>Rejects native use after the handle lifetime has ended.</summary>
        void CheckAlive() { if (Disposed) throw new ObjectDisposedException(nameof(PaintOperationRevision)); }
    }
}
