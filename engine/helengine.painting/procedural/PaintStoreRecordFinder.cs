namespace helengine.painting {
    /// <summary>Bounded index-free fallback lookup; repeated scans trade speed for constant resident metadata.</summary>
    public sealed class PaintStoreRecordFinder : IDisposable {
        /// <summary>Borrowed exclusive session.</summary>
        readonly IPaintStoreIo Io;
        /// <summary>Owned current frame, retained only when it is the requested result.</summary>
        [NativeOwnedMember] PaintStoreFrameReader Reader;
        /// <summary>Lookup identity or transaction identity for commit lookup.</summary>
        readonly string Id;
        /// <summary>Whether the lookup selects a commit by its transaction identity.</summary>
        readonly bool CommitByTransaction;
        /// <summary>Exclusive scan limit supplied by already verified framing.</summary>
        readonly long Limit;
        /// <summary>Policy maximum frame allocation.</summary>
        readonly int Maximum;
        /// <summary>Next physical position; never an image ordering key.</summary>
        long Cursor = 64;
        /// <summary>Creates a bounded asynchronous lookup over a previously validated file header.</summary>
        public PaintStoreRecordFinder([NativeRetainsBorrow] IPaintStoreIo io, string id, bool commitByTransaction, long limit, int maximum) {
            if (io == null || !PaintStoreBinary.IsId(id) || limit < 64 || limit > io.Length || maximum < 92) throw new ArgumentException("Invalid paint lookup.");
            Io = io; Id = id; CommitByTransaction = commitByTransaction; Limit = limit; Maximum = maximum;
        }
        /// <summary>Lookup reached a matching frame, the end, or an integrity failure.</summary>
        public bool IsComplete { get; private set; }
        /// <summary>Whether a matching intact envelope was found; this alone does not prove committed membership.</summary>
        public bool Found { get; private set; }
        /// <summary>Whether the search encountered unreadable or corrupt authoritative data.</summary>
        public bool HasFailure { get; private set; }
        /// <summary>Hashes the exact located frame.</summary>
        public string Fingerprint { get { if (!Found) throw new InvalidOperationException("Paint record not found."); return Reader.Fingerprint; } }
        /// <summary>Borrows a found record until finder disposal.</summary>
        [NativeBorrowedReturn] public PaintStoreRecord GetRecord() { if (!Found) throw new InvalidOperationException("Paint record not found."); return Reader.GetResult().GetRecord(); }
        /// <summary>Advances one bounded range operation or one physical record.</summary>
        public void Advance() {
            if (IsComplete) return;
            if (Reader == null) { if (Cursor == Limit) { IsComplete = true; return; } Reader = new PaintStoreFrameReader(Io, Cursor, Limit, Maximum); return; }
            Reader.Advance(); if (!Reader.IsComplete) return;
            if (Reader.HasFailure || Reader.EndOfFile) { HasFailure = true; IsComplete = true; return; }
            PaintStoreReadResult result = Reader.GetResult();
            if (result.Status == PaintStoreReadStatus.Complete) {
                PaintStoreRecord record = result.GetRecord();
                if (CommitByTransaction ? record.Kind == PaintStoreRecordKind.Commit && record.TransactionId == Id : record.RecordId == Id) { Found = true; IsComplete = true; return; }
            } else if (result.Status != PaintStoreReadStatus.Skipped && result.Status != PaintStoreReadStatus.DiscardedCache) { HasFailure = true; IsComplete = true; return; }
            Cursor = Reader.NextOffset; NativeOwnership.DisposeAndRelease(ref Reader);
        }
        /// <summary>Releases the one resident frame and its outstanding operation.</summary>
        public void Dispose() { NativeOwnership.DisposeAndRelease(ref Reader); }
    }
}
