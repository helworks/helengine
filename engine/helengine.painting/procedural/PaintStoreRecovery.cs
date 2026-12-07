namespace helengine.painting {
    /// <summary>Verifies an ordered commit chain and dependency closure with bounded repeated range scans, independent of indices.</summary>
    public sealed class PaintStoreRecovery : IDisposable {
        /// <summary>Borrowed exclusive native session for all bounded reads.</summary>
        readonly IPaintStoreIo Io;
        /// <summary>Optional borrowed prospective commit, checked but never reported as an on-disk confirmation.</summary>
        readonly PaintStoreRecord Candidate;
        /// <summary>Maximum frame size accepted by this recovery policy.</summary>
        readonly int Maximum;
        /// <summary>Owned physical scan frame.</summary>
        [NativeOwnedMember] PaintStoreFrameReader Scan;
        /// <summary>Owned temporary lookup reused for commit and manifest references.</summary>
        [NativeOwnedMember] PaintStoreRecordFinder Lookup;
        /// <summary>Owned current member lookup, retaining its record during dependency verification.</summary>
        [NativeOwnedMember] PaintStoreRecordFinder Member;
        /// <summary>Owned historical dependency lookup, retained during membership proof.</summary>
        [NativeOwnedMember] PaintStoreRecordFinder Dependency;
        /// <summary>Owned candidate transaction membership.</summary>
        [NativeOwnedMember] PaintStoreManifest Manifest;
        /// <summary>Owned parsed current commit links.</summary>
        [NativeOwnedMember] PaintStoreCommit Link;
        /// <summary>Owned historical dependency commit links.</summary>
        [NativeOwnedMember] PaintStoreCommit DependencyLink;
        /// <summary>Next physical frame position.</summary>
        long Cursor;
        /// <summary>Current validation phase.</summary>
        int Phase;
        /// <summary>Member position within a bounded manifest.</summary>
        int MemberIndex;
        /// <summary>Direct dependency position within the current member.</summary>
        int DependencyIndex;
        /// <summary>Identity of the commit under verification.</summary>
        string CurrentId;
        /// <summary>Transaction identity under verification.</summary>
        string CurrentTransaction;
        /// <summary>Exact physical commit hash for the next chain link.</summary>
        string CurrentHash;
        /// <summary>Logical sequence under verification.</summary>
        long CurrentSequence;
        /// <summary>Exclusive lookup limit preceding this commit.</summary>
        long CurrentOffset;
        /// <summary>Logical sequence of the prior commit proving one dependency's membership.</summary>
        long DependencySequence;
        /// <summary>Whether the current validation concerns a prospective rather than persisted commit.</summary>
        bool CheckingCandidate;
        /// <summary>Creates recovery of only actual file bytes.</summary>
        public PaintStoreRecovery([NativeRetainsBorrow] IPaintStoreIo io, int maximumRecordBytes) : this(io, maximumRecordBytes, null) { }
        /// <summary>Also validates a borrowed prospective commit after scanning actual bytes; it never advances the persisted result.</summary>
        public PaintStoreRecovery([NativeRetainsBorrow] IPaintStoreIo io, int maximumRecordBytes, [NativeRetainsBorrow] PaintStoreRecord candidate) {
            if (io == null || !io.HasExclusiveLease || maximumRecordBytes < 228 || candidate != null && candidate.Kind != PaintStoreRecordKind.Commit) throw new ArgumentException("Invalid paint recovery session.");
            Io = io; Maximum = maximumRecordBytes; Candidate = candidate; CapturedLength = io.Length;
            LastCommitId = PaintStoreHashBytes.ZeroId; LastCommitHash = PaintStoreHashBytes.ZeroHash;
        }
        /// <summary>Length held stable by the exclusive session for this recovery.</summary>
        public long CapturedLength { get; }
        /// <summary>Whether recovery reached EOF or an explicit failure.</summary>
        public bool IsComplete { get; private set; }
        /// <summary>Whether authoritative integrity, dependencies or native I/O failed.</summary>
        public bool HasFailure { get; private set; }
        /// <summary>Diagnostic explaining why publication must stop.</summary>
        public string Error { get; private set; }
        /// <summary>Whether actual bytes ended inside a frame; this is not permission to truncate without the exclusive repair protocol.</summary>
        public bool HasIncompleteTail { get; private set; }
        /// <summary>Whether the prospective commit's membership and dependencies were verified.</summary>
        public bool CandidateValidated { get; private set; }
        /// <summary>Identity from the validated file header.</summary>
        public string FileId { get; private set; }
        /// <summary>Last complete dependency-closed on-disk confirmation.</summary>
        public long LastConfirmedSequence { get; private set; }
        /// <summary>Physical end of that confirmation, or 64 after a valid genesis header.</summary>
        public long LastConfirmedEnd { get; private set; }
        /// <summary>Last actual commit identity.</summary>
        public string LastCommitId { get; private set; }
        /// <summary>Hash of the last actual encoded commit.</summary>
        public string LastCommitHash { get; private set; }
        /// <summary>Last actual transaction identity, used to reject duplicate immediate retries.</summary>
        public string LastTransactionId { get; private set; }
        /// <summary>Runs one bounded read/proof step; exceptions become explicit failed recovery, not successful fallback.</summary>
        public void Advance() {
            if (IsComplete) return;
            try {
                if (!Io.HasExclusiveLease || Io.Length != CapturedLength) throw new InvalidOperationException("Paint file changed during recovery.");
                if (Phase == 0) AdvanceScan();
                else if (Phase == 1) AdvanceDuplicateCheck();
                else if (Phase == 2) AdvanceManifest();
                else if (Phase == 3) StartMember();
                else if (Phase == 4) AdvanceMember();
                else if (Phase == 5) StartDependency();
                else if (Phase == 6) AdvanceDependency();
                else if (Phase == 7) AdvanceDependencyCommit();
                else if (Phase == 8) AdvanceDependencyManifest();
                else if (Phase == 9) AdvanceCommitIdentity();
            } catch (Exception error) {
                try { Error = error.Message; HasFailure = true; IsComplete = true; }
                finally { NativeOwnership.Delete(error); }
            }
        }
        /// <summary>Scans physical records while treating only verified commit records as publication.</summary>
        void AdvanceScan() {
            if (Cursor == CapturedLength && FileId != null) {
                if (Candidate == null) { IsComplete = true; return; }
                CheckingCandidate = true; StartCommit(Candidate, null, CapturedLength); return;
            }
            if (Scan == null) { Scan = new PaintStoreFrameReader(Io, Cursor, CapturedLength, Maximum); return; }
            Scan.Advance(); if (!Scan.IsComplete) return;
            if (Scan.HasFailure) throw new InvalidOperationException(Scan.Error);
            if (Scan.EndOfFile) throw new FormatException("Missing paint file header.");
            PaintStoreReadResult result = Scan.GetResult();
            if (result.Status == PaintStoreReadStatus.Incomplete) {
                if (FileId == null || Candidate != null) throw new FormatException("Incomplete paint framing prevents publication.");
                HasIncompleteTail = true; IsComplete = true; return;
            }
            if (result.Status != PaintStoreReadStatus.Complete && result.Status != PaintStoreReadStatus.Skipped && result.Status != PaintStoreReadStatus.DiscardedCache) throw new FormatException("Corrupt or unsupported paint frame.");
            if (Cursor == 0) { FileId = result.FileId; LastConfirmedEnd = 64; MoveScan(); return; }
            if (result.Status == PaintStoreReadStatus.Complete && result.GetRecord().Kind == PaintStoreRecordKind.Commit) { StartCommit(result.GetRecord(), Scan.Fingerprint, Cursor); return; }
            MoveScan();
        }
        /// <summary>Checks monotonic sequence and exact chain links before scanning a manifest.</summary>
        void StartCommit([NativeNoEscape] PaintStoreRecord record, string hash, long offset) {
            if (LastConfirmedSequence == long.MaxValue || record.LogicalSequence != LastConfirmedSequence + 1) throw new FormatException("Unordered paint commit sequence.");
            NativeOwnership.Release(ref Link); Link = PaintStoreCommit.Decode(record);
            if (Link.PreviousId != LastCommitId || Link.PreviousHash != LastCommitHash) throw new FormatException("Broken paint commit chain.");
            CurrentId = record.RecordId; CurrentTransaction = record.TransactionId; CurrentSequence = record.LogicalSequence; CurrentHash = hash; CurrentOffset = offset;
            NativeOwnership.DisposeAndRelease(ref Lookup); Lookup = new PaintStoreRecordFinder(Io, CurrentId, false, CurrentOffset, Maximum); Phase = 9;
        }
        /// <summary>Rejects any prior record carrying this commit identity, including non-adjacent commits.</summary>
        void AdvanceCommitIdentity() {
            Lookup.Advance(); if (!Lookup.IsComplete) return;
            if (Lookup.HasFailure || Lookup.Found) throw new FormatException("Conflicting paint commit record identity.");
            NativeOwnership.DisposeAndRelease(ref Lookup);
            Lookup = new PaintStoreRecordFinder(Io, CurrentTransaction, true, LastConfirmedEnd, Maximum); Phase = 1;
        }
        /// <summary>Rejects reuse of a previously committed transaction identity.</summary>
        void AdvanceDuplicateCheck() {
            Lookup.Advance(); if (!Lookup.IsComplete) return;
            if (Lookup.HasFailure || Lookup.Found) throw new FormatException("Conflicting committed paint transaction identity.");
            NativeOwnership.DisposeAndRelease(ref Lookup); Lookup = new PaintStoreRecordFinder(Io, Link.ManifestId, false, CurrentOffset, Maximum); Phase = 2;
        }
        /// <summary>Requires the exact manifest bytes referenced by the confirmation.</summary>
        void AdvanceManifest() {
            Lookup.Advance(); if (!Lookup.IsComplete) return;
            RequireFound(Lookup);
            PaintStoreRecord record = Lookup.GetRecord();
            if (record.TransactionId != CurrentTransaction || record.LogicalSequence != CurrentSequence || Lookup.Fingerprint != Link.ManifestHash) throw new FormatException("Paint manifest identity/hash mismatch.");
            NativeOwnership.DisposeAndRelease(ref Manifest); Manifest = PaintStoreManifest.Decode(record); NativeOwnership.DisposeAndRelease(ref Lookup); MemberIndex = 0; Phase = 3;
        }
        /// <summary>Loads one manifest member instead of retaining every historical object.</summary>
        void StartMember() {
            if (MemberIndex == Manifest.Count) { FinishCommit(); return; }
            NativeOwnership.DisposeAndRelease(ref Member); Member = new PaintStoreRecordFinder(Io, Manifest.GetId(MemberIndex), false, CurrentOffset, Maximum); Phase = 4;
        }
        /// <summary>Validates exact membership bytes before examining their declared dependencies.</summary>
        void AdvanceMember() {
            Member.Advance(); if (!Member.IsComplete) return; RequireFound(Member);
            PaintStoreRecord record = Member.GetRecord();
            if ((int)record.Kind >= 10 || record.TransactionId != CurrentTransaction || record.LogicalSequence != CurrentSequence || Member.Fingerprint != Manifest.GetHash(MemberIndex)) throw new FormatException("Paint transaction member mismatch.");
            DependencyIndex = 0; Phase = 5;
        }
        /// <summary>Internal dependencies close within this atomic set; external ones need proof in a prior confirmed set.</summary>
        void StartDependency() {
            PaintStoreRecord record = Member.GetRecord();
            if (DependencyIndex == record.DependencyCount) { NativeOwnership.DisposeAndRelease(ref Member); MemberIndex++; Phase = 3; return; }
            string id = record.GetDependency(DependencyIndex);
            if (Manifest.Find(id) >= 0) { DependencyIndex++; return; }
            NativeOwnership.DisposeAndRelease(ref Dependency); Dependency = new PaintStoreRecordFinder(Io, id, false, LastConfirmedEnd, Maximum); Phase = 6;
        }
        /// <summary>Finds the dependency's owning transaction before trusting its mere physical presence.</summary>
        void AdvanceDependency() {
            Dependency.Advance(); if (!Dependency.IsComplete) return; RequireFound(Dependency);
            PaintStoreRecord record = Dependency.GetRecord();
            if ((int)record.Kind >= 10) throw new FormatException("Invalid authored paint dependency kind.");
            NativeOwnership.DisposeAndRelease(ref Lookup); Lookup = new PaintStoreRecordFinder(Io, record.TransactionId, true, LastConfirmedEnd, Maximum); Phase = 7;
        }
        /// <summary>Uses only a commit within the already verified prefix as historical membership evidence.</summary>
        void AdvanceDependencyCommit() {
            Lookup.Advance(); if (!Lookup.IsComplete) return; RequireFound(Lookup);
            PaintStoreRecord record = Lookup.GetRecord(); DependencySequence = record.LogicalSequence;
            if (DependencySequence != Dependency.GetRecord().LogicalSequence) throw new FormatException("Paint dependency sequence mismatch.");
            NativeOwnership.Release(ref DependencyLink); DependencyLink = PaintStoreCommit.Decode(record); NativeOwnership.DisposeAndRelease(ref Lookup);
            NativeOwnership.DisposeAndRelease(ref Lookup); Lookup = new PaintStoreRecordFinder(Io, DependencyLink.ManifestId, false, LastConfirmedEnd, Maximum); Phase = 8;
        }
        /// <summary>Proves the historical record hash belongs to that prior confirmed manifest.</summary>
        void AdvanceDependencyManifest() {
            Lookup.Advance(); if (!Lookup.IsComplete) return; RequireFound(Lookup);
            PaintStoreRecord record = Lookup.GetRecord();
            if (Lookup.Fingerprint != DependencyLink.ManifestHash || record.TransactionId != Dependency.GetRecord().TransactionId || record.LogicalSequence != DependencySequence) throw new FormatException("Historical paint manifest mismatch.");
            PaintStoreManifest prior = PaintStoreManifest.Decode(record);
            try { int found = prior.Find(Dependency.GetRecord().RecordId); if (found < 0 || prior.GetHash(found) != Dependency.Fingerprint) throw new FormatException("Unconfirmed paint dependency."); }
            finally { NativeOwnership.DisposeAndRelease(ref prior); }
            NativeOwnership.DisposeAndRelease(ref Lookup); NativeOwnership.DisposeAndRelease(ref Dependency); NativeOwnership.Release(ref DependencyLink); DependencyIndex++; Phase = 5;
        }
        /// <summary>Publishes only verified actual commits; prospective validation is returned separately.</summary>
        void FinishCommit() {
            if (CheckingCandidate) { CandidateValidated = true; IsComplete = true; return; }
            LastConfirmedSequence = CurrentSequence; LastCommitId = CurrentId; LastCommitHash = CurrentHash; LastTransactionId = CurrentTransaction; LastConfirmedEnd = Scan.NextOffset;
            NativeOwnership.Release(ref Link); NativeOwnership.DisposeAndRelease(ref Manifest); MoveScan(); Phase = 0;
        }
        /// <summary>Moves to the next validated physical boundary.</summary>
        void MoveScan() { Cursor = Scan.NextOffset; NativeOwnership.DisposeAndRelease(ref Scan); }
        /// <summary>Rejects missing and corrupt lookup results with no dependency fallback.</summary>
        static void RequireFound([NativeNoEscape] PaintStoreRecordFinder finder) { if (finder.HasFailure || !finder.Found) throw new FormatException("Missing or corrupt paint dependency."); }
        /// <summary>Releases all bounded readers and manifests without mutating stored history.</summary>
        public void Dispose() {
            NativeOwnership.DisposeAndRelease(ref Scan); NativeOwnership.DisposeAndRelease(ref Lookup); NativeOwnership.DisposeAndRelease(ref Member); NativeOwnership.DisposeAndRelease(ref Dependency);
            NativeOwnership.DisposeAndRelease(ref Manifest); NativeOwnership.Release(ref Link); NativeOwnership.Release(ref DependencyLink);
        }
    }
}
