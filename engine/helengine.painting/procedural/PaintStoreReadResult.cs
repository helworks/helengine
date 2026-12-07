namespace helengine.painting {
    /// <summary>Owns a decoded record for the entire result lifetime; consumers borrow it without copying.</summary>
    public sealed class PaintStoreReadResult : IDisposable {
        /// <summary>Owned decoded record, absent for headers and unsuccessful reads.</summary>
        [NativeOwnedMember] PaintStoreRecord Record;
        /// <summary>Initializes a decode outcome without hiding invalid data behind defaults.</summary>
        internal PaintStoreReadResult(PaintStoreReadStatus status, int consumedBytes, string fileId, [NativeTakesOwnership] PaintStoreRecord record) {
            Status = status; ConsumedBytes = consumedBytes; FileId = fileId; Record = record;
        }
        /// <summary>Integrity and compatibility classification.</summary>
        public PaintStoreReadStatus Status { get; }
        /// <summary>Validated frame length, or zero when the caller must not advance.</summary>
        public int ConsumedBytes { get; }
        /// <summary>Canonical UUID text for a decoded file header; absent for records.</summary>
        public string FileId { get; }
        /// <summary>Borrows the decoded record until this result is disposed; headers and failed reads have none.</summary>
        [NativeBorrowedReturn] public PaintStoreRecord GetRecord() {
            if (Record == null) throw new InvalidOperationException("No decoded paint record is available.");
            return Record;
        }
        /// <summary>Releases the owned record after every consumer has finished borrowing it.</summary>
        public void Dispose() { NativeOwnership.DisposeAndRelease(ref Record); }
    }
}
