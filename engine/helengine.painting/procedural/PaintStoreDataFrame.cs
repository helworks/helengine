namespace helengine.painting {
    /// <summary>Owns one preencoded accepted member until its transaction is durably confirmed.</summary>
    public sealed class PaintStoreDataFrame : IDisposable {
        /// <summary>Owned encoded bytes whose size was reserved before allocation.</summary>
        [NativeOwnedMember] byte[] Bytes;
        /// <summary>Takes an encoded frame and fingerprints its exact bytes.</summary>
        public PaintStoreDataFrame(string id, [NativeTakesOwnership] byte[] bytes) {
            Bytes = bytes;
            try { if (!PaintStoreBinary.IsId(id) || bytes == null) throw new ArgumentException("Invalid encoded paint member."); Id = id; Hash = PaintStoreSha256.Hash(bytes); }
            catch { Dispose(); throw; }
        }
        /// <summary>Record identity represented by these bytes.</summary>
        public string Id { get; }
        /// <summary>Exact encoded-record hash.</summary>
        public string Hash { get; }
        /// <summary>Encoded byte cost retained by this member.</summary>
        public int Length { get { return Bytes.Length; } }
        /// <summary>Borrows the encoded member until its owning transaction is released.</summary>
        [NativeBorrowedReturn] public byte[] GetBytes() { return Bytes; }
        /// <summary>Releases resident bytes without removing persisted data.</summary>
        public void Dispose() { NativeOwnership.Release(ref Bytes); }
    }
}
