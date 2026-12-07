namespace helengine.painting {
    /// <summary>Immutable construction of one surface from an optional authored raster and ordered operations.</summary>
    public sealed class PaintSurfaceRoot {
        /// <summary>Authored raster identity when present.</summary>
        public string BaseRaster { get; }
        /// <summary>Required identity of the ordered operation sequence.</summary>
        public string Sequence { get; }
        /// <summary>Checks identities before the construction is admitted to a map.</summary>
        public PaintSurfaceRoot(string baseRaster, string sequence) {
            if (!PaintStoreHashBytes.IsHash(sequence) || sequence == PaintStoreHashBytes.ZeroHash ||
                (baseRaster != null && (!PaintStoreHashBytes.IsHash(baseRaster) || baseRaster == PaintStoreHashBytes.ZeroHash)))
                throw new ArgumentException("Invalid surface construction references.");
            BaseRaster = baseRaster;
            Sequence = sequence;
        }
        /// <summary>Encodes two hashes with all-zero bytes for an absent authored base.</summary>
        [NativeOwnedReturn] public PaintResourceBlock ToResource(int maximum) {
            byte[] payload = new byte[64];
            try {
                if (BaseRaster != null) PaintStoreHashBytes.Write(payload, 0, BaseRaster);
                PaintStoreHashBytes.Write(payload, 32, Sequence);
                return new PaintResourceBlock(PaintResourceKind.SurfaceRoot, 1, payload, maximum);
            } finally { NativeOwnership.Release(ref payload); }
        }
        /// <summary>Reads a surface construction independently of physical record positions.</summary>
        [NativeOwnedReturn] public static PaintSurfaceRoot FromResource([NativeNoEscape] PaintResourceBlock block) {
            if (block == null || block.Kind != PaintResourceKind.SurfaceRoot || block.Schema != 1 || block.PayloadLength != 64)
                throw new FormatException("Invalid surface construction.");
            byte[] payload = block.CopyPayload();
            try {
                string raster = PaintStoreHashBytes.Read(payload, 0);
                string sequence = PaintStoreHashBytes.Read(payload, 32);
                if (sequence == PaintStoreHashBytes.ZeroHash) throw new FormatException("Missing surface sequence.");
                return new PaintSurfaceRoot(raster == PaintStoreHashBytes.ZeroHash ? null : raster, sequence);
            } finally { NativeOwnership.Release(ref payload); }
        }
    }
}
