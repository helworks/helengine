namespace helengine.painting.tests {
    /// <summary>Fault-injected byte storage with separate volatile and durable contents for coordinator tests.</summary>
    public sealed class MemoryPaintStoreIo : IPaintStoreIo, IDisposable {
        /// <summary>Actual currently visible bytes.</summary>
        readonly List<byte> Bytes;
        /// <summary>Bytes retained by the last successful simulated storage flush.</summary>
        byte[] Durable;
        /// <summary>Constructs a durably published empty store header.</summary>
        public MemoryPaintStoreIo(string id) : this(PaintStoreFormat.EncodeHeader(id)) { }
        /// <summary>Reopens exact test bytes without interpreting the format.</summary>
        public MemoryPaintStoreIo(byte[] bytes) { Bytes = new List<byte>(bytes); Durable = (byte[])bytes.Clone(); }
        /// <summary>Visible file length.</summary>
        public long Length => Bytes.Count;
        /// <summary>Whether the test session retains the writer lease.</summary>
        public bool HasExclusiveLease { get; set; } = true;
        /// <summary>Specific flush request kept pending until this value changes.</summary>
        public int HoldFlushNumber;
        /// <summary>Specific flush request that fails with an uncertain physical outcome.</summary>
        public int FailFlushNumber;
        /// <summary>Specific append request that fails after a caller-selected torn prefix.</summary>
        public int FailAppendNumber;
        /// <summary>Bytes copied before an injected append failure.</summary>
        public int TornAppendBytes;
        /// <summary>Number of requested durability barriers.</summary>
        public int FlushStarted;
        /// <summary>Number of requested appends.</summary>
        public int AppendStarted;
        /// <summary>Maximum allowed short-read chunk, independent of the request size.</summary>
        public int ReadChunk = int.MaxValue;
        /// <summary>Begins a read whose bytes become visible only when advanced.</summary>
        public IPaintStoreIoOperation BeginRead(long offset, int count) { return new MemoryPaintStoreOperation(this, 0, offset, count, null, 0); }
        /// <summary>Copies caller bytes immediately to model the native ownership boundary.</summary>
        public IPaintStoreIoOperation BeginAppend(byte[] bytes) { return new MemoryPaintStoreOperation(this, 1, Bytes.Count, bytes.Length, (byte[])bytes.Clone(), ++AppendStarted); }
        /// <summary>Schedules a durability barrier without completing it synchronously.</summary>
        public IPaintStoreIoOperation BeginFlush() { return new MemoryPaintStoreOperation(this, 2, 0, 0, null, ++FlushStarted); }
        /// <summary>Executes only test storage effects; no production transaction semantics are mocked here.</summary>
        internal void Complete(MemoryPaintStoreOperation operation) {
            if (operation.Kind == 2 && operation.Number == HoldFlushNumber) return;
            if (!HasExclusiveLease) { operation.Fail("Lease lost."); return; }
            if (operation.Kind == 0) {
                if (operation.Offset < 0 || operation.Offset > Bytes.Count) { operation.Fail("Bad read offset."); return; }
                int count = Math.Min(Math.Min(operation.Requested, ReadChunk), Bytes.Count - (int)operation.Offset);
                operation.Succeed(Bytes.GetRange((int)operation.Offset, count).ToArray(), count);
            } else if (operation.Kind == 1) {
                if (operation.Number == FailAppendNumber) { Bytes.AddRange(operation.Input.Take(TornAppendBytes)); operation.Fail("Injected torn append."); return; }
                Bytes.AddRange(operation.Input); operation.Succeed(null, operation.Requested);
            } else {
                if (operation.Number == FailFlushNumber) { operation.Fail("Injected flush failure."); return; }
                Durable = Bytes.ToArray(); operation.Succeed(null, 0);
            }
        }
        /// <summary>Returns current visible bytes for independent corruption/truncation fixtures.</summary>
        public byte[] Snapshot() { return Bytes.ToArray(); }
        /// <summary>Simulates either loss or survival of writes whose final flush result was uncertain.</summary>
        public MemoryPaintStoreIo Crash(bool keepUnflushed) { return new MemoryPaintStoreIo(keepUnflushed ? Bytes.ToArray() : Durable); }
        /// <summary>Test storage owns no external resources.</summary>
        public void Dispose() { }
    }
}
