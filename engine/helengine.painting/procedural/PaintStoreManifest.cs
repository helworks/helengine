namespace helengine.painting {
    /// <summary>Bounded sorted membership and exact encoded-record hashes for one atomic event.</summary>
    public sealed class PaintStoreManifest : IDisposable {
        /// <summary>Owned sorted member IDs.</summary>
        [NativeOwnedMember] string[] Ids;
        /// <summary>Owned corresponding encoded-record SHA-256 values.</summary>
        [NativeOwnedMember] string[] Hashes;
        /// <summary>Copies and sorts a bounded membership set, rejecting ambiguous duplicate identities.</summary>
        public PaintStoreManifest([NativeNoEscape] string[] ids, [NativeNoEscape] string[] hashes, int count) {
            if (ids == null || hashes == null || count < 1 || count > ids.Length || count > hashes.Length) throw new ArgumentException("Invalid paint manifest.");
            try {
                Ids = new string[count]; Hashes = new string[count];
                for (int i = 0; i < count; i++) {
                    if (!PaintStoreBinary.IsId(ids[i]) || !PaintStoreHashBytes.IsHash(hashes[i])) throw new ArgumentException("Invalid paint member identity.");
                    int at = i;
                    while (at > 0 && PaintStoreBinary.CompareIds(Ids[at - 1], ids[i]) > 0) { Ids[at] = Ids[at - 1]; Hashes[at] = Hashes[at - 1]; at--; }
                    if (at > 0 && Ids[at - 1] == ids[i]) throw new ArgumentException("Repeated paint member identity.");
                    Ids[at] = ids[i]; Hashes[at] = hashes[i];
                }
            } catch { Dispose(); throw; }
        }
        /// <summary>Number of exact transaction members.</summary>
        public int Count { get { return Ids.Length; } }
        /// <summary>Returns a stable member identity.</summary>
        public string GetId(int index) { return Ids[index]; }
        /// <summary>Returns the expected hash of an entire encoded member record.</summary>
        public string GetHash(int index) { return Hashes[index]; }
        /// <summary>Looks up membership without a history-wide resident dictionary.</summary>
        public int Find(string id) {
            int low = 0, high = Ids.Length - 1;
            while (low <= high) { int at = low + (high - low) / 2, order = PaintStoreBinary.CompareIds(Ids[at], id); if (order == 0) return at; if (order < 0) low = at + 1; else high = at - 1; }
            return -1;
        }
        /// <summary>Builds the manifest frame with the same explicit sorted dependency set as its membership.</summary>
        [NativeOwnedReturn] public PaintStoreRecord CreateRecord(string recordId, string transactionId, long sequence) {
            if (Count > (int.MaxValue - 16) / 48) throw new InvalidOperationException("Paint manifest too large.");
            byte[] payload = new byte[16 + Count * 48];
            try {
                string magic = "HPTX0001"; for (int i = 0; i < 8; i++) payload[i] = (byte)magic[i]; PaintStoreBinary.Write32(payload, 8, (uint)Count);
                for (int i = 0; i < Count; i++) { PaintStoreBinary.WriteId(payload, 16 + i * 48, Ids[i]); PaintStoreHashBytes.Write(payload, 32 + i * 48, Hashes[i]); }
                return new PaintStoreRecord(PaintStoreRecordKind.TransactionManifest, recordId, transactionId, sequence, Ids, payload);
            } finally { NativeOwnership.Release(ref payload); }
        }
        /// <summary>Validates manifest schema, exact membership and dependency agreement before exposing it.</summary>
        [NativeOwnedReturn] public static PaintStoreManifest Decode([NativeNoEscape] PaintStoreRecord record) {
            if (record.Kind != PaintStoreRecordKind.TransactionManifest || record.PayloadLength < 64) throw new FormatException("Invalid paint transaction manifest.");
            byte[] payload = record.CopyPayload(); string[] ids = null, hashes = null;
            try {
                string magic = "HPTX0001"; for (int i = 0; i < 8; i++) if (payload[i] != magic[i]) throw new FormatException("Unsupported paint manifest schema.");
                long count = PaintStoreBinary.Read32(payload, 8);
                if (count < 1 || 16 + count * 48 != payload.Length || count != record.DependencyCount || PaintStoreBinary.Read32(payload, 12) != 0) throw new FormatException("Invalid paint manifest size.");
                ids = new string[(int)count]; hashes = new string[(int)count];
                for (int i = 0; i < (int)count; i++) { ids[i] = PaintStoreBinary.ReadId(payload, 16 + i * 48); hashes[i] = PaintStoreHashBytes.Read(payload, 32 + i * 48); if (ids[i] != record.GetDependency(i)) throw new FormatException("Paint membership/dependency mismatch."); }
                return new PaintStoreManifest(ids, hashes, (int)count);
            } finally { NativeOwnership.Release(ref payload); NativeOwnership.Release(ref ids); NativeOwnership.Release(ref hashes); }
        }
        /// <summary>Releases only this bounded metadata page.</summary>
        public void Dispose() { NativeOwnership.Release(ref Ids); NativeOwnership.Release(ref Hashes); }
    }
}
