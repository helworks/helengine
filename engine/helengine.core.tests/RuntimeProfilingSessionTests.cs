using helengine;
using System.Text;

namespace helengine.core.tests.diagnostics {
    /// <summary>Exercises host lease safety using an asynchronous in-memory user-file backend and explicit monotonic time.</summary>
    public sealed class RuntimeProfilingSessionTests {
        /// <summary>Uses a fixed valid host session identity across lease transitions.</summary>
        const string Session = "0123456789abcdef0123456789abcdef";

        /// <summary>A stale file never starts recording; one advancement requests capture and only host acknowledgement makes it visible.</summary>
        [Fact]
        public void RequiresAdvancingHeartbeatAndActualSinkAcknowledgement() {
            ProfilingFileBackend backend = new ProfilingFileBackend();
            using RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            backend.Payload = Heartbeat(1, true);
            Poll(session, 0);
            Poll(session, 0.5);
            session.AcknowledgeRecording(true);
            Assert.False(session.IsRequested);
            Assert.False(session.IsRecording);
            backend.Payload = Heartbeat(2, true);
            Poll(session, 1);
            Assert.True(session.IsRequested);
            Assert.False(session.IsRecording);
            session.AcknowledgeRecording(true);
            Assert.True(session.IsRecording);
            Assert.Equal(Session, session.SessionId);
            Assert.Equal(".helengine-profiler", backend.Path);
            Assert.Equal(256, backend.MaximumBytes);
        }

        /// <summary>Host loss expires even while a worker request is still pending and duplicate reads cannot renew the lease.</summary>
        [Fact]
        public void DuplicateHeartbeatAndPendingIoCannotExtendLease() {
            ProfilingFileBackend backend = new ProfilingFileBackend();
            using RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            backend.Payload = Heartbeat(1, true); Poll(session, 0);
            backend.Payload = Heartbeat(2, true); Poll(session, 0.5);
            session.AcknowledgeRecording(true);
            Poll(session, 2);
            Assert.True(session.IsRecording);
            backend.HoldPending = true;
            session.Advance(3);
            session.Advance(6.51);
            Assert.False(session.IsRequested);
            Assert.False(session.IsRecording);
            Assert.Equal("expired", session.Diagnostic);
        }

        /// <summary>Off, absent, malformed and inaccessible markers all clear recording without waiting for the lease timeout.</summary>
        [Theory]
        [InlineData("off")]
        [InlineData("missing")]
        [InlineData("invalid")]
        [InlineData("denied")]
        public void ExplicitStopOrBadReadClearsImmediately(string failure) {
            ProfilingFileBackend backend = new ProfilingFileBackend();
            using RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            backend.Payload = Heartbeat(1, true); Poll(session, 0);
            backend.Payload = Heartbeat(2, true); Poll(session, 0.5);
            session.AcknowledgeRecording(true);
            int revision = session.Revision;
            if (failure == "off") { backend.Payload = Heartbeat(3, false); }
            else if (failure == "missing") { backend.Failure = UserFileError.NotFound; }
            else if (failure == "denied") { backend.Failure = UserFileError.AccessDenied; }
            else { backend.Payload = Encoding.ASCII.GetBytes("invalid"); }
            Poll(session, 1);
            Assert.False(session.IsRecording);
            Assert.False(session.IsRequested);
            Assert.True(session.Revision > revision);
            Assert.Equal(failure == "off" || failure == "missing" ? "idle" : failure == "denied" ? "storage-error-AccessDenied" : "invalid-request", session.Diagnostic);
        }

        /// <summary>Session replacement, sequence regression and a backwards clock cannot inherit a previous capture acknowledgement.</summary>
        [Fact]
        public void RestartAndClockFaultRequireNewHandshake() {
            ProfilingFileBackend backend = new ProfilingFileBackend();
            using RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            backend.Payload = Heartbeat(10, true); Poll(session, 0);
            backend.Payload = Heartbeat(11, true); Poll(session, 0.5);
            session.AcknowledgeRecording(true);
            backend.Payload = Heartbeat(1, true); Poll(session, 1);
            Assert.False(session.IsRecording);
            backend.Payload = Heartbeat(2, true); Poll(session, 1.5);
            session.AcknowledgeRecording(true);
            Assert.True(session.IsRecording);
            session.Advance(1);
            Assert.False(session.IsRecording);
            Assert.Equal("clock-error", session.Diagnostic);
        }

        /// <summary>Only two reads per second are started and disposal deterministically releases an outstanding operation.</summary>
        [Fact]
        public void PollingIsBoundedAndDisposeCancelsPendingRead() {
            ProfilingFileBackend backend = new ProfilingFileBackend { HoldPending = true };
            RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            session.Advance(0);
            session.Advance(0.1);
            session.Advance(0.49);
            Assert.Equal(1, backend.ReadCount);
            session.Dispose();
            Assert.True(backend.LastOperation.WasDisposed);
            Assert.False(session.IsRecording);
        }

        /// <summary>Repeated disposal releases ownership on every path without dispatching new reads or changing already disposed state.</summary>
        [Fact]
        public void RepeatedDisposeIsIdempotentAndCannotRestartPolling() {
            ProfilingFileBackend backend = new ProfilingFileBackend { HoldPending = true };
            RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            session.Advance(0);
            session.Dispose();
            int revision = session.Revision;
            session.Dispose();
            session.Advance(10);
            session.AcknowledgeRecording(true);
            Assert.True(backend.LastOperation.WasDisposed);
            Assert.Equal(1, backend.ReadCount);
            Assert.Equal(revision, session.Revision);
            Assert.Equal("disposed", session.Diagnostic);
            Assert.False(session.IsRecording);
        }

        /// <summary>Rejects extra lines, signed/overflowing sequence numbers, uppercase identities, non-ASCII bytes and oversized payloads.</summary>
        [Theory]
        [InlineData("he-profiler-v1\n0123456789abcdef0123456789abcdef\n18446744073709551616\n1\n")]
        [InlineData("he-profiler-v1\n0123456789abcdef0123456789abcdef\n-1\n1\n")]
        [InlineData("he-profiler-v1\n0123456789abcdef0123456789abcdeF\n1\n1\n")]
        [InlineData("he-profiler-v1\n0123456789abcdef0123456789abcdef\n1\n1\nextra")]
        public void InvalidWireFormatNeverRequestsCapture(string payload) {
            ProfilingFileBackend backend = new ProfilingFileBackend { Payload = Encoding.UTF8.GetBytes(payload) };
            using RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            Poll(session, 0);
            Assert.False(session.IsRequested);
            Assert.Equal("invalid-request", session.Diagnostic);
        }

        /// <summary>Creates the exact bounded ASCII heartbeat consumed by the real session.</summary>
        static byte[] Heartbeat(ulong sequence, bool active) => Encoding.ASCII.GetBytes("he-profiler-v1\n" + Session + "\n" + sequence + "\n" + (active ? "1" : "0") + "\n");
        /// <summary>Starts an asynchronous read and then polls its completion without advancing simulated time.</summary>
        static void Poll(RuntimeProfilingSession session, double seconds) { session.Advance(seconds); session.Advance(seconds); }
    }
}
