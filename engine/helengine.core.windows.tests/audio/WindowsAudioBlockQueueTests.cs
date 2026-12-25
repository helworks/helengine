namespace helengine.core.windows.tests.audio {
    /// <summary>Checks bounded tick-to-device transport and its separate source/underflow clocks in memory.</summary>
    public sealed class WindowsAudioBlockQueueTests {
        /// <summary>Exercises ring wrap and underrun while preserving whole-frame interleaving and scalar offsets.</summary>
        [Fact]
        public void WrappingTransportAccountsForConsumedFramesAndUnderflowSilence() {
            WindowsAudioBlockQueue queue = new WindowsAudioBlockQueue(44100, 2, 3, 3);
            float[] source = [0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f];
            float[] target = new float[10];
            queue.Submit(source, 0, 3);
            queue.Render(target, 1, 2);
            Assert.Equal(source[0], target[1]);
            Assert.Equal(source[3], target[4]);
            Assert.Equal(0f, target[0]);
            queue.Submit(source, 0, 2);
            queue.Render(target, 0, 4);
            Assert.Equal(new float[] { 0.5f, 0.6f, 0.1f, 0.2f, 0.3f, 0.4f, 0f, 0f }, target.Take(8));
            Assert.Equal(5, queue.FramesSubmitted);
            Assert.Equal(5, queue.FramesConsumed);
            Assert.Equal(1, queue.UnderflowFrames);
            Assert.Equal(0, queue.BufferedFrames);
        }
        /// <summary>Rejects overflow atomically and makes timeline flushing explicit without resetting cumulative clocks.</summary>
        [Fact]
        public void OverrunLeavesQueuedSamplesIntactAndSeekFlushDropsOnlyPendingData() {
            WindowsAudioBlockQueue queue = new WindowsAudioBlockQueue(44100, 2, 3, 2);
            float[] source = [0.1f, 0.2f, 0.3f, 0.4f];
            queue.Submit(source, 0, 2);
            Assert.Throws<InvalidOperationException>(() => queue.Submit(source, 0, 1));
            Assert.Equal(2, queue.FramesSubmitted);
            Assert.Equal(2, queue.BufferedFrames);
            float[] target = new float[4];
            queue.Render(target, 0, 2);
            Assert.Equal(source, target);
            queue.Submit(source, 0, 1);
            queue.Clear();
            queue.Render(target, 0, 1);
            Assert.Equal(new float[] { 0f, 0f }, target.Take(2));
            Assert.Equal(3, queue.FramesSubmitted);
            Assert.Equal(2, queue.FramesConsumed);
            Assert.Equal(1, queue.UnderflowFrames);
            Assert.Throws<ArgumentOutOfRangeException>(() => queue.Submit(source, -1, 1));
        }
    }
}
