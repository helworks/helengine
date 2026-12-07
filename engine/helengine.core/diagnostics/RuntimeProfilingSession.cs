namespace helengine {
    /// <summary>Owns a bounded asynchronous host profiling lease; visible recording additionally requires a native collector acknowledgement.</summary>
    public sealed class RuntimeProfilingSession : IDisposable {
        /// <summary>Reserves one tiny Documents-root marker independently from application files.</summary>
        public const string RequestPath = ".helengine-profiler";
        /// <summary>Limits the worker allocation and parser input for every marker read.</summary>
        public const int MaximumRequestBytes = 256;
        /// <summary>Bounds worker dispatch to two reads per second.</summary>
        const double PollIntervalSeconds = 0.5;
        /// <summary>Expires a disconnected host using local monotonic elapsed time rather than a host wall clock.</summary>
        const double LeaseSeconds = 6;
        /// <summary>Identifies the exact ASCII request protocol and its first line terminator.</summary>
        const string Header = "he-profiler-v1\n";
        /// <summary>Borrows Core's asynchronous user-file facade until this session is disposed.</summary>
        readonly UserFileService Files;
        /// <summary>Owns the one outstanding worker operation and its borrowed result buffer.</summary>
        [NativeOwnedMember] IUserFileOperation ReadOperation;
        /// <summary>Stores the next permitted dispatch time independently from worker completion.</summary>
        double NextPollSeconds;
        /// <summary>Stores the previous valid local monotonic timestamp.</summary>
        double PreviousSeconds;
        /// <summary>Distinguishes the first local clock observation from time zero.</summary>
        bool HasClock;
        /// <summary>Stores the local timestamp of the last advancing heartbeat.</summary>
        double LastHeartbeatSeconds;
        /// <summary>Stores the last accepted sequence number for the current candidate session.</summary>
        ulong LastSequence;
        /// <summary>Distinguishes the initial candidate heartbeat from a subsequent advancement.</summary>
        bool HasHeartbeat;
        /// <summary>Prevents disposed sessions from issuing new work.</summary>
        bool IsDisposed;

        /// <summary>Creates a session around the existing user-file worker without performing I/O.</summary>
        public RuntimeProfilingSession([NativeRetainsBorrow] UserFileService files) {
            Files = files ?? throw new ArgumentNullException(nameof(files));
            SessionId = string.Empty;
            Diagnostic = "idle";
        }

        /// <summary>Gets whether the advancing heartbeat lease currently requests capture; this alone never enables the UI indicator.</summary>
        public bool IsRequested { get; private set; }
        /// <summary>Gets whether the host has acknowledged an enabled collector under the current unexpired lease.</summary>
        public bool IsRecording { get; private set; }
        /// <summary>Gets the lowercase hexadecimal host session identity, or empty when there is no valid candidate.</summary>
        public string SessionId { get; private set; }
        /// <summary>Gets a stable state or failure label without emitting repetitive logs for missing markers.</summary>
        public string Diagnostic { get; private set; }
        /// <summary>Changes only when the request, acknowledged recording state, candidate identity or diagnostic changes.</summary>
        public int Revision { get; private set; }

        /// <summary>Polls completion without waiting, expires old leases and dispatches at most two bounded reads per second on the initiating thread.</summary>
        public void Advance(double monotonicSeconds) {
            if (IsDisposed) { return; }
            if (!double.IsFinite(monotonicSeconds) || monotonicSeconds < 0 || HasClock && monotonicSeconds < PreviousSeconds) {
                NativeOwnership.DisposeAndRelease(ref ReadOperation);
                Clear("clock-error");
                HasClock = false;
                NextPollSeconds = 0;
                return;
            }
            HasClock = true;
            PreviousSeconds = monotonicSeconds;
            if (!Files.IsAvailable) { Clear("unavailable"); return; }
            if (HasHeartbeat && monotonicSeconds - LastHeartbeatSeconds >= LeaseSeconds) { Clear("expired"); }
            if (ReadOperation != null) {
                ReadOperation.Advance();
                if (ReadOperation.Status != UserFileOperationStatus.Pending) {
                    if (ReadOperation.Status == UserFileOperationStatus.Succeeded) {
                        ApplyRequest(ReadOperation.Bytes, monotonicSeconds);
                    } else if (ReadOperation.Error == UserFileError.NotFound) {
                        Clear("idle");
                    } else {
                        Clear("storage-error-" + ReadOperation.Error);
                    }
                    NativeOwnership.DisposeAndRelease(ref ReadOperation);
                }
            }
            if (ReadOperation == null && monotonicSeconds >= NextPollSeconds) {
                NextPollSeconds = monotonicSeconds + PollIntervalSeconds;
                ReadOperation = Files.BeginRead(RequestPath, MaximumRequestBytes);
            }
        }

        /// <summary>Publishes actual native collector enablement; a host cannot acknowledge a missing, warming or expired request.</summary>
        public void AcknowledgeRecording(bool active) {
            bool recording = active && IsRequested && !IsDisposed;
            Publish(IsRequested, recording, SessionId, recording ? "recording" : IsRequested ? "awaiting-collector" : Diagnostic);
        }

        /// <summary>Cancels and releases the outstanding worker operation before Core releases its user-file facade.</summary>
        public void Dispose() {
            IsDisposed = true;
            NativeOwnership.DisposeAndRelease(ref ReadOperation);
            Clear("disposed");
        }

        /// <summary>Validates the exact bounded ASCII wire format before changing the lease or recording state.</summary>
        void ApplyRequest([NativeNoEscape] byte[] bytes, double seconds) {
            if (bytes == null || bytes.Length > MaximumRequestBytes || bytes.Length < Header.Length + 37) { Clear("invalid-request"); return; }
            for (int index = 0; index < Header.Length; index++) {
                if (bytes[index] != (byte)Header[index]) { Clear("invalid-request"); return; }
            }
            int offset = Header.Length;
            string candidate = string.Empty;
            for (int index = 0; index < 32; index++) {
                byte value = bytes[offset++];
                if (!(value >= (byte)'0' && value <= (byte)'9' || value >= (byte)'a' && value <= (byte)'f')) { Clear("invalid-request"); return; }
                candidate += (char)value;
            }
            if (bytes[offset++] != (byte)'\n') { Clear("invalid-request"); return; }
            ulong sequence = 0;
            int digits = 0;
            while (offset < bytes.Length && bytes[offset] != (byte)'\n') {
                byte value = bytes[offset++];
                if (value < (byte)'0' || value > (byte)'9' || digits >= 20 || sequence > (ulong.MaxValue - (ulong)(value - (byte)'0')) / 10UL) { Clear("invalid-request"); return; }
                sequence = sequence * 10UL + (ulong)(value - (byte)'0');
                digits++;
            }
            if (digits == 0 || sequence == 0 || offset + 3 != bytes.Length || bytes[offset] != (byte)'\n' || bytes[offset + 2] != (byte)'\n') { Clear("invalid-request"); return; }
            // The sequence line's newline is followed by exactly one state byte and its newline.
            if (bytes[offset + 1] == (byte)'0') { Clear("idle"); return; }
            if (bytes[offset + 1] != (byte)'1') { Clear("invalid-request"); return; }
            if (!HasHeartbeat || candidate != SessionId || sequence < LastSequence) {
                HasHeartbeat = true;
                LastSequence = sequence;
                LastHeartbeatSeconds = seconds;
                Publish(false, false, candidate, "awaiting-heartbeat");
            } else if (sequence > LastSequence) {
                LastSequence = sequence;
                LastHeartbeatSeconds = seconds;
                Publish(true, IsRecording, candidate, IsRecording ? "recording" : "awaiting-collector");
            }
        }

        /// <summary>Invalidates both the candidate handshake and the host acknowledgement after stop, expiry or read failure.</summary>
        void Clear(string diagnostic) {
            HasHeartbeat = false;
            LastSequence = 0;
            Publish(false, false, string.Empty, diagnostic);
        }

        /// <summary>Updates observable state atomically on the initiating thread and avoids revision churn for unchanged idle polls.</summary>
        void Publish(bool requested, bool recording, string sessionId, string diagnostic) {
            if (IsRequested == requested && IsRecording == recording && SessionId == sessionId && Diagnostic == diagnostic) { return; }
            IsRequested = requested;
            IsRecording = recording;
            SessionId = sessionId;
            Diagnostic = diagnostic;
            Revision++;
        }
    }
}
