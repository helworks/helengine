namespace helengine.painting.tests {
    /// <summary>One manually advanced operation on the test byte backend.</summary>
    public sealed class MemoryPaintStoreOperation : IPaintStoreIoOperation {
        /// <summary>Borrowed test backend.</summary>
        readonly MemoryPaintStoreIo Backend;
        /// <summary>Completed read buffer.</summary>
        byte[] Output;
        /// <summary>Captures one test request without executing it.</summary>
        internal MemoryPaintStoreOperation(MemoryPaintStoreIo backend, int kind, long offset, int requested, byte[] input, int number) { Backend = backend; Kind = kind; Offset = offset; Requested = requested; Input = input; Number = number; }
        /// <summary>Zero for read, one for append, two for flush.</summary>
        internal int Kind { get; }
        /// <summary>Ordinal used only for fault injection.</summary>
        internal int Number { get; }
        /// <summary>Requested transfer size.</summary>
        internal int Requested { get; }
        /// <summary>Backend-owned copy of input bytes.</summary>
        internal byte[] Input { get; }
        /// <summary>Actual transfer start.</summary>
        public long Offset { get; }
        /// <summary>Actual completed count.</summary>
        public int Count { get; private set; }
        /// <summary>Pending until the request's storage effects run.</summary>
        public PaintStoreIoStatus Status { get; private set; }
        /// <summary>Injected failure diagnostic.</summary>
        public string Error { get; private set; }
        /// <summary>Polls the test worker once.</summary>
        public void Advance() { if (Status == PaintStoreIoStatus.Pending) Backend.Complete(this); }
        /// <summary>Returns the backend-owned read output.</summary>
        public byte[] GetBytes() { return Output; }
        /// <summary>Completes a real test byte operation.</summary>
        internal void Succeed(byte[] output, int count) { Output = output; Count = count; Status = PaintStoreIoStatus.Succeeded; }
        /// <summary>Records a fault without pretending a partial append did not happen.</summary>
        internal void Fail(string error) { Error = error; Status = PaintStoreIoStatus.Failed; }
        /// <summary>Test operations own no native handles.</summary>
        public void Dispose() { }
    }
}
