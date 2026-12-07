namespace helengine.painting {
    /// <summary>One bounded opaque resource block with immutable bytes and a verified typed content address.</summary>
    public sealed class PaintResourceBlock : IDisposable {
        /// <summary>Wire prefix containing domain metadata and SHA-256 before the canonical payload.</summary>
        public const int PrefixLength = 56;
        /// <summary>Owned payload kept independent of mutable producer buffers.</summary>
        [NativeOwnedMember] byte[] Payload;
        /// <summary>Copies a resource only after validating its complete wire length against caller policy.</summary>
        public PaintResourceBlock(PaintResourceKind kind, uint schema, [NativeNoEscape] byte[] payload, int maximumBytes) {
            if (!PaintResourceId.IsKind(kind) || schema == 0 || payload == null || maximumBytes < PrefixLength || payload.Length > maximumBytes - PrefixLength) throw new ArgumentException("Invalid or oversized resource block.");
            Kind = kind; Schema = schema; Id = PaintResourceId.Compute(kind, schema, payload);
            Payload = new byte[payload.Length]; Array.Copy(payload, Payload, payload.Length);
        }
        /// <summary>Typed domain of the canonical payload.</summary>
        public PaintResourceKind Kind { get; }
        /// <summary>Payload schema retained exactly; this opaque container does not authorize replay.</summary>
        public uint Schema { get; }
        /// <summary>SHA-256 of domain header followed by the exact canonical payload.</summary>
        public string Id { get; }
        /// <summary>Resident canonical payload length.</summary>
        public int PayloadLength { get { CheckAlive(); return Payload.Length; } }
        /// <summary>Returns a caller-owned exact copy without exposing mutable internal bytes.</summary>
        [NativeOwnedReturn] public byte[] CopyPayload() {
            CheckAlive(); byte[] bytes = new byte[Payload.Length]; Array.Copy(Payload, bytes, bytes.Length); return bytes;
        }
        /// <summary>Serializes one bounded resource; admission accounts for this independent buffer.</summary>
        [NativeOwnedReturn] public byte[] Encode(int maximumBytes) {
            CheckAlive();
            if (maximumBytes < PrefixLength || Payload.Length > maximumBytes - PrefixLength) throw new ArgumentException("Resource exceeds encoding policy.");
            byte[] bytes = new byte[PrefixLength + Payload.Length];
            PaintResourceId.WriteHeader(bytes, Kind, Schema, Payload.Length); PaintStoreHashBytes.Write(bytes, 24, Id);
            Array.Copy(Payload, 0, bytes, PrefixLength, Payload.Length); return bytes;
        }
        /// <summary>Verifies framing, bounds and content address before constructing an owned block.</summary>
        [NativeOwnedReturn] public static PaintResourceBlock Decode([NativeNoEscape] byte[] bytes, int maximumBytes) {
            if (bytes == null || bytes.Length < PrefixLength || bytes.Length > maximumBytes) throw new FormatException("Truncated or oversized resource block.");
            string magic = "HPRS0001";
            for (int i = 0; i < 8; i++) if (bytes[i] != (byte)magic[i]) throw new FormatException("Unsupported resource domain.");
            PaintResourceKind kind = (PaintResourceKind)PaintStoreBinary.Read32(bytes, 8);
            uint schema = PaintStoreBinary.Read32(bytes, 12);
            long length = PaintStoreBinary.ReadSequence(bytes, 16);
            if (!PaintResourceId.IsKind(kind) || schema == 0 || length != bytes.Length - PrefixLength) throw new FormatException("Invalid resource metadata.");
            string expected = PaintStoreHashBytes.Read(bytes, 24);
            if (PaintResourceId.ComputeSlice(kind, schema, bytes, PrefixLength, (int)length) != expected) throw new FormatException("Resource content hash mismatch.");
            byte[] payload = new byte[(int)length];
            try { Array.Copy(bytes, PrefixLength, payload, 0, payload.Length); return new PaintResourceBlock(kind, schema, payload, maximumBytes); }
            finally { NativeOwnership.Release(ref payload); }
        }
        /// <summary>Wraps content with caller-resolved record dependencies; the graph resolver must supply all referenced resources before publication.</summary>
        [NativeOwnedReturn] public PaintStoreRecord CreateRecord(string recordId, string transactionId, long sequence, [NativeNoEscape] string[] dependencies, int maximumBytes) {
            byte[] bytes = Encode(maximumBytes);
            try { return new PaintStoreRecord(PaintStoreRecordKind.ResourceChunk, recordId, transactionId, sequence, dependencies, bytes); }
            finally { NativeOwnership.Release(ref bytes); }
        }
        /// <summary>Releases the resident copy without changing any persistent resource or other owner.</summary>
        public void Dispose() { NativeOwnership.Release(ref Payload); }
        /// <summary>Rejects access to released native memory.</summary>
        void CheckAlive() { if (Payload == null) throw new ObjectDisposedException(nameof(PaintResourceBlock)); }
    }
}

