using helengine;
namespace helengine.core.tests.diagnostics {
    /// <summary>Publishes borrowed test data only after Advance and records deterministic cancellation.</summary>
    public sealed class ProfilingFileOperation : IUserFileOperation {
        /// <summary>Borrows the fake worker state.</summary>
        readonly ProfilingFileBackend Backend;
        /// <summary>Stores whether the owner has disposed this request.</summary>
        public bool WasDisposed;
        /// <summary>Borrows the backend controlling this request's completion.</summary>
        public ProfilingFileOperation(ProfilingFileBackend backend) { Backend = backend; }
        /// <summary>Stores the most recent explicit poll result.</summary>
        public UserFileOperationStatus Status { get; private set; }
        /// <summary>Returns the portable fake filesystem outcome.</summary>
        public UserFileError Error => Backend.Failure;
        /// <summary>Provides no redundant native error message.</summary>
        public string ErrorMessage => string.Empty;
        /// <summary>Returns no entries for a read.</summary>
        public int EntryCount => 0;
        /// <summary>Rejects listing access for a read.</summary>
        public UserFileEntry GetEntry(int index) => throw new InvalidOperationException();
        /// <summary>Returns the borrowed bounded request bytes.</summary>
        public byte[] Bytes => Backend.Payload;
        /// <summary>Publishes the controlled completion without blocking.</summary>
        public void Advance() { if (Status == UserFileOperationStatus.Pending && !Backend.HoldPending) { Status = Error == UserFileError.None ? UserFileOperationStatus.Succeeded : UserFileOperationStatus.Failed; } }
        /// <summary>Marks the request canceled without allowing later completion.</summary>
        public void Cancel() { Status = UserFileOperationStatus.Canceled; }
        /// <summary>Releases the fake operation and records cancellation.</summary>
        public void Dispose() { WasDisposed = true; Cancel(); }
    }
}
