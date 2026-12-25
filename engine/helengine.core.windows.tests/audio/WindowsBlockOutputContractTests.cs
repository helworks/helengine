using helengine.audio.blocks;

namespace helengine.core.windows.tests.audio {
    /// <summary>Checks the Windows adapter through the shared output contract without opening an endpoint.</summary>
    public sealed class WindowsBlockOutputContractTests {
        /// <summary>Construction and repeated stops of an idle adapter have no device side effects.</summary>
        [Fact]
        public void AdapterStaysIdleUntilStartAndRejectsInvalidSourcesBeforeOpeningDevices() {
            using IAudioBlockOutput output = new WindowsBlockAudioOutput();
            Assert.Equal("wasapi", output.Name);
            Assert.Null(output.GetProgress());
            Assert.Throws<ArgumentNullException>(() => output.Probe(null, false));
            Assert.Throws<ArgumentNullException>(() => output.Start(null, false, true));
            output.Stop();
            output.Stop();
            Assert.Null(output.GetProgress());
            Assert.Null(output.PlaybackError);
            Assert.Throws<InvalidOperationException>(output.WaitForNextPoll);
        }

        /// <summary>The endpoint can convert sample rates only if the configured layout and format are accepted.</summary>
        [Theory]
        [InlineData(false, true, false)]
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        public void NegotiatedFormatRetainsBothRatesAndAcceptance(bool format, bool layout, bool accepted) {
            IAudioBlockOutputProbe probe = new WindowsAudioOutputProbe {
                SourceSampleRate = 44100, OutputSampleRate = 48000,
                FormatAccepted = format, LayoutMatches = layout
            };
            Assert.Equal(44100, probe.SourceSampleRate);
            Assert.Equal(48000, probe.OutputSampleRate);
            Assert.True(probe.SampleRateConversion);
            Assert.Equal(accepted, probe.CanStart);
        }

        /// <summary>WASAPI needs both the output reads and device cursor past the observed buffer tail.</summary>
        [Fact]
        public void DrainRequiresAcquisitionAndClockEvidence() {
            IAudioBlockOutputProgress end = Snapshot(12000, 10900, 1920, true);
            long target = end.GetDrainTarget();
            Assert.Equal(13920, target);
            Assert.False(Snapshot(target, target - 1, 1920, true).HasPresented(target));
            Assert.False(Snapshot(target - 1, target, 1920, true).HasPresented(target));
            Assert.False(Snapshot(target, target, 1920, false).HasPresented(target));
            Assert.True(Snapshot(target, target, 1920, true).HasPresented(target));
            Assert.Throws<InvalidDataException>(() => Snapshot(0, 0, 0, true).GetDrainTarget());
            Assert.Throws<InvalidDataException>(() => Snapshot(1, 0, 1920, true).GetDrainTarget());
            Assert.Throws<InvalidDataException>(() => Snapshot(1920, 1920, 1920, false).GetDrainTarget());
            Assert.Throws<OverflowException>(() => Snapshot(long.MaxValue, 0, 1920, true).GetDrainTarget());
        }

        /// <summary>Creates one immutable synthetic observation in negotiated output frames.</summary>
        static IAudioBlockOutputProgress Snapshot(long reads, long clock, int first, bool available) {
            return new WindowsAudioOutputProgress {
                OutputFramesRead = reads, DeviceClockPositionFrames = clock,
                InitialAcquisitionFrames = first, DeviceClockAvailable = available, OutputActive = available
            };
        }
    }
}
