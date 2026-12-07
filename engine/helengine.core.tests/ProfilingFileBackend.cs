using helengine;
namespace helengine.core.tests.diagnostics {
    /// <summary>Supplies owned read operations with controllable worker completion and failure state.</summary>
    public sealed class ProfilingFileBackend : IUserFileBackend {
        /// <summary>Contains the next complete host request.</summary>
        public byte[] Payload = Array.Empty<byte>();
        /// <summary>Controls the next portable read failure.</summary>
        public UserFileError Failure;
        /// <summary>Leaves the worker pending to exercise lease expiry independently from I/O.</summary>
        public bool HoldPending;
        /// <summary>Records the path actually requested by the session.</summary>
        public string Path;
        /// <summary>Records the actual byte bound.</summary>
        public int MaximumBytes;
        /// <summary>Counts read dispatches to detect excessive polling.</summary>
        public int ReadCount;
        /// <summary>Retains the last test operation for explicit disposal assertions.</summary>
        public ProfilingFileOperation LastOperation;
        /// <summary>Transfers one independent fake worker request.</summary>
        public IUserFileOperation BeginRead(string path, int maximumBytes) { Path = path; MaximumBytes = maximumBytes; ReadCount++; LastOperation = new ProfilingFileOperation(this); return LastOperation; }
        /// <summary>Rejects listings because the heartbeat must only request bounded reads.</summary>
        public IUserFileOperation BeginList(string path, int maximumEntries) => throw new InvalidOperationException("Profiling cannot list user files.");
    }
}
