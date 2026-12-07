namespace helengine.painting {
    /// <summary>Immutable framed data; physical placement is deliberately absent from its identity.</summary>
    public sealed class PaintStoreRecord : IDisposable {
        /// <summary>Owned canonical dependency UUIDs.</summary>
        [NativeOwnedMember] string[] Dependencies;
        /// <summary>Owned bounded payload bytes, independent of producer buffers.</summary>
        [NativeOwnedMember] byte[] Payload;
        /// <summary>Copies validated data; admission must reserve this copy before constructing the record.</summary>
        public PaintStoreRecord(PaintStoreRecordKind kind, string recordId, string transactionId, long logicalSequence, [NativeNoEscape] string[] dependencies, [NativeNoEscape] byte[] payload) {
            if ((int)kind < 1 || (int)kind > 13 || !PaintStoreBinary.IsId(recordId) || !PaintStoreBinary.IsId(transactionId) || logicalSequence < 1 || dependencies == null || payload == null) throw new ArgumentException("Invalid paint record metadata.");
            for (int i = 0; i < dependencies.Length; i++) {
                if (!PaintStoreBinary.IsId(dependencies[i]) || dependencies[i] == recordId) throw new ArgumentException("Invalid or self-referencing paint dependency.");
                if (i > 0 && PaintStoreBinary.CompareIds(dependencies[i - 1], dependencies[i]) >= 0) throw new ArgumentException("Paint dependencies must be unique and in canonical identity order.");
            }
            Kind = kind; RecordId = recordId; TransactionId = transactionId; LogicalSequence = logicalSequence;
            try {
                Dependencies = new string[dependencies.Length]; Array.Copy(dependencies, Dependencies, dependencies.Length);
                Payload = new byte[payload.Length]; Array.Copy(payload, Payload, payload.Length);
            } catch { Dispose(); throw; }
        }
        /// <summary>Version-one record semantics.</summary>
        public PaintStoreRecordKind Kind { get; }
        /// <summary>Stable canonical record UUID.</summary>
        public string RecordId { get; }
        /// <summary>Stable canonical transaction UUID.</summary>
        public string TransactionId { get; }
        /// <summary>Logical event order; unrelated to offset or completion time.</summary>
        public long LogicalSequence { get; }
        /// <summary>Number of explicit direct dependencies.</summary>
        public int DependencyCount { get { CheckAlive(); return Dependencies.Length; } }
        /// <summary>Payload length before envelope framing.</summary>
        public int PayloadLength { get { CheckAlive(); return Payload.Length; } }
        /// <summary>Returns an immutable canonical dependency identity.</summary>
        public string GetDependency(int index) { CheckAlive(); return Dependencies[index]; }
        /// <summary>Copies payload bytes into an already allocated destination.</summary>
        public void CopyPayloadTo([NativeNoEscape] byte[] destination, int offset) { CheckAlive(); Array.Copy(Payload, 0, destination, offset, Payload.Length); }
        /// <summary>Returns an independently owned payload copy for a bounded consumer.</summary>
        [NativeOwnedReturn] public byte[] CopyPayload() {
            CheckAlive(); byte[] result = new byte[Payload.Length]; Array.Copy(Payload, result, Payload.Length); return result;
        }
        /// <summary>Releases resident copies without affecting any persistent record.</summary>
        public void Dispose() { NativeOwnership.Release(ref Dependencies); NativeOwnership.Release(ref Payload); }
        /// <summary>Rejects use after ownership was released.</summary>
        void CheckAlive() { if (Payload == null) throw new ObjectDisposedException(nameof(PaintStoreRecord)); }
    }
}
