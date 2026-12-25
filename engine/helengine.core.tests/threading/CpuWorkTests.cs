using helengine.threading;

namespace helengine.core.tests.threading {
    /// <summary>Verifies the serial and managed policies without assuming how many workers the host will actually start.</summary>
    public sealed class CpuWorkTests {
        /// <summary>The host limit retains the original auto, explicit degree and conservative invalid-value rules.</summary>
        [Theory]
        [InlineData(1, null, 1)]
        [InlineData(3, "4", 1)]
        [InlineData(4, null, 2)]
        [InlineData(6, "AUTO", 3)]
        [InlineData(12, "", 4)]
        [InlineData(12, "bad", 1)]
        [InlineData(12, "0", 1)]
        [InlineData(12, "2", 2)]
        [InlineData(12, "99", 4)]
        public void HostChoosesTheConfiguredLimit(int processors, string setting, int degree) {
            ICpuWorkExecutor executor = CpuWork.Create(processors, setting);
            Assert.Equal(degree, executor.Degree);
            Assert.Equal(degree == 1, executor is SerialCpuWork);
        }

        /// <summary>Every index is completed once before the caller regains ownership, with bounded parallelism.</summary>
        [Theory]
        [InlineData("1")]
        [InlineData("2")]
        [InlineData("4")]
        public void ProcessingReturnsExactlyOncePerIndex(string setting) {
            ICpuWorkExecutor work = CpuWork.Create(16, setting);
            int[] counts = new int[128];
            int active = 0;
            int owner = Environment.CurrentManagedThreadId;
            work.For(counts.Length, index => {
                int concurrency = Interlocked.Increment(ref active);
                Assert.InRange(concurrency, 1, work.Degree);
                if (work.Degree == 1) { Assert.Equal(owner, Environment.CurrentManagedThreadId); }
                Interlocked.Increment(ref counts[index]);
                Interlocked.Decrement(ref active);
            });
            Assert.All(counts, count => Assert.Equal(1, count));
            Assert.Equal(0, active);
            work.For(0, _ => throw new InvalidOperationException("Empty work ran."));
            Assert.Throws<ArgumentOutOfRangeException>(() => work.For(-1, _ => { }));
            Assert.Throws<ArgumentNullException>(() => work.For(1, null));
        }

        /// <summary>The serial policy requires no task scheduler and preserves the exact exception from the failing item.</summary>
        [Fact]
        public void SerialFailsAtTheFirstBadItem() {
            int next = 0;
            IOException expected = new IOException("item");
            Assert.Same(expected, Assert.Throws<IOException>(() => new SerialCpuWork().For(6, i => {
                Assert.Equal(next++, i);
                if (i == 2) { throw expected; }
            })));
            Assert.Equal(3, next);
        }

        /// <summary>The bounded scheduler reports worker failures before the owner can submit a partially prepared batch.</summary>
        [Fact]
        public void ParallelWorkReportsTheFailingItem() {
            IOException expected = new IOException("worker");
            AggregateException error = Assert.Throws<AggregateException>(() => CpuWork.Create(8, "2").For(20, i => {
                if (i == 10) { throw expected; }
            }));
            Assert.Contains(expected, error.Flatten().InnerExceptions);
        }
    }
}
