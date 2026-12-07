using helengine;
using System.Text;
namespace helengine.core.tests.diagnostics {
    /// <summary>Checks restart boundaries and malformed payloads independently from the normal capture lifecycle tests.</summary>
    public sealed class RuntimeProfilingHandshakeTests {
        /// <summary>Uses the exact host protocol with one fixed valid identity.</summary>
        const string First = "he-profiler-v1\n0123456789abcdef0123456789abcdef\n";
        /// <summary>A previous process's marker cannot activate capture in a new session instance without a new advancement.</summary>
        [Fact]
        public void RestartCannotReuseAnOldMarkerAcknowledgement() {
            ProfilingFileBackend backend = new ProfilingFileBackend { Payload = Encoding.ASCII.GetBytes(First + "1\n1\n") };
            using (RuntimeProfilingSession previous = new RuntimeProfilingSession(new UserFileService(backend))) {
                Poll(previous, 0);
                backend.Payload = Encoding.ASCII.GetBytes(First + "2\n1\n"); Poll(previous, 0.5);
                previous.AcknowledgeRecording(true);
                Assert.True(previous.IsRecording);
            }
            using RuntimeProfilingSession restarted = new RuntimeProfilingSession(new UserFileService(backend));
            Poll(restarted, 0); Poll(restarted, 1); restarted.AcknowledgeRecording(true);
            Assert.False(restarted.IsRecording);
            Assert.False(restarted.IsRequested);
        }
        /// <summary>A new host identity clears the active collector acknowledgement even if its sequence is numerically greater.</summary>
        [Fact]
        public void HostIdentityReplacementRequiresItsOwnHandshake() {
            ProfilingFileBackend backend = new ProfilingFileBackend { Payload = Encoding.ASCII.GetBytes(First + "1\n1\n") };
            using RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            Poll(session, 0);
            backend.Payload = Encoding.ASCII.GetBytes(First + "2\n1\n"); Poll(session, 0.5);
            session.AcknowledgeRecording(true);
            backend.Payload = Encoding.ASCII.GetBytes("he-profiler-v1\nffffffffffffffffffffffffffffffff\n3\n1\n"); Poll(session, 1);
            Assert.False(session.IsRecording);
            Assert.False(session.IsRequested);
            Assert.Equal("awaiting-heartbeat", session.Diagnostic);
        }
        /// <summary>The parser enforces its byte limit independently from backend behavior and rejects non-ASCII identity bytes.</summary>
        [Fact]
        public void OversizedAndNonAsciiRequestsAreRejected() {
            ProfilingFileBackend backend = new ProfilingFileBackend { Payload = new byte[257] };
            using RuntimeProfilingSession session = new RuntimeProfilingSession(new UserFileService(backend));
            Poll(session, 0);
            Assert.Equal("invalid-request", session.Diagnostic);
            backend.Payload = Encoding.ASCII.GetBytes(First + "1\n1\n"); backend.Payload[16] = 255;
            Poll(session, 0.5);
            Assert.Equal("invalid-request", session.Diagnostic);
            Assert.False(session.IsRequested);
        }
        /// <summary>Starts and completes one asynchronous in-memory read at a fixed local clock value.</summary>
        static void Poll(RuntimeProfilingSession session, double seconds) { session.Advance(seconds); session.Advance(seconds); }
    }
}
