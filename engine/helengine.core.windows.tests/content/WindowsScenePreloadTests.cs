using System.Diagnostics;

namespace helengine.core.windows.tests.content {
    /// <summary>Tests worker/owner separation, ownership transfer and terminal failures against the real frozen Core interface without graphics or scene activation.</summary>
    public sealed class WindowsScenePreloadTests {
        /// <summary>Rejects missing delegates before scheduling a valid preparation.</summary>
        [Fact]
        public void ConstructorRejectsMissingDelegates() {
            Assert.Throws<ArgumentNullException>(() => new WindowsScenePreload<PreloadTestPayload>(null, _ => true));
            Assert.Throws<ArgumentNullException>(() => new WindowsScenePreload<PreloadTestPayload>(_ => new PreloadTestPayload(), null));
        }

        /// <summary>Both adapters transfer the same object through the common interface without an implicit upload or disposal.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SuppliedPolicyOwnsPreparationUntilTransfer(bool worker) {
            IScenePreloader loader = worker ? new WindowsScenePreloader() : new InlineScenePreloader();
            PreloadTestPayload payload = new PreloadTestPayload();
            int owner = Environment.CurrentManagedThreadId;
            using ManualResetEventSlim started = new ManualResetEventSlim();
            int producer = 0;
            int uploads = 0;
            using (ScenePreload<PreloadTestPayload> operation = loader.Begin(token => {
                producer = Environment.CurrentManagedThreadId;
                started.Set();
                Assert.Equal(worker, token.CanBeCanceled);
                return payload;
            }, value => {
                uploads++;
                return true;
            })) {
                // An immediate synchronous Take can run an unstarted Task on its waiting thread.
                // Observe speculative progress first, while only the scheduler can start the producer.
                if (worker) { RequireSignal(started); }
                else { Assert.False(started.IsSet); }
                Assert.Same(payload, operation.TakePrepared());
                Assert.Equal(worker, owner != producer);
                Assert.False(operation.IsCompleted);
                Assert.True(operation.CpuReady);
            }
            Assert.Equal(0, uploads);
            Assert.Equal(0, payload.DisposeCount);
            payload.Dispose();
            Assert.Equal(1, payload.DisposeCount);
        }

        /// <summary>Pending Advance never waits for CPU and ready Advance performs no more than one incremental owner-thread step.</summary>
        [Fact]
        public void AdvancePollsAndUploadsOneStepOnOwner() {
            int owner = Environment.CurrentManagedThreadId; int worker = owner; int uploads = 0;
            using ManualResetEventSlim started = new ManualResetEventSlim(); using ManualResetEventSlim release = new ManualResetEventSlim();
            PreloadTestPayload payload = new PreloadTestPayload();
            using WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(token => {
                worker = Environment.CurrentManagedThreadId; started.Set(); release.Wait(token); return payload;
            }, prepared => { Assert.Same(payload, prepared); Assert.Equal(owner, Environment.CurrentManagedThreadId); return ++uploads == 3; });
            RequireSignal(started);
            Thread watchdog = new Thread(() => { if (!release.Wait(2000)) { release.Set(); } }); watchdog.IsBackground = true; watchdog.Start();
            try {
                Stopwatch clock = Stopwatch.StartNew(); operation.Advance(); clock.Stop();
                Assert.True(clock.ElapsedMilliseconds < 1000, "Pending Advance waited for CPU.");
                Assert.False(operation.CpuReady); Assert.False(operation.IsCompleted); Assert.Equal(0, uploads);
                release.Set(); WaitForCpu(operation);
                Assert.NotEqual(owner, worker);
                operation.Advance(); Assert.Equal(1, uploads); Assert.False(operation.IsCompleted);
                operation.Advance(); Assert.Equal(2, uploads); Assert.False(operation.IsCompleted);
                operation.Advance(); Assert.Equal(3, uploads); Assert.True(operation.IsCompleted);
                operation.Advance(); Assert.Equal(3, uploads);
            } finally { release.Set(); watchdog.Join(); }
        }

        /// <summary>Take waits for complete CPU work and transfers exactly once without forcing optional uploads.</summary>
        [Fact]
        public void TakeWaitsForCpuAndSkipsRemainingUploads() {
            using ManualResetEventSlim started = new ManualResetEventSlim(); using ManualResetEventSlim release = new ManualResetEventSlim();
            int uploads = 0; PreloadTestPayload payload = new PreloadTestPayload();
            WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(token => { started.Set(); release.Wait(token); return payload; }, _ => { uploads++; return false; });
            RequireSignal(started);
            Thread releaser = new Thread(() => { Thread.Sleep(50); release.Set(); }); releaser.Start();
            Assert.Same(payload, operation.TakePrepared()); releaser.Join();
            Assert.Equal(0, uploads); Assert.True(operation.CpuReady); Assert.False(operation.IsCompleted);
            Assert.Throws<InvalidOperationException>(() => operation.TakePrepared());
            Assert.Throws<InvalidOperationException>(() => operation.Advance());
            operation.Dispose(); operation.Dispose(); Assert.Equal(0, payload.DisposeCount); payload.Dispose();
        }

        /// <summary>All ownership operations reject the wrong thread without consuming the payload or advancing work.</summary>
        [Fact]
        public void WrongThreadCannotAdvanceTakeOrDispose() {
            int owner = Environment.CurrentManagedThreadId; int uploads = 0; PreloadTestPayload payload = new PreloadTestPayload();
            using WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(_ => payload, _ => { uploads++; return true; });
            Exception advance = null; Exception take = null; Exception dispose = null;
            Thread intruder = new Thread(() => {
                advance = Record.Exception(operation.Advance); take = Record.Exception(() => operation.TakePrepared()); dispose = Record.Exception(operation.Dispose);
            }); intruder.Start(); Assert.True(intruder.Join(5000));
            Assert.IsType<InvalidOperationException>(advance); Assert.IsType<InvalidOperationException>(take); Assert.IsType<InvalidOperationException>(dispose);
            Assert.Equal(0, uploads); Assert.Equal(0, payload.DisposeCount);
            operation.Dispose(); Assert.Equal(1, payload.DisposeCount); Assert.Equal(owner, payload.DisposeThread);
        }

        /// <summary>Dispose requests cooperative cancellation, observes the worker and leaves repeated cleanup harmless.</summary>
        [Fact]
        public void DisposeCancelsPendingWorkerAndRejectsFurtherUse() {
            using ManualResetEventSlim started = new ManualResetEventSlim(); using ManualResetEventSlim ended = new ManualResetEventSlim();
            WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(token => {
                started.Set(); try { token.WaitHandle.WaitOne(); token.ThrowIfCancellationRequested(); return new PreloadTestPayload(); } finally { ended.Set(); }
            }, _ => true);
            RequireSignal(started); operation.Dispose(); RequireSignal(ended); operation.Dispose();
            Assert.False(operation.IsCompleted); Assert.False(operation.CpuReady);
            Assert.Throws<ObjectDisposedException>(() => operation.Advance()); Assert.Throws<ObjectDisposedException>(() => operation.TakePrepared());
        }

        /// <summary>A worker that finishes despite cancellation transfers its cleanup to the owner rather than disposing itself off-thread.</summary>
        [Fact]
        public void DisposeJoinsIgnoringWorkerAndDisposesResultOnOwner() {
            int owner = Environment.CurrentManagedThreadId; PreloadTestPayload payload = new PreloadTestPayload();
            using ManualResetEventSlim started = new ManualResetEventSlim(); using ManualResetEventSlim release = new ManualResetEventSlim();
            WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(_ => { started.Set(); release.Wait(); return payload; }, _ => true);
            RequireSignal(started); Thread releaser = new Thread(() => { Thread.Sleep(50); release.Set(); }); releaser.Start();
            operation.Dispose(); releaser.Join(); operation.Dispose();
            Assert.Equal(1, payload.DisposeCount); Assert.Equal(owner, payload.DisposeThread);
        }

        /// <summary>A CPU error is propagated without retry and observed cleanup does not repeat the reported failure.</summary>
        [Fact]
        public void WorkerFailureIsTerminalAndObserved() {
            int calls = 0; IOException expected = new IOException("cpu synthetic");
            WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(_ => { Interlocked.Increment(ref calls); throw expected; }, _ => true);
            Assert.Same(expected, Assert.Throws<IOException>(() => operation.TakePrepared()));
            Assert.Same(expected, Assert.Throws<IOException>(() => operation.Advance())); Assert.Equal(1, calls);
            operation.Dispose(); operation.Dispose();
        }

        /// <summary>Dispose reports an unobserved CPU fault instead of losing a background exception.</summary>
        [Fact]
        public void DisposeReportsPreviouslyUnobservedWorkerFailure() {
            IOException expected = new IOException("unobserved synthetic");
            WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(_ => throw expected, _ => true);
            Assert.Same(expected, Assert.Throws<IOException>(operation.Dispose)); operation.Dispose();
        }

        /// <summary>Upload failures are preserved, never retried, and the retained payload still receives owner-thread cleanup.</summary>
        [Fact]
        public void UploadFailureNeverRetriesAndRetainsCleanupOwnership() {
            int owner = Environment.CurrentManagedThreadId; int uploads = 0; PreloadTestPayload payload = new PreloadTestPayload();
            IOException expected = new IOException("upload synthetic");
            WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(_ => payload, _ => { uploads++; throw expected; });
            WaitForCpu(operation);
            Assert.Same(expected, Assert.Throws<IOException>(operation.Advance)); Assert.Same(expected, Assert.Throws<IOException>(operation.Advance));
            Assert.Same(expected, Assert.Throws<IOException>(() => operation.TakePrepared())); Assert.Equal(1, uploads);
            operation.Dispose(); Assert.Equal(1, payload.DisposeCount); Assert.Equal(owner, payload.DisposeThread);
        }

        /// <summary>Null CPU results and unrelated cancellation are explicit failures, not successful empty preloads.</summary>
        [Fact]
        public void NullAndUnrelatedCancellationAreRejected() {
            WindowsScenePreload<PreloadTestPayload> empty = new WindowsScenePreload<PreloadTestPayload>(_ => null, _ => true);
            Assert.Throws<InvalidOperationException>(() => empty.TakePrepared()); Assert.False(empty.CpuReady); empty.Dispose();
            OperationCanceledException expected = new OperationCanceledException(new CancellationToken(true));
            WindowsScenePreload<PreloadTestPayload> canceled = new WindowsScenePreload<PreloadTestPayload>(_ => throw expected, _ => true);
            Assert.Same(expected, Assert.Throws<OperationCanceledException>(canceled.Dispose)); canceled.Dispose();
        }

        /// <summary>Cleanup failure is surfaced exactly once after the payload's ownership has been retired.</summary>
        [Fact]
        public void PayloadCleanupFailureDoesNotDoubleDispose() {
            IOException expected = new IOException("dispose synthetic"); PreloadTestPayload payload = new PreloadTestPayload { DisposeError = expected };
            WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(_ => payload, _ => true);
            WaitForCpu(operation); Assert.Same(expected, Assert.Throws<IOException>(operation.Dispose)); operation.Dispose(); Assert.Equal(1, payload.DisposeCount);
        }

        /// <summary>Completed ownership transfers once and a warmed incremental Advance does not allocate or capture an owner synchronization context on the worker.</summary>
        [Fact]
        public void CompletedTransferAndWarmedAdvancePreserveOwnershipAndAllocation() {
            SynchronizationContext previous = SynchronizationContext.Current;
            SynchronizationContext workerContext = new SynchronizationContext();
            PreloadTestPayload payload = new PreloadTestPayload(); bool finish = false; int uploads = 0;
            WindowsScenePreload<PreloadTestPayload> operation;
            try {
                SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
                operation = new WindowsScenePreload<PreloadTestPayload>(_ => { workerContext = SynchronizationContext.Current; return payload; }, _ => { uploads++; return finish; });
            } finally { SynchronizationContext.SetSynchronizationContext(previous); }
            WaitForCpu(operation); Assert.Null(workerContext);
            for (int i = 0; i < 50; i++) { operation.Advance(); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) { operation.Advance(); }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            finish = true; operation.Advance(); Assert.True(operation.IsCompleted); Assert.Equal(1051, uploads);
            Assert.Same(payload, operation.TakePrepared()); operation.Dispose(); Assert.Equal(0, payload.DisposeCount); payload.Dispose();
        }

        /// <summary>Cancellation callback failure cannot skip owner cleanup; both independent failures are reported together once.</summary>
        [Fact]
        public void CancellationAndPayloadCleanupFailuresAreBothVisible() {
            using ManualResetEventSlim started = new ManualResetEventSlim();
            IOException cancelError = new IOException("cancel callback synthetic"); IOException cleanupError = new IOException("cleanup synthetic");
            PreloadTestPayload payload = new PreloadTestPayload { DisposeError = cleanupError };
            WindowsScenePreload<PreloadTestPayload> operation = new WindowsScenePreload<PreloadTestPayload>(token => {
                using CancellationTokenRegistration registration = token.Register(() => throw cancelError);
                started.Set(); token.WaitHandle.WaitOne(); return payload;
            }, _ => true);
            RequireSignal(started); AggregateException errors = Assert.Throws<AggregateException>(operation.Dispose);
            Assert.Contains(cancelError, errors.Flatten().InnerExceptions); Assert.Contains(cleanupError, errors.Flatten().InnerExceptions);
            operation.Dispose(); Assert.Equal(1, payload.DisposeCount);
        }

        /// <summary>Bounds synthetic test waits so a regression becomes a useful failure rather than an indefinite polling loop.</summary>
        static void RequireSignal(ManualResetEventSlim signal) { Assert.True(signal.Wait(5000), "Synthetic worker did not reach its gate."); }

        /// <summary>Waits only in this test harness until successful CPU readiness, leaving production Advance nonblocking.</summary>
        static void WaitForCpu(WindowsScenePreload<PreloadTestPayload> operation) { Assert.True(SpinWait.SpinUntil(() => operation.CpuReady, 5000), "Synthetic CPU preparation did not finish."); }
    }
}
