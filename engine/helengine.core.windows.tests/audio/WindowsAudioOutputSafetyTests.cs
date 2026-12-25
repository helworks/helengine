using System.Reflection;
using System.Runtime.CompilerServices;
using NAudio.Wave;
using Xunit;

namespace helengine.core.windows.tests.audio {
    /// <summary>Checks context restoration, stale event identities and meter units without constructing a real WASAPI instance.</summary>
    public sealed class WindowsAudioOutputSafetyTests {
        /// <summary>Restores the caller's context both after output construction and when construction fails.</summary>
        [Fact]
        public void OutputConstructionPreservesCallerContextOnSuccessAndFailure() {
            SynchronizationContext original = SynchronizationContext.Current;
            SynchronizationContext caller = new SynchronizationContext();
            try {
                SynchronizationContext.SetSynchronizationContext(caller);
                object value = WindowsAudioCallbackContext.CreateWithoutContext(() => {
                    Assert.Null(SynchronizationContext.Current);
                    return new object();
                });
                Assert.NotNull(value);
                Assert.Same(caller, SynchronizationContext.Current);
                Assert.Throws<InvalidOperationException>(() => WindowsAudioCallbackContext.CreateWithoutContext<object>(() => {
                    Assert.Null(SynchronizationContext.Current);
                    throw new InvalidOperationException("Synthetic constructor failure.");
                }));
                Assert.Same(caller, SynchronizationContext.Current);
            } finally {
                SynchronizationContext.SetSynchronizationContext(original);
            }
        }
        /// <summary>Models a posted old-session event using uninitialized identity-only tokens; no NAudio constructor or device method runs.</summary>
        [Fact]
        public void OldCallbacksAreIgnoredAndNormalStopCannotEraseAnError() {
            WindowsBlockAudioOutput output = new WindowsBlockAudioOutput();
            FieldInfo activeField = typeof(WindowsBlockAudioOutput).GetField("Output", BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo callback = typeof(WindowsBlockAudioOutput).GetMethod("OnPlaybackStopped", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(activeField);
            Assert.NotNull(callback);
            object oldIdentity = RuntimeHelpers.GetUninitializedObject(typeof(WasapiOut));
            object currentIdentity = RuntimeHelpers.GetUninitializedObject(typeof(WasapiOut));
            activeField.SetValue(output, currentIdentity);
            InvalidOperationException stale = new InvalidOperationException("Old session.");
            callback.Invoke(output, [oldIdentity, new StoppedEventArgs(stale)]);
            Assert.Null(output.PlaybackError);
            InvalidOperationException current = new InvalidOperationException("Current worker failure.");
            callback.Invoke(output, [currentIdentity, new StoppedEventArgs(current)]);
            Assert.Same(current, output.PlaybackError);
            callback.Invoke(output, [currentIdentity, new StoppedEventArgs(null)]);
            Assert.Same(current, output.PlaybackError);
            activeField.SetValue(output, null);
            callback.Invoke(output, [currentIdentity, new StoppedEventArgs(stale)]);
            Assert.Same(current, output.PlaybackError);
        }
        /// <summary>Retains teardown errors alongside worker failures instead of masking either exception.</summary>
        [Fact]
        public void DistinctWorkerAndStopFailuresAreBothRetained() {
            WindowsBlockAudioOutput output = new WindowsBlockAudioOutput();
            MethodInfo record = typeof(WindowsBlockAudioOutput).GetMethod("RecordError", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(record);
            Exception workerError = new IOException("Worker failure.");
            Exception stopError = new IOException("Stop failure.");
            record.Invoke(output, [workerError]);
            record.Invoke(output, [stopError]);
            AggregateException combined = Assert.IsType<AggregateException>(output.PlaybackError);
            Assert.Contains(workerError, combined.Flatten().InnerExceptions);
            Assert.Contains(stopError, combined.Flatten().InnerExceptions);
        }
        /// <summary>Separates converted output frames, original source requests, observed buffer size and device-clock byte units.</summary>
        [Fact]
        public void ProgressCountsCompletedReadsAndConvertsDeviceBytesOnce() {
            WindowsAudioBlockQueue queue = new WindowsAudioBlockQueue(44100, 2, 3, 88200);
            queue.Submit(new float[44100 * 2], 0, 44100);
            WindowsAudioResampledProvider converted = new WindowsAudioResampledProvider(queue, 48000);
            WindowsAudioMeteredProvider metered = new WindowsAudioMeteredProvider(converted, 44100, () => converted.SourceFramesRequested);
            byte[] bytes = new byte[1920 * 2 * sizeof(float)];
            Assert.Equal(bytes.Length, metered.Read(bytes, 0, bytes.Length));
            WindowsAudioOutputProgress snapshot = metered.Capture(600, true, true);
            Assert.Equal(44100, snapshot.SourceSampleRate);
            Assert.Equal(48000, snapshot.OutputSampleRate);
            Assert.Equal(1767, snapshot.SourceFramesRequested);
            Assert.Equal(1920, snapshot.OutputFramesRead);
            Assert.Equal(1920, snapshot.InitialAcquisitionFrames);
            Assert.Equal(0.04d, snapshot.InitialAcquisitionSeconds);
            Assert.Equal(600, snapshot.DeviceClockPositionFrames);
            Assert.True(snapshot.DeviceClockAvailable);
            Assert.Equal(48000, WindowsAudioOutputProgress.BytesToFrames(384000, 8));
            Assert.Equal(48000, WindowsAudioOutputProgress.BytesToFrames(1536000, 32));
            Assert.Throws<ArgumentOutOfRangeException>(() => WindowsAudioOutputProgress.BytesToFrames(100, 0));
            Assert.Null(new WindowsBlockAudioOutput().GetProgress());
        }
    }
}
