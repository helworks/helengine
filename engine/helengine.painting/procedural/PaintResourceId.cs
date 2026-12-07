namespace helengine.painting {
    /// <summary>Computes typed content addresses independently of record placement and transaction identity.</summary>
    public static class PaintResourceId {
        /// <summary>Canonical domain header size, excluding digest and payload.</summary>
        public const int HeaderLength = 24;
        /// <summary>Validates the known domain tags while leaving schema interpretation to typed readers.</summary>
        public static bool IsKind(PaintResourceKind kind) { return (int)kind >= 1 && (int)kind <= (int)PaintResourceKind.SurfaceRoot; }
        /// <summary>Hashes the domain, kind, schema and exact payload without making a payload-sized copy.</summary>
        public static string Compute(PaintResourceKind kind, uint schema, [NativeNoEscape] byte[] payload) {
            if (payload == null) throw new ArgumentException("Resource payload is required.");
            return ComputeSlice(kind, schema, payload, 0, payload.Length);
        }
        /// <summary>Hashes a validated bounded slice without retaining producer memory.</summary>
        public static string ComputeSlice(PaintResourceKind kind, uint schema, [NativeNoEscape] byte[] payload, int offset, int count) {
            if (!IsKind(kind) || schema == 0 || payload == null || offset < 0 || count < 0 || offset > payload.Length - count) throw new ArgumentException("Invalid resource domain or payload.");
            byte[] header = new byte[HeaderLength];
            PaintStoreSha256 hash = new PaintStoreSha256();
            try {
                WriteHeader(header, kind, schema, count);
                hash.Append(header, 0, header.Length); hash.Append(payload, offset, count);
                return hash.Finish();
            } finally { NativeOwnership.Release(ref header); NativeOwnership.DisposeAndRelease(ref hash); }
        }
        /// <summary>Writes the fixed HPRS0001 domain and little endian kind, schema and byte length.</summary>
        public static void WriteHeader([NativeNoEscape] byte[] destination, PaintResourceKind kind, uint schema, int count) {
            if (destination == null || destination.Length < HeaderLength || !IsKind(kind) || schema == 0 || count < 0) throw new ArgumentException("Invalid resource header.");
            string magic = "HPRS0001";
            for (int i = 0; i < 8; i++) destination[i] = (byte)magic[i];
            PaintStoreBinary.Write32(destination, 8, (uint)kind); PaintStoreBinary.Write32(destination, 12, schema);
            PaintStoreBinary.WriteSequence(destination, 16, count);
        }
    }
}
