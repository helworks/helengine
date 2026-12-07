namespace helengine.painting {
    /// <summary>Scans fragmented input with one bounded frame buffer; it does not confer transaction durability.</summary>
    public sealed class PaintStoreScanner : IDisposable {
        /// <summary>Owned maximum-frame buffer reused across all input.</summary>
        [NativeOwnedMember] byte[] Buffer;
        /// <summary>Owned decoded frame awaiting the consumer.</summary>
        [NativeOwnedMember] PaintStoreReadResult Frame;
        /// <summary>Maximum encoded record bytes accepted by this reader.</summary>
        readonly int MaximumRecordBytes;
        /// <summary>Bytes accumulated for the current frame.</summary>
        int Buffered;
        /// <summary>Next framing boundary required before decoding can proceed.</summary>
        int Target;
        /// <summary>Whether the file identity has been validated.</summary>
        bool HeaderRead;
        /// <summary>Whether the caller has declared end-of-input.</summary>
        bool Ended;
        /// <summary>Total consumed input bytes, including a possible incomplete tail.</summary>
        long ReadOffset;
        /// <summary>Allocates only one policy-bounded frame buffer, not a resident file index.</summary>
        public PaintStoreScanner(int maximumRecordBytes) {
            if (maximumRecordBytes < PaintStoreFormat.MinimumHeaderBytes + PaintStoreFormat.TrailerBytes) throw new ArgumentOutOfRangeException(nameof(maximumRecordBytes));
            MaximumRecordBytes = maximumRecordBytes; Buffer = new byte[maximumRecordBytes]; Target = PaintStoreFormat.FileHeaderBytes;
        }
        /// <summary>Whether the consumer must release a complete, skipped or discarded-cache frame before feeding more data.</summary>
        public bool HasFrame { get { return Frame != null; } }
        /// <summary>Whether corruption or unsupported required semantics stopped the scan.</summary>
        public bool HasFailure { get; private set; }
        /// <summary>Terminal reason when HasFailure is true.</summary>
        public PaintStoreReadStatus FailureStatus { get; private set; }
        /// <summary>End-of-input had bytes without a complete frame, or no complete file header.</summary>
        public bool HasIncompleteTail { get; private set; }
        /// <summary>Offset after the last complete frame; not proof that the frame belongs to a confirmed transaction.</summary>
        public long LastCompleteOffset { get; private set; }
        /// <summary>Offset of the currently exposed frame, or the frame being assembled.</summary>
        public long FrameOffset { get; private set; }
        /// <summary>Resident encoded bytes currently assembled; never exceeds the constructor bound.</summary>
        public int BufferedBytes { get { return Buffered; } }
        /// <summary>Consumes up to one complete frame and returns exactly how much input was used.</summary>
        public int Feed([NativeNoEscape] byte[] input, int offset, int count) {
            CheckAlive();
            if (HasFailure || Ended || Frame != null) throw new InvalidOperationException("Paint scanner cannot accept input in its current state.");
            if (input == null || offset < 0 || count < 0 || offset > input.Length || count > input.Length - offset) throw new ArgumentOutOfRangeException(nameof(count));
            int consumed = 0;
            while (consumed < count) {
                int take = Math.Min(count - consumed, Target - Buffered);
                if (ReadOffset > long.MaxValue - take) throw new InvalidOperationException("Paint file offset overflow.");
                Array.Copy(input, offset + consumed, Buffer, Buffered, take); Buffered += take; consumed += take; ReadOffset += take;
                if (Buffered < Target) break;
                PaintStoreReadResult decoded = HeaderRead ? PaintStoreFormat.DecodeRecord(Buffer, 0, Buffered, MaximumRecordBytes) : PaintStoreFormat.DecodeHeader(Buffer, 0, Buffered);
                try {
                    if (decoded.Status == PaintStoreReadStatus.Complete || decoded.Status == PaintStoreReadStatus.Skipped || decoded.Status == PaintStoreReadStatus.DiscardedCache) {
                        Frame = decoded; decoded = null; LastCompleteOffset = ReadOffset; HeaderRead = true; break;
                    }
                    if (decoded.Status != PaintStoreReadStatus.Incomplete) { HasFailure = true; FailureStatus = decoded.Status; break; }
                    long headerLength = PaintStoreBinary.Read32(Buffer, 16);
                    long needed = Buffered < headerLength ? headerLength : headerLength + PaintStoreBinary.Read32(Buffer, 20) + PaintStoreFormat.TrailerBytes;
                    if (!HeaderRead || needed <= Buffered || needed > MaximumRecordBytes) { HasFailure = true; FailureStatus = PaintStoreReadStatus.Invalid; break; }
                    Target = (int)needed;
                } finally { NativeOwnership.DisposeAndRelease(ref decoded); }
            }
            return consumed;
        }
        /// <summary>Borrows the current frame until ReleaseFrame or scanner disposal, without copying payloads.</summary>
        [NativeBorrowedReturn] public PaintStoreReadResult GetFrame() {
            CheckAlive(); if (Frame == null) throw new InvalidOperationException("No paint frame is available.");
            return Frame;
        }
        /// <summary>Releases the consumed frame after its borrowers finish and prepares the next record buffer.</summary>
        public void ReleaseFrame() {
            CheckAlive(); if (Frame == null) throw new InvalidOperationException("No paint frame is available.");
            NativeOwnership.DisposeAndRelease(ref Frame);
            Buffered = 0; Target = PaintStoreFormat.MinimumHeaderBytes; FrameOffset = ReadOffset;
        }
        /// <summary>Marks a torn tail separately from corruption; never repairs or truncates files itself.</summary>
        public void EndInput() {
            CheckAlive(); if (Frame != null) throw new InvalidOperationException("Consume the paint frame before ending input.");
            Ended = true; HasIncompleteTail = !HasFailure && (!HeaderRead || Buffered != 0);
        }
        /// <summary>Releases bounded working memory and any unconsumed decoded frame.</summary>
        public void Dispose() { NativeOwnership.DisposeAndRelease(ref Frame); NativeOwnership.Release(ref Buffer); }
        /// <summary>Rejects access after disposal.</summary>
        void CheckAlive() { if (Buffer == null) throw new ObjectDisposedException(nameof(PaintStoreScanner)); }
    }
}
