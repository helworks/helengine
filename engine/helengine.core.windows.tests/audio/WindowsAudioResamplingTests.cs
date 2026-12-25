namespace helengine.core.windows.tests.audio {
    /// <summary>Measures established WDL conversion against original source time and independent speaker values.</summary>
    public sealed class WindowsAudioResamplingTests {
        /// <summary>Converts exactly one output second and allows only bounded filter lookahead in the source frame count.</summary>
        [Theory]
        [InlineData(2, 3)]
        [InlineData(6, 0x3F)]
        [InlineData(8, 0x63F)]
        public void FrequencyConversionPreservesDurationAndEveryChannel(int channels, int mask) {
            MarkerBlockSource source = new MarkerBlockSource(channels, mask);
            WindowsAudioResampledProvider provider = new WindowsAudioResampledProvider(source, 48000);
            byte[] bytes = new byte[48000 * channels * sizeof(float)];
            Assert.Equal(bytes.Length, provider.Read(bytes, 0, bytes.Length));
            Assert.InRange(source.Frames, 44100, 44355);
            Assert.InRange(Math.Abs(source.Frames / 44100d - 1d), 0d, 256d / 44100d);
            Assert.Equal(44100, provider.SourceSampleRate);
            Assert.Equal(48000, provider.WaveFormat.SampleRate);
            Assert.Equal(mask, WindowsAudioBlockFormat.GetChannelMask(provider.WaveFormat));
            for (int channel = 0; channel < channels; channel++) {
                float actual = BitConverter.ToSingle(bytes, (24000 * channels + channel) * sizeof(float));
                Assert.InRange(Math.Abs(actual - (channel + 1) / 16f), 0f, 0.001f);
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => provider.Read(bytes, 0, 1));
        }
    }
}
