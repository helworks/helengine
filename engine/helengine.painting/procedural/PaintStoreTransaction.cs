namespace helengine.painting {
    /// <summary>One bounded admitted logical event with multiple atomic resource/construction members.</summary>
    public sealed class PaintStoreTransaction : IDisposable {
        /// <summary>Owned fixed-capacity member slots derived from maximum manifest size.</summary>
        [NativeOwnedMember] PaintStoreDataFrame[] Members;
        /// <summary>Maximum admitted encoded source bytes for this event.</summary>
        readonly long MaximumDataBytes;
        /// <summary>Creates metadata before admission; no logical sequence or payload is accepted yet.</summary>
        internal PaintStoreTransaction(string id, string manifestId, string commitId, long maximumDataBytes, int maximumMembers) {
            if (!PaintStoreBinary.IsId(id) || !PaintStoreBinary.IsId(manifestId) || !PaintStoreBinary.IsId(commitId) || id == manifestId || id == commitId || manifestId == commitId || maximumDataBytes < 1 || maximumMembers < 1) throw new ArgumentException("Invalid paint transaction reservation.");
            Id = id; ManifestId = manifestId; CommitId = commitId; MaximumDataBytes = maximumDataBytes; Members = new PaintStoreDataFrame[maximumMembers];
        }
        /// <summary>Stable identity used for retry detection.</summary>
        public string Id { get; }
        /// <summary>Stable manifest record identity.</summary>
        public string ManifestId { get; }
        /// <summary>Stable confirmation record identity.</summary>
        public string CommitId { get; }
        /// <summary>Logical order assigned only after successful admission.</summary>
        public long Sequence { get; private set; }
        /// <summary>Current accepted member count.</summary>
        public int Count { get; private set; }
        /// <summary>Current retained encoded source bytes.</summary>
        public long DataBytes { get; private set; }
        /// <summary>Number of physically completed member writes.</summary>
        public int WrittenCount { get; private set; }
        /// <summary>Whether a bounded historical lookup rejected any already confirmed transaction identity.</summary>
        public bool IdentityChecked { get; private set; }
        /// <summary>Records completed pre-write retry validation without changing any accepted payload.</summary>
        internal void MarkIdentityChecked() { IdentityChecked = true; }
        /// <summary>Whether the producer finished supplying this event.</summary>
        public bool IsSealed { get; private set; }
        /// <summary>Assigns a successful admission's logical identity exactly once.</summary>
        internal void Admit(long sequence) { if (Sequence != 0 || sequence < 1) throw new InvalidOperationException("Paint event already admitted."); Sequence = sequence; }
        /// <summary>Checks actual framed byte cost before any accepted payload copy is allocated.</summary>
        internal void Add(PaintStoreRecordKind kind, string recordId, [NativeNoEscape] string[] dependencies, [NativeNoEscape] byte[] payload, int maximumRecordBytes) {
            if (Sequence == 0 || IsSealed || payload == null || dependencies == null || (int)kind < 1 || (int)kind >= 10 || recordId == ManifestId || recordId == CommitId) throw new ArgumentException("Invalid authored paint member.");
            long size = 92L + dependencies.Length * 16L + payload.Length;
            if (Count == Members.Length || size > maximumRecordBytes || size > MaximumDataBytes - DataBytes) throw new InvalidOperationException("Admitted paint event capacity exceeded; existing members are preserved.");
            for (int i = 0; i < Count; i++) if (Members[i].Id == recordId) throw new InvalidOperationException("Duplicate paint event member.");
            PaintStoreRecord record = new PaintStoreRecord(kind, recordId, Id, Sequence, dependencies, payload);
            try { Members[Count] = new PaintStoreDataFrame(recordId, PaintStoreFormat.EncodeRecord(record, maximumRecordBytes)); Count++; DataBytes += size; }
            finally { NativeOwnership.DisposeAndRelease(ref record); }
        }
        /// <summary>Seals the accepted member set, making it eligible for physical writes.</summary>
        internal void Seal() { if (Count == 0 || IsSealed) throw new InvalidOperationException("Paint event is empty or already sealed."); IsSealed = true; }
        /// <summary>Borrows a member whose bytes remain retained even after its physical write.</summary>
        [NativeBorrowedReturn] internal PaintStoreDataFrame GetMember(int index) { if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index)); return Members[index]; }
        /// <summary>Records physical progress without freeing source bytes or acknowledgement slots.</summary>
        internal void MarkWritten() { if (!IsSealed || WrittenCount >= Count) throw new InvalidOperationException("Invalid paint write progress."); WrittenCount++; }
        /// <summary>Creates sorted membership independent of physical member order.</summary>
        [NativeOwnedReturn] internal PaintStoreManifest CreateManifest() {
            string[] ids = new string[Count], hashes = new string[Count];
            try { for (int i = 0; i < Count; i++) { ids[i] = Members[i].Id; hashes[i] = Members[i].Hash; } return new PaintStoreManifest(ids, hashes, Count); }
            finally { NativeOwnership.Release(ref ids); NativeOwnership.Release(ref hashes); }
        }
        /// <summary>Releases all resident members only after explicit owner disposition.</summary>
        public void Dispose() { NativeOwnership.DisposeItemsAndRelease(ref Members); }
    }
}
