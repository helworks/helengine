namespace helengine.painting {
    /// <summary>Immutable confirmation metadata linking one exact manifest to its prior durable commit.</summary>
    public sealed class PaintStoreCommit {
        /// <summary>Validates a confirmation link; first commit alone uses zero predecessor identity/hash.</summary>
        public PaintStoreCommit(string manifestId, string manifestHash, string previousId, string previousHash) {
            if (!PaintStoreBinary.IsId(manifestId) || !PaintStoreHashBytes.IsHash(manifestHash) || !(PaintStoreBinary.IsId(previousId) || previousId == PaintStoreHashBytes.ZeroId) || !PaintStoreHashBytes.IsHash(previousHash) || (previousId == PaintStoreHashBytes.ZeroId) != (previousHash == PaintStoreHashBytes.ZeroHash)) throw new ArgumentException("Invalid paint commit link.");
            ManifestId = manifestId; ManifestHash = manifestHash; PreviousId = previousId; PreviousHash = previousHash;
        }
        /// <summary>Exact manifest identity.</summary>
        public string ManifestId { get; }
        /// <summary>Hash of the complete encoded manifest.</summary>
        public string ManifestHash { get; }
        /// <summary>Previous confirmed record identity, or zero for genesis.</summary>
        public string PreviousId { get; }
        /// <summary>Hash of the exact previous encoded commit, or zero for genesis.</summary>
        public string PreviousHash { get; }
        /// <summary>Creates a mandatory commit frame whose logical sequence is the event being confirmed.</summary>
        [NativeOwnedReturn] public PaintStoreRecord CreateRecord(string id, string transactionId, long sequence) {
            byte[] payload = new byte[104]; string[] dependencies = null;
            try {
                string magic = "HPCM0001"; for (int i = 0; i < 8; i++) payload[i] = (byte)magic[i];
                PaintStoreBinary.WriteId(payload, 8, ManifestId); PaintStoreHashBytes.Write(payload, 24, ManifestHash);
                if (PreviousId != PaintStoreHashBytes.ZeroId) PaintStoreBinary.WriteId(payload, 56, PreviousId);
                PaintStoreHashBytes.Write(payload, 72, PreviousHash);
                dependencies = PreviousId == PaintStoreHashBytes.ZeroId ? new string[] {ManifestId} : PaintStoreBinary.CompareIds(ManifestId, PreviousId) < 0 ? new string[] {ManifestId, PreviousId} : new string[] {PreviousId, ManifestId};
                return new PaintStoreRecord(PaintStoreRecordKind.Commit, id, transactionId, sequence, dependencies, payload);
            } finally { NativeOwnership.Release(ref payload); NativeOwnership.Release(ref dependencies); }
        }
        /// <summary>Decodes exact links and verifies envelope dependencies match the commit payload.</summary>
        [NativeOwnedReturn] public static PaintStoreCommit Decode([NativeNoEscape] PaintStoreRecord record) {
            if (record.Kind != PaintStoreRecordKind.Commit || record.PayloadLength != 104) throw new FormatException("Invalid paint confirmation.");
            byte[] payload = record.CopyPayload();
            try {
                string magic = "HPCM0001"; for (int i = 0; i < 8; i++) if (payload[i] != magic[i]) throw new FormatException("Unsupported paint commit schema.");
                string manifest = PaintStoreBinary.ReadId(payload, 8), previous = PaintStoreBinary.ReadId(payload, 56);
                bool genesis = previous == PaintStoreHashBytes.ZeroId;
                if (record.DependencyCount != (genesis ? 1 : 2)) throw new FormatException("Invalid commit dependencies.");
                bool hasManifest = false, hasPrevious = genesis;
                for (int i = 0; i < record.DependencyCount; i++) { if (record.GetDependency(i) == manifest) hasManifest = true; if (record.GetDependency(i) == previous) hasPrevious = true; }
                if (!hasManifest || !hasPrevious) throw new FormatException("Commit dependency/link mismatch.");
                return new PaintStoreCommit(manifest, PaintStoreHashBytes.Read(payload, 24), previous, PaintStoreHashBytes.Read(payload, 72));
            } finally { NativeOwnership.Release(ref payload); }
        }
    }
}
