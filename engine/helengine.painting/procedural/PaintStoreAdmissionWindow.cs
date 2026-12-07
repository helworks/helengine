namespace helengine.painting {
    /// <summary>Fixed-memory admission ledger; later writes never release slots across an unconfirmed predecessor.</summary>
    public sealed class PaintStoreAdmissionWindow : IDisposable {
        /// <summary>Owned fixed ring of pending canonical transaction identities.</summary>
        [NativeOwnedMember] string[] TransactionIds;
        /// <summary>Owned declared peak byte reservations for each pending transaction.</summary>
        [NativeOwnedMember] long[] Reservations;
        /// <summary>Owned physical-data completion state; it is not durability acknowledgement.</summary>
        [NativeOwnedMember] bool[] Written;
        /// <summary>Owned unresolved failure/cancellation flags, preserving every dependent reservation.</summary>
        [NativeOwnedMember] bool[] Blocks;
        /// <summary>Maximum sum of reserved byte-buffer capacity.</summary>
        readonly long MaximumBytes;
        /// <summary>Publication working memory which authored events cannot consume.</summary>
        readonly long ControlReserve;
        /// <summary>Ring position of the first unconfirmed event.</summary>
        int Head;
        /// <summary>Last assigned logical number; refused admissions never advance it.</summary>
        long LastAdmittedSequence;
        /// <summary>Copies policy values and allocates metadata only for the configured window.</summary>
        public PaintStoreAdmissionWindow([NativeNoEscape] PaintStoreWriterOptions options, long lastDurableSequence) {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (lastDurableSequence < 0) throw new ArgumentOutOfRangeException(nameof(lastDurableSequence));
            MaximumBytes = options.MaximumPendingBytes; ControlReserve = options.ControlReserveBytes;
            ReservedBytes = ControlReserve; LastDurableSequence = lastDurableSequence; LastAdmittedSequence = lastDurableSequence;
            try {
                TransactionIds = new string[options.MaximumUnconfirmedEvents]; Reservations = new long[options.MaximumUnconfirmedEvents];
                Written = new bool[options.MaximumUnconfirmedEvents]; Blocks = new bool[options.MaximumUnconfirmedEvents];
            } catch { Dispose(); throw; }
        }
        /// <summary>Pending events including physically completed events behind a gap.</summary>
        public int Count { get; private set; }
        /// <summary>Reserved byte-buffer capacity, including the fixed control reserve.</summary>
        public long ReservedBytes { get; private set; }
        /// <summary>Last contiguous event whose coordinator reported success of the final durability barrier.</summary>
        public long LastDurableSequence { get; private set; }
        /// <summary>Earliest unresolved event, or zero when no event blocks publication.</summary>
        public long BlockedSequence {
            get {
                CheckAlive();
                for (int i = 0; i < Count; i++) if (Blocks[RingIndex(i)]) return LastDurableSequence + i + 1;
                return 0;
            }
        }
        /// <summary>Reserves peak input/encoding/native-copy capacity before accepting payload ownership.</summary>
        public bool TryReserve(string transactionId, long peakBytes, out long sequence) {
            CheckAlive(); sequence = 0;
            if (!PaintStoreBinary.IsId(transactionId)) throw new ArgumentException("Invalid transaction identity.");
            if (peakBytes < 1 || peakBytes > MaximumBytes - ControlReserve) throw new ArgumentOutOfRangeException(nameof(peakBytes));
            for (int i = 0; i < Count; i++) if (TransactionIds[RingIndex(i)] == transactionId) throw new InvalidOperationException("Transaction is already admitted.");
            if (BlockedSequence != 0 || Count == TransactionIds.Length || peakBytes > MaximumBytes - ReservedBytes) return false;
            if (LastAdmittedSequence == long.MaxValue) throw new InvalidOperationException("Paint logical sequence exhausted.");
            int at = RingIndex(Count);
            TransactionIds[at] = transactionId; Reservations[at] = peakBytes; Written[at] = false; Blocks[at] = false;
            LastAdmittedSequence++; sequence = LastAdmittedSequence; Count++; ReservedBytes += peakBytes; return true;
        }
        /// <summary>Marks physically appended data without freeing event or byte admission capacity.</summary>
        public void MarkWritten(long sequence) { CheckAlive(); Written[Find(sequence)] = true; }
        /// <summary>Retains the blocking event and all dependents; publication must not silently skip it.</summary>
        public void Block(long sequence) { CheckAlive(); Blocks[Find(sequence)] = true; }
        /// <summary>Clears only an explicitly resolved failure; other blocked events remain blocked.</summary>
        public void ResolveBlock(long sequence) {
            CheckAlive(); int at = Find(sequence);
            if (!Blocks[at]) throw new InvalidOperationException("Paint event has no unresolved block.");
            Blocks[at] = false;
        }
        /// <summary>Releases one contiguous event only after the coordinator has verified dependency closure and both durability barriers.</summary>
        public void ConfirmDurable(long sequence) {
            CheckAlive(); int at = Find(sequence);
            if (at != Head || !Written[at] || Blocks[at]) throw new InvalidOperationException("Cannot confirm a missing, unordered, blocked or unwritten paint event.");
            ReservedBytes -= Reservations[at]; TransactionIds[at] = null; Reservations[at] = 0; Written[at] = false; Blocks[at] = false;
            Count--; LastDurableSequence = sequence; Head = Head + 1 == TransactionIds.Length ? 0 : Head + 1;
        }
        /// <summary>Reads an admitted identity without constructing a store-wide transaction dictionary.</summary>
        public string GetTransactionId(long sequence) { CheckAlive(); return TransactionIds[Find(sequence)]; }
        /// <summary>Releases only in-memory ledger storage; callers must retain accepted payloads elsewhere until disposition is explicit.</summary>
        public void Dispose() {
            NativeOwnership.Release(ref TransactionIds); NativeOwnership.Release(ref Reservations);
            NativeOwnership.Release(ref Written); NativeOwnership.Release(ref Blocks);
        }
        /// <summary>Maps a live sequence to a fixed slot without reusing confirmed logical identities.</summary>
        int Find(long sequence) {
            if (sequence <= LastDurableSequence || sequence > LastAdmittedSequence) throw new InvalidOperationException("Paint event is not in the pending window.");
            return RingIndex((int)(sequence - LastDurableSequence - 1));
        }
        /// <summary>Computes a ring index with widened addition to avoid signed integer overflow.</summary>
        int RingIndex(int distance) { return (int)(((long)Head + distance) % TransactionIds.Length); }
        /// <summary>Rejects calls after the ledger was disposed.</summary>
        void CheckAlive() { if (TransactionIds == null) throw new ObjectDisposedException(nameof(PaintStoreAdmissionWindow)); }
    }
}
