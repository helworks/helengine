using Xunit;
using Xunit.Abstractions;

namespace helengine.core.windows.tests.audio {
    /// <summary>Models deterministic WASAPI-sized acquisitions through the canonical queue and WDL adapter without a device.</summary>
    public sealed class WindowsAudioAcquisitionTests {
        /// <summary>Records source counters and residual samples in the synthetic proof receipt.</summary>
        readonly ITestOutputHelper Output;
        /// <summary>Initializes the receipt writer supplied by xUnit.</summary>
        public WindowsAudioAcquisitionTests(ITestOutputHelper output) { Output = output; }
        /// <summary>Exercises one explicit acquisition schedule near the observed shortage magnitude, without claiming it matches hardware timing.</summary>
        [Theory]
        [InlineData(4, 1180)]
        [InlineData(6, 0)]
        public void ProducerGapExhaustsFourBlocksButNotSix(int primeBlocks, int expectedUnderflow) {
            WindowsAudioBlockQueue queue = new WindowsAudioBlockQueue(44100, 2, 3, 88200);
            float[] prime = new float[primeBlocks * 735 * 2];
            Array.Fill(prime, 0.25f);
            queue.Submit(prime, 0, primeBlocks * 735);
            WindowsAudioResampledProvider provider = new WindowsAudioResampledProvider(queue, 48000);
            byte[] acquired = new byte[1920 * 2 * sizeof(float)];
            provider.Read(acquired, 0, 1920 * 2 * sizeof(float));
            for (int callback = 0; callback < 4; callback++) { provider.Read(acquired, 0, 640 * 2 * sizeof(float)); }
            Assert.Equal(expectedUnderflow, queue.UnderflowFrames);
            Assert.Equal(4120, queue.FramesConsumed + queue.UnderflowFrames);
            Output.WriteLine($"primeFrames={primeBlocks * 735}, sourceRate=44100, outputRate=48000, acquisitions=1920+4*640, acquiredOutputFrames=4480, sourceRequested={queue.FramesConsumed + queue.UnderflowFrames}, consumed={queue.FramesConsumed}, underrun={queue.UnderflowFrames}, remaining={queue.BufferedFrames}; producer absent for four 13.333ms callbacks after initial 40ms fill");
        }
        /// <summary>Shows that four blocks suffice for the same initial acquisition when a sixty-Hz producer remains timely.</summary>
        [Fact]
        public void TimelyProducerNeedsNoSixBlockStructuralMinimum() {
            WindowsAudioBlockQueue queue = new WindowsAudioBlockQueue(44100, 2, 3, 88200);
            float[] block = new float[735 * 2];
            Array.Fill(block, 0.25f);
            for (int i = 0; i < 4; i++) { queue.Submit(block, 0, 735); }
            WindowsAudioResampledProvider provider = new WindowsAudioResampledProvider(queue, 48000);
            byte[] acquired = new byte[1920 * 2 * sizeof(float)];
            provider.Read(acquired, 0, acquired.Length);
            int nextProducerTick = 1;
            for (int consumerTimeMs = 10; consumerTimeMs <= 1000; consumerTimeMs += 10) {
                while (nextProducerTick * 1000d / 60d <= consumerTimeMs) {
                    queue.Submit(block, 0, 735);
                    nextProducerTick++;
                }
                provider.Read(acquired, 0, 480 * 2 * sizeof(float));
            }
            Assert.Equal(0, queue.UnderflowFrames);
            Output.WriteLine($"timelyProducer=60Hz, initialPrimeFrames=2940, initialOutputFrames=1920, callbackOutputFrames=480, callbacks=100, sourceSubmitted={queue.FramesSubmitted}, sourceConsumed={queue.FramesConsumed}, underrun={queue.UnderflowFrames}, remaining={queue.BufferedFrames}");
        }
        /// <summary>Measures WDL residual output after the source queue reports empty at the first acquisition boundary.</summary>
        [Fact]
        public void EmptySourceQueueDoesNotMeanAllResampledTailWasEmitted() {
            float largestResidual = 0f;
            int latestResidualFrame = -1;
            for (int sourceFrames = 1762; sourceFrames <= 1767; sourceFrames++) {
                WindowsAudioBlockQueue queue = new WindowsAudioBlockQueue(44100, 2, 3, 88200);
                float[] source = new float[sourceFrames * 2];
                source[^2] = 1f;
                queue.Submit(source, 0, sourceFrames);
                WindowsAudioResampledProvider provider = new WindowsAudioResampledProvider(queue, 48000);
                byte[] bytes = new byte[1920 * 2 * sizeof(float)];
                provider.Read(bytes, 0, bytes.Length);
                Assert.Equal(0, queue.BufferedFrames);
                provider.Read(bytes, 0, bytes.Length);
                float residual = 0f;
                int lastFrame = -1;
                for (int frame = 0; frame < 1920; frame++) {
                    float left = Math.Abs(BitConverter.ToSingle(bytes, frame * 2 * sizeof(float)));
                    float right = Math.Abs(BitConverter.ToSingle(bytes, (frame * 2 + 1) * sizeof(float)));
                    Assert.Equal(0f, right);
                    residual = Math.Max(residual, left);
                    if (left > 0.000001f) { lastFrame = frame; }
                }
                largestResidual = Math.Max(largestResidual, residual);
                latestResidualFrame = Math.Max(latestResidualFrame, lastFrame);
                Output.WriteLine($"sourceFrames={sourceFrames}, queueEmptyAfterOutputFrames=1920, maximumNextAcquisitionResidual={residual:R}, lastResidualFrameAbove1e-6={lastFrame}, additionalOutputMilliseconds={(lastFrame + 1) / 48d:R}");
                provider.Read(bytes, 0, bytes.Length);
                for (int sample = 0; sample < bytes.Length / sizeof(float); sample++) { Assert.InRange(Math.Abs(BitConverter.ToSingle(bytes, sample * sizeof(float))), 0f, 0.000001f); }
            }
            Assert.True(largestResidual > 0.01f);
            Assert.True(latestResidualFrame >= 0);
        }
    }
}
