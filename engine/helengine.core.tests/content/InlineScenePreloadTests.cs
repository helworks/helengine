using Xunit;

namespace helengine.core.tests.content {
    /// <summary>Exercises scene preparation on a single calling thread with no graphics subsystem or background work.</summary>
    public sealed class InlineScenePreloadTests {
        /// <summary>The first explicit step prepares CPU data, and each step advances at most one upload.</summary>
        [Fact]
        public void PreparationIsDeferredAndUploadsStayOnTheOwner() {
            int owner = Environment.CurrentManagedThreadId;
            int preparations = 0;
            int uploads = 0;
            IScenePreloader preloader = new InlineScenePreloader();
            using MemoryStream payload = new MemoryStream();
            using ScenePreload<MemoryStream> operation = preloader.Begin(token => {
                Assert.Equal(owner, Environment.CurrentManagedThreadId);
                Assert.False(token.CanBeCanceled);
                preparations++;
                return payload;
            }, value => {
                Assert.Equal(owner, Environment.CurrentManagedThreadId);
                Assert.Same(payload, value);
                return ++uploads == 2;
            });
            IRuntimeSceneContentLoadOperation content = operation;
            Assert.False(operation.CpuReady);
            Assert.False(content.IsCompleted);
            Assert.Equal(0, preparations);
            content.Advance();
            Assert.True(operation.CpuReady);
            Assert.False(content.IsCompleted);
            Assert.Equal(1, uploads);
            content.Advance();
            content.Advance();
            Assert.True(content.IsCompleted);
            Assert.Equal(2, uploads);
            Assert.Equal(1, preparations);
            Assert.Same(payload, operation.TakePrepared());
            Assert.Throws<InvalidOperationException>(() => operation.TakePrepared());
            Assert.Throws<InvalidOperationException>(content.Advance);
            content.Dispose();
            Assert.True(payload.CanWrite);
        }

        /// <summary>Early activation must not perform any optional upload or transfer disposal back to the operation.</summary>
        [Fact]
        public void EarlyTransferPreparesExactlyOnceWithoutUploads() {
            int calls = 0;
            using MemoryStream payload = new MemoryStream();
            using ScenePreload<MemoryStream> operation = new InlineScenePreloader().Begin(
                _ => { calls++; return payload; }, _ => throw new InvalidOperationException("Unexpected upload."));
            Assert.Same(payload, operation.TakePrepared());
            Assert.Equal(1, calls);
            Assert.True(operation.CpuReady);
            Assert.False(operation.IsCompleted);
            operation.Dispose();
            Assert.True(payload.CanWrite);
        }

        /// <summary>Abandonment before the first step performs no loading, and abandonment after a step releases the result.</summary>
        [Fact]
        public void CancellationDoesNotStartOrLeakWork() {
            IScenePreloader preloader = new InlineScenePreloader();
            int calls = 0;
            ScenePreload<MemoryStream> pending = preloader.Begin(_ => { calls++; return new MemoryStream(); }, _ => true);
            pending.Dispose();
            pending.Dispose();
            Assert.Equal(0, calls);
            Assert.Throws<ObjectDisposedException>(pending.Advance);
            Assert.Throws<ObjectDisposedException>(() => pending.TakePrepared());
            MemoryStream payload = new MemoryStream();
            using ScenePreload<MemoryStream> ready = preloader.Begin(_ => payload, _ => false);
            ready.Advance();
            ready.Dispose();
            Assert.False(payload.CanRead);
        }

        /// <summary>Errors from the producer and uploader remain terminal even when the caller asks to transfer immediately.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AFailureIsObservedOnceWithoutRepeatingTheOperation(bool failDuringPreparation) {
            int calls = 0;
            IOException error = new IOException("Synthetic phase failure.");
            using MemoryStream payload = new MemoryStream();
            using ScenePreload<MemoryStream> operation = new InlineScenePreloader().Begin(
                _ => { calls++; return failDuringPreparation ? throw error : payload; },
                _ => { calls++; throw error; });
            Assert.Same(error, Assert.Throws<IOException>(operation.Advance));
            Assert.Same(error, Assert.Throws<IOException>(operation.Advance));
            Assert.Same(error, Assert.Throws<IOException>(() => operation.TakePrepared()));
            Assert.Equal(failDuringPreparation ? 1 : 2, calls);
            Assert.Equal(!failDuringPreparation, operation.CpuReady);
            Assert.False(operation.IsCompleted);
            operation.Dispose();
            Assert.Equal(failDuringPreparation, payload.CanRead);
        }

        /// <summary>Bad arguments fail before work is accepted, and a missing result never marks CPU completion.</summary>
        [Fact]
        public void RequiredInputsAndResultsAreValidated() {
            IScenePreloader preloader = new InlineScenePreloader();
            Assert.Throws<ArgumentNullException>(() => preloader.Begin<MemoryStream>(null, _ => true));
            Assert.Throws<ArgumentNullException>(() => preloader.Begin(_ => new MemoryStream(), null));
            using ScenePreload<MemoryStream> operation = preloader.Begin<MemoryStream>(_ => null, _ => true);
            Assert.Throws<InvalidOperationException>(operation.Advance);
            Assert.False(operation.CpuReady);
            Assert.Throws<InvalidOperationException>(() => operation.TakePrepared());
        }

        /// <summary>A consumer on another thread cannot start, transfer or abandon pending inline work.</summary>
        [Fact]
        public void OwnershipIsCheckedBeforePreparingAnyData() {
            int calls = 0;
            using ScenePreload<MemoryStream> operation = new InlineScenePreloader().Begin(
                _ => { calls++; return new MemoryStream(); }, _ => true);
            Exception[] failures = new Exception[3];
            Thread other = new Thread(() => {
                failures[0] = Record.Exception(operation.Advance);
                failures[1] = Record.Exception(() => operation.TakePrepared());
                failures[2] = Record.Exception(operation.Dispose);
            });
            other.Start();
            other.Join();
            Assert.All(failures, error => Assert.IsType<InvalidOperationException>(error));
            Assert.Equal(0, calls);
            operation.Advance();
            Assert.True(operation.IsCompleted);
        }

        /// <summary>Callbacks cannot transfer or dispose the borrowed data while the current step is still using it.</summary>
        [Fact]
        public void AnUploadCannotReenterTheSameOperation() {
            ScenePreload<MemoryStream> operation = null;
            operation = new InlineScenePreloader().Begin(_ => new MemoryStream(), value => {
                Assert.Throws<InvalidOperationException>(() => operation.TakePrepared());
                Assert.Throws<InvalidOperationException>(operation.Dispose);
                Assert.Throws<InvalidOperationException>(operation.Advance);
                return value.CanRead;
            });
            using (operation) {
                operation.Advance();
                Assert.True(operation.IsCompleted);
            }
        }
    }
}
