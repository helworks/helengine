namespace helengine.painting {
    /// <summary>Single append coordinator with reordered data, dependency-closed ordered commits and two durability barriers.</summary>
    public sealed class PaintStoreWriter : IDisposable {
        /// <summary>Borrowed native exclusive append session.</summary>
        readonly IPaintStoreIo Io;
        /// <summary>Owned event/byte admission ledger.</summary>
        [NativeOwnedMember] PaintStoreAdmissionWindow Window;
        /// <summary>Owned bounded pending transactions whose source bytes survive every pre-confirmation failure.</summary>
        [NativeOwnedMember] PaintStoreTransaction[] Events;
        /// <summary>Owned current native operation.</summary>
        [NativeOwnedMember] IPaintStoreIoOperation Operation;
        /// <summary>Owned bounded lookup rejecting old confirmed retries before any bytes are appended.</summary>
        [NativeOwnedMember] PaintStoreRecordFinder IdentityLookup;
        /// <summary>Owned prospective confirmation.</summary>
        [NativeOwnedMember] PaintStoreRecord Candidate;
        /// <summary>Owned bounded pre-publication dependency verifier.</summary>
        [NativeOwnedMember] PaintStoreRecovery Verification;
        /// <summary>Owned exact encoded manifest while publishing it.</summary>
        [NativeOwnedMember] byte[] ManifestBytes;
        /// <summary>Owned exact encoded confirmation until its durability is known.</summary>
        [NativeOwnedMember] byte[] CommitBytes;
        /// <summary>Maximum single encoded frame size.</summary>
        readonly int MaximumRecordBytes;
        /// <summary>Bounded member count chosen so a manifest fits one frame.</summary>
        readonly int MaximumMembers;
        /// <summary>Maximum source-byte reservation permitted by writer policy.</summary>
        readonly long MaximumSourceBytes;
        /// <summary>Current operation phase: data, manifest, data flush, verify, commit, commit flush.</summary>
        int Phase;
        /// <summary>Sequence whose current I/O is being processed.</summary>
        long ActiveSequence;
        /// <summary>Expected append position protected by the exclusive session.</summary>
        long ExpectedOffset;
        /// <summary>Exact append count required for successful framing.</summary>
        int ExpectedCount;
        /// <summary>Whether commit append has been attempted, making subsequent failure indeterminate.</summary>
        bool CommitAttempted;
        /// <summary>Last confirmed hash-chain identity.</summary>
        string LastCommitId;
        /// <summary>Last confirmed exact encoded hash.</summary>
        string LastCommitHash;
        /// <summary>Last confirmed transaction identity, rejecting the immediate retry after uncertain completion.</summary>
        string LastTransactionId;
        /// <summary>Opens only over a fully verified stable file, refusing torn tails until explicit native repair.</summary>
        public PaintStoreWriter([NativeRetainsBorrow] IPaintStoreIo io, [NativeNoEscape] PaintStoreWriterOptions options, [NativeNoEscape] PaintStoreRecovery recovered) {
            if (io == null || options == null || recovered == null || !io.HasExclusiveLease || !recovered.IsComplete || recovered.HasFailure || recovered.HasIncompleteTail || recovered.FileId == null || recovered.CapturedLength != io.Length || options.MaximumRecordBytes < 228 || options.ControlReserveBytes < 16L * options.MaximumRecordBytes) throw new ArgumentException("Writer requires verified framing, exclusive access and bounded verification reserve.");
            Io = io; MaximumRecordBytes = options.MaximumRecordBytes; MaximumMembers = (MaximumRecordBytes - 108) / 64;
            MaximumSourceBytes = (options.MaximumPendingBytes - options.ControlReserveBytes) / 2;
            LastCommitId = recovered.LastCommitId; LastCommitHash = recovered.LastCommitHash; LastTransactionId = recovered.LastTransactionId;
            try { Window = new PaintStoreAdmissionWindow(options, recovered.LastConfirmedSequence); Events = new PaintStoreTransaction[options.MaximumUnconfirmedEvents]; }
            catch { Dispose(); throw; }
        }
        /// <summary>Number of admitted events whose final confirmation is not acknowledged.</summary>
        public int PendingCount { get { return Window.Count; } }
        /// <summary>Last acknowledged durable sequence, never advanced by physical completion alone.</summary>
        public long LastConfirmedSequence { get { return Window.LastDurableSequence; } }
        /// <summary>Whether verification or native I/O failed; sources remain owned for explicit recovery.</summary>
        public bool HasFailure { get; private set; }
        /// <summary>Whether a failed commit may already exist on durable storage and must be resolved by reopening.</summary>
        public bool IsIndeterminate { get; private set; }
        /// <summary>Visible failure diagnostic.</summary>
        public string Error { get; private set; }
        /// <summary>Reserves both retained and backend-copy data capacity before accepting event payloads.</summary>
        public bool TryBegin(string transactionId, string manifestId, string commitId, long maximumDataBytes, out long sequence) {
            sequence = 0; if (HasFailure) return false;
            if (transactionId == LastTransactionId) throw new InvalidOperationException("Paint transaction is already confirmed; recover its existing result instead of duplicating it.");
            if (maximumDataBytes < 1 || maximumDataBytes > MaximumSourceBytes) throw new ArgumentOutOfRangeException(nameof(maximumDataBytes));
            PaintStoreTransaction next = new PaintStoreTransaction(transactionId, manifestId, commitId, maximumDataBytes, MaximumMembers);
            try {
                if (!Window.TryReserve(transactionId, maximumDataBytes * 2, out sequence)) return false;
                next.Admit(sequence); Events[Slot(sequence)] = next; next = null; return true;
            } finally { NativeOwnership.DisposeAndRelease(ref next); }
        }
        /// <summary>Copies only actual validated framed data within a previously accepted reservation.</summary>
        public void AddRecord(long sequence, PaintStoreRecordKind kind, string id, [NativeNoEscape] string[] dependencies, [NativeNoEscape] byte[] payload) {
            if (HasFailure) throw new InvalidOperationException(Error);
            GetEvent(sequence).Add(kind, id, dependencies, payload, MaximumRecordBytes);
        }
        /// <summary>Marks producer preparation complete; a later event can become writable before an earlier one.</summary>
        public void Seal(long sequence) { if (HasFailure) throw new InvalidOperationException(Error); GetEvent(sequence).Seal(); }
        /// <summary>Blocks an explicitly canceled/failed producer without discarding or rebasing later events.</summary>
        public void BlockEvent(long sequence) { if (ActiveSequence == sequence && CommitAttempted) throw new InvalidOperationException("Paint confirmation is already in progress and cannot be canceled as unpublished."); Window.Block(sequence); }
        /// <summary>Resumes only a caller-resolved producer block; native failures require reopening/recovery.</summary>
        public void ResolveEvent(long sequence) { if (HasFailure) throw new InvalidOperationException(Error); Window.ResolveBlock(sequence); }
        /// <summary>Runs one bounded native completion or dependency-validation step.</summary>
        public void Advance() {
            if (HasFailure || Window.Count == 0) return;
            if (Window.BlockedSequence != 0 && Phase >= 2 && Phase <= 4 && ActiveSequence >= Window.BlockedSequence && !CommitAttempted) return;
            try {
                if (!Io.HasExclusiveLease) throw new InvalidOperationException("Paint writer lease was lost.");
                if (Phase == 4) { AdvanceVerification(); return; }
                if (Phase == 7) { AdvanceIdentityCheck(); return; }
                if (Operation != null) {
                    Operation.Advance(); if (Operation.Status == PaintStoreIoStatus.Pending) return;
                    if (Operation.Status != PaintStoreIoStatus.Succeeded) throw new InvalidOperationException(Operation.Error);
                    if ((Phase == 1 || Phase == 2 || Phase == 5) && (Operation.Offset != ExpectedOffset || Operation.Count != ExpectedCount)) throw new InvalidOperationException("Short or misplaced paint append.");
                    NativeOwnership.DisposeAndRelease(ref Operation); FinishOperation(); return;
                }
                ScheduleData();
            } catch (Exception error) {
                try { HasFailure = true; IsIndeterminate = CommitAttempted; Error = error.Message; Window.Block(ActiveSequence == 0 ? LastConfirmedSequence + 1 : ActiveSequence); }
                finally { NativeOwnership.Delete(error); }
            }
        }
        /// <summary>Prioritizes a ready head's confirmation while allowing later prepared data to pass a delayed head.</summary>
        void ScheduleData() {
            PaintStoreTransaction head = GetEvent(LastConfirmedSequence + 1);
            long blocked = Window.BlockedSequence; if (blocked != 0 && head.Sequence >= blocked) return;
            if (head.IsSealed && head.WrittenCount == head.Count) { ActiveSequence = head.Sequence; BeginManifest(head); return; }
            for (int i = 0; i < Window.Count; i++) {
                PaintStoreTransaction item = GetEvent(LastConfirmedSequence + i + 1);
                if (blocked != 0 && item.Sequence >= blocked) return;
                if (item.IsSealed && item.WrittenCount < item.Count) {
                    ActiveSequence = item.Sequence;
                    if (!item.IdentityChecked) { NativeOwnership.DisposeAndRelease(ref IdentityLookup); IdentityLookup = new PaintStoreRecordFinder(Io, item.Id, true, Io.Length, MaximumRecordBytes); Phase = 7; return; }
                    BeginAppend(item.GetMember(item.WrittenCount).GetBytes(), 1); return;
                }
            }
        }
        /// <summary>Rejects an older confirmed retry before it can append an orphaned data/manifest copy.</summary>
        void AdvanceIdentityCheck() {
            IdentityLookup.Advance(); if (!IdentityLookup.IsComplete) return;
            if (IdentityLookup.HasFailure || IdentityLookup.Found) throw new InvalidOperationException("Paint transaction already exists or its lookup failed; no retry bytes were appended.");
            GetEvent(ActiveSequence).MarkIdentityChecked(); NativeOwnership.DisposeAndRelease(ref IdentityLookup); Phase = 0; ActiveSequence = 0;
        }
        /// <summary>Appends the exact membership declaration before the data durability barrier.</summary>
        void BeginManifest([NativeNoEscape] PaintStoreTransaction item) {
            PaintStoreManifest manifest = item.CreateManifest(); PaintStoreRecord record = null;
            try { record = manifest.CreateRecord(item.ManifestId, item.Id, item.Sequence); NativeOwnership.Release(ref ManifestBytes); ManifestBytes = PaintStoreFormat.EncodeRecord(record, MaximumRecordBytes); }
            finally { NativeOwnership.DisposeAndRelease(ref record); NativeOwnership.DisposeAndRelease(ref manifest); }
            BeginAppend(ManifestBytes, 2);
        }
        /// <summary>Transitions only after successful exact writes or native durability acknowledgement.</summary>
        void FinishOperation() {
            PaintStoreTransaction item = GetEvent(ActiveSequence);
            if (Phase == 1) { item.MarkWritten(); if (item.WrittenCount == item.Count) Window.MarkWritten(item.Sequence); Phase = 0; }
            else if (Phase == 2) { NativeOwnership.DisposeAndRelease(ref Operation); Operation = Io.BeginFlush(); Phase = 3; }
            else if (Phase == 3) {
                PaintStoreCommit link = new PaintStoreCommit(item.ManifestId, PaintStoreSha256.Hash(ManifestBytes), LastCommitId, LastCommitHash);
                try { NativeOwnership.DisposeAndRelease(ref Candidate); Candidate = link.CreateRecord(item.CommitId, item.Id, item.Sequence); NativeOwnership.Release(ref CommitBytes); CommitBytes = PaintStoreFormat.EncodeRecord(Candidate, MaximumRecordBytes); }
                finally { NativeOwnership.Release(ref link); }
                NativeOwnership.DisposeAndRelease(ref Verification); Verification = new PaintStoreRecovery(Io, MaximumRecordBytes, Candidate); Phase = 4;
            } else if (Phase == 5) { NativeOwnership.DisposeAndRelease(ref Operation); Operation = Io.BeginFlush(); Phase = 6; }
            else if (Phase == 6) {
                LastCommitId = item.CommitId; LastCommitHash = PaintStoreSha256.Hash(CommitBytes); LastTransactionId = item.Id;
                int completedSlot = Slot(item.Sequence); Window.ConfirmDurable(item.Sequence);
                NativeOwnership.DisposeAndDelete(Events[completedSlot]); Events[completedSlot] = null;
                NativeOwnership.DisposeAndRelease(ref Candidate); NativeOwnership.Release(ref ManifestBytes); NativeOwnership.Release(ref CommitBytes);
                Phase = 0; ActiveSequence = 0; CommitAttempted = false;
            } else throw new InvalidOperationException("Invalid paint writer phase.");
        }
        /// <summary>Publishes a commit only after its stored manifest and complete dependency closure validate.</summary>
        void AdvanceVerification() {
            Verification.Advance(); if (!Verification.IsComplete) return;
            if (Verification.HasFailure || !Verification.CandidateValidated) throw new InvalidOperationException("Paint dependency verification failed: " + Verification.Error);
            NativeOwnership.DisposeAndRelease(ref Verification); CommitAttempted = true; BeginAppend(CommitBytes, 5);
        }
        /// <summary>Starts a serialized append, tracking exact range rather than trusting completion ordering.</summary>
        void BeginAppend([NativeNoEscape] byte[] bytes, int phase) { ExpectedOffset = Io.Length; ExpectedCount = bytes.Length; Phase = phase; NativeOwnership.DisposeAndRelease(ref Operation); Operation = Io.BeginAppend(bytes); }
        /// <summary>Borrows a pending event after rejecting confirmed, missing or stale logical identities.</summary>
        [NativeBorrowedReturn] PaintStoreTransaction GetEvent(long sequence) {
            if (sequence <= LastConfirmedSequence || sequence - LastConfirmedSequence > Window.Count) throw new InvalidOperationException("Paint event is outside the admission window.");
            PaintStoreTransaction item = Events[Slot(sequence)]; if (item == null || item.Sequence != sequence) throw new InvalidOperationException("Missing admitted paint event."); return item;
        }
        /// <summary>Maps positive sequences to bounded reusable slots without changing their identities.</summary>
        int Slot(long sequence) { return (int)((sequence - 1) % Events.Length); }
        /// <summary>Explicitly ends this session and releases resident sources; persisted confirmations remain untouched.</summary>
        public void Dispose() {
            NativeOwnership.DisposeAndRelease(ref Operation); NativeOwnership.DisposeAndRelease(ref IdentityLookup); NativeOwnership.DisposeAndRelease(ref Verification); NativeOwnership.DisposeAndRelease(ref Candidate);
            NativeOwnership.DisposeItemsAndRelease(ref Events); NativeOwnership.DisposeAndRelease(ref Window); NativeOwnership.Release(ref ManifestBytes); NativeOwnership.Release(ref CommitBytes);
        }
    }
}
