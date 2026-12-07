namespace helengine.painting {
    /// <summary>Reads one bounded frame through asynchronous range operations, validating header before payload.</summary>
    public sealed class PaintStoreFrameReader : IDisposable {
        /// <summary>Borrowed exclusive native file session.</summary>
        readonly IPaintStoreIo Io;
        /// <summary>Owned encoded-frame working buffer.</summary>
        [NativeOwnedMember] byte[] Buffer;
        /// <summary>Owned pending native read.</summary>
        [NativeOwnedMember] IPaintStoreIoOperation Operation;
        /// <summary>Owned decoded result whose references are borrowed by consumers.</summary>
        [NativeOwnedMember] PaintStoreReadResult Result;
        /// <summary>Policy-bounded frame size.</summary>
        readonly int Maximum;
        /// <summary>Exclusive upper file offset captured for this read.</summary>
        readonly long Limit;
        /// <summary>Bytes resident so far.</summary>
        int Buffered;
        /// <summary>Next independently validated framing boundary.</summary>
        int Needed;
        /// <summary>Requested bytes in the pending read.</summary>
        int Requested;
        /// <summary>Creates a bounded reader without initiating filesystem work on the caller thread.</summary>
        public PaintStoreFrameReader([NativeRetainsBorrow] IPaintStoreIo io, long offset, long limit, int maximumRecordBytes) {
            if (io == null || offset < 0 || limit < offset || limit > io.Length || maximumRecordBytes < 92) throw new ArgumentException("Invalid paint frame range.");
            Io = io; Offset = offset; Limit = limit; Maximum = maximumRecordBytes; Buffer = new byte[Maximum]; Needed = offset == 0 ? 64 : 80;
        }
        /// <summary>Physical start of this frame, never used as composition order.</summary>
        public long Offset { get; }
        /// <summary>Whether a frame, EOF or error has been resolved.</summary>
        public bool IsComplete { get; private set; }
        /// <summary>Whether a native operation failed.</summary>
        public bool HasFailure { get; private set; }
        /// <summary>Diagnostic for a failed native read.</summary>
        public string Error { get; private set; }
        /// <summary>True only for an empty range with no partial frame bytes.</summary>
        public bool EndOfFile { get; private set; }
        /// <summary>Validated next frame offset, or this start when no complete frame exists.</summary>
        public long NextOffset { get { return Offset + (Result == null ? 0 : Result.ConsumedBytes); } }
        /// <summary>Hashes the exact encoded frame; no canonical reserialization can hide byte differences.</summary>
        public string Fingerprint { get { if (Result == null || Result.Status != PaintStoreReadStatus.Complete) throw new InvalidOperationException("No intact paint frame."); return PaintStoreSha256.Hash(Buffer, 0, Result.ConsumedBytes); } }
        /// <summary>Borrows the decoded outcome until this frame reader is disposed.</summary>
        [NativeBorrowedReturn] public PaintStoreReadResult GetResult() { if (Result == null) throw new InvalidOperationException("No decoded frame."); return Result; }
        /// <summary>Advances at most one asynchronous read completion and framing boundary.</summary>
        public void Advance() {
            if (IsComplete) return;
            if (!Io.HasExclusiveLease) { Fail("Paint file lease was lost."); return; }
            if (Operation == null) {
                long remaining = Limit - Offset - Buffered;
                if (remaining == 0) { FinishTail(); return; }
                Requested = (int)Math.Min((long)Needed - Buffered, remaining);
                Operation = Io.BeginRead(Offset + Buffered, Requested); return;
            }
            Operation.Advance(); if (Operation.Status == PaintStoreIoStatus.Pending) return;
            try {
                if (Operation.Status != PaintStoreIoStatus.Succeeded) { Fail(Operation.Error); return; }
                int count = Operation.Count;
                if (Operation.Offset != Offset + Buffered || count < 0 || count > Requested) { Fail("Invalid native paint read result."); return; }
                if (count == 0) { Fail("Paint read made no progress before its captured end."); return; }
                byte[] bytes = Operation.GetBytes();
                if (bytes == null || bytes.Length != count) { Fail("Incomplete native paint read buffer."); return; }
                Array.Copy(bytes, 0, Buffer, Buffered, count); Buffered += count;
            } finally { NativeOwnership.DisposeAndRelease(ref Operation); }
            if (Buffered != Needed) return;
            PaintStoreReadResult decoded = Decode();
            if (decoded.Status != PaintStoreReadStatus.Incomplete) { NativeOwnership.DisposeAndRelease(ref Result); Result = decoded; decoded = null; IsComplete = true; return; }
            NativeOwnership.DisposeAndRelease(ref decoded);
            long header = PaintStoreBinary.Read32(Buffer, 16), next = Buffered < header ? header : header + PaintStoreBinary.Read32(Buffer, 20) + 12;
            if (Offset == 0 || next <= Buffered || next > Maximum) { Fail("Invalid paint framing progress."); return; }
            Needed = (int)next;
        }
        /// <summary>Classifies the captured tail without pretending it is a confirmed transaction.</summary>
        void FinishTail() {
            if (Buffered == 0) EndOfFile = true;
            else { NativeOwnership.DisposeAndRelease(ref Result); Result = Decode(); }
            IsComplete = true;
        }
        /// <summary>Decodes only bytes currently present under the configured allocation bound.</summary>
        [NativeOwnedReturn] PaintStoreReadResult Decode() { return Offset == 0 ? PaintStoreFormat.DecodeHeader(Buffer, 0, Buffered) : PaintStoreFormat.DecodeRecord(Buffer, 0, Buffered, Maximum); }
        /// <summary>Stops a failed read without modifying any file bytes.</summary>
        void Fail(string error) { HasFailure = true; Error = error; IsComplete = true; }
        /// <summary>Ends all borrows and releases bounded native request/frame buffers.</summary>
        public void Dispose() { NativeOwnership.DisposeAndRelease(ref Operation); NativeOwnership.DisposeAndRelease(ref Result); NativeOwnership.Release(ref Buffer); }
    }
}
