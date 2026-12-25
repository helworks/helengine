using helengine.audio.blocks;
using Xunit;

namespace helengine.core.tests.audio {
    /// <summary>Exercises the simulation-to-mixer transport without a device, decoder or Windows assembly.</summary>
    public sealed class AudioBlockQueueTests {
        /// <summary>Split pulls must preserve every channel across the end of the ring and count silence separately.</summary>
        [Theory]
        [InlineData(2, 3)]
        [InlineData(6, 0x3F)]
        [InlineData(8, 0x63F)]
        public void SplitReadsPreserveInterleavedFramesAndAccountForShortages(int channels, int mask) {
            IAudioBlockQueue queue = new AudioBlockQueue(44100, channels, mask, 4);
            float[] samples = Enumerable.Range(0, 6 * channels).Select(index => (index - 24) / 32f).ToArray();
            float[] read = Enumerable.Repeat(2f, samples.Length + channels + 2).ToArray();
            queue.Submit(samples, 0, 3);
            queue.Render(read, 1, 2);
            queue.Submit(samples, 3 * channels, 3);
            Assert.Equal(4, queue.BufferedFrames);
            Assert.Throws<InvalidOperationException>(() => queue.Submit(samples, 0, 1));
            queue.Render(read, 1 + 2 * channels, 5);
            Assert.Equal(samples, read.Skip(1).Take(samples.Length));
            Assert.All(read.Skip(1 + samples.Length).Take(channels), sample => Assert.Equal(0f, sample));
            Assert.Equal(2f, read[0]);
            Assert.Equal(2f, read[^1]);
            Assert.Equal(6, queue.FramesSubmitted);
            Assert.Equal(6, queue.FramesConsumed);
            Assert.Equal(1, queue.UnderflowFrames);
            Assert.Equal(0, queue.BufferedFrames);
        }

        /// <summary>Changing a scene drops pending samples without losing the cumulative source clocks.</summary>
        [Fact]
        public void ClearingAQueueDropsOnlyPendingSamples() {
            IAudioBlockQueue queue = new AudioBlockQueue(44100, 2, 3, 1);
            queue.Submit([1f, -1f], 0, 1);
            queue.Clear();
            queue.Submit([-0.5f, 0.25f], 0, 1);
            float[] output = new float[2];
            queue.Render(output, 0, 1);
            Assert.Equal(new float[] { -0.5f, 0.25f }, output);
            Assert.Equal(2, queue.FramesSubmitted);
            Assert.Equal(1, queue.FramesConsumed);
            Assert.Equal(0, queue.UnderflowFrames);
        }

        /// <summary>Rejects invalid frame sizes, rates and ambiguous channel orders before the producer starts.</summary>
        [Fact]
        public void InvalidLayoutsRatesAndCapacityFailBeforeTheFirstBlock() {
            Assert.Throws<NotSupportedException>(() => new AudioBlockQueue(44100, 6, 3, 1));
            Assert.Throws<NotSupportedException>(() => new AudioBlockQueue(44100, 8, 0xFF, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AudioBlockQueue(0, 2, 3, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AudioBlockQueue(44100, 2, 3, 0));
            Assert.Throws<OverflowException>(() => new AudioBlockQueue(44100, 8, 0x63F, int.MaxValue));
        }
    }
}
