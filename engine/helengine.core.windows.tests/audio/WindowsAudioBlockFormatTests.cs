using NAudio.Wave;

namespace helengine.core.windows.tests.audio {
    /// <summary>Verifies serialized float formats and byte transport without Windows endpoint access.</summary>
    public sealed class WindowsAudioBlockFormatTests {
        /// <summary>Checks exact masks, subtype, independent channel order, large reads and byte-range guards.</summary>
        [Theory]
        [InlineData(2, 3)]
        [InlineData(6, 0x3F)]
        [InlineData(8, 0x63F)]
        public void WholeFrameReadsPreserveEverySpeakerAndBufferOffset(int channels, int mask) {
            MarkerBlockSource source = new MarkerBlockSource(channels, mask);
            WindowsAudioBlockProvider provider = new WindowsAudioBlockProvider(source);
            WaveFormatExtensible format = Assert.IsType<WaveFormatExtensible>(provider.WaveFormat);
            Assert.Equal(mask, WindowsAudioBlockFormat.GetChannelMask(format));
            Assert.Equal(32, format.BitsPerSample);
            Assert.Equal(new Guid("00000003-0000-0010-8000-00aa00389b71"), format.SubFormat);
            byte[] bytes = new byte[1031 * channels * sizeof(float) + 10];
            Array.Fill(bytes, (byte)0xA5);
            int count = bytes.Length - 10;
            Assert.Equal(count, provider.Read(bytes, 5, count));
            Assert.Equal(1031, source.Frames);
            Assert.All(bytes.Take(5), value => Assert.Equal((byte)0xA5, value));
            Assert.All(bytes.TakeLast(5), value => Assert.Equal((byte)0xA5, value));
            for (int sample = 0; sample < 1031 * channels; sample++) {
                Assert.Equal((sample % channels + 1) / 16f, BitConverter.ToSingle(bytes, 5 + sample * sizeof(float)));
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => provider.Read(bytes, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => provider.Read(new float[channels], -1, channels));
        }
        /// <summary>Rejects ambiguous eight-channel order and distinguishes 5.1 side/back layouts.</summary>
        [Fact]
        public void UnsupportedMasksCannotMasqueradeAsKnownLayouts() {
            Assert.Throws<NotSupportedException>(() => new WindowsAudioBlockProvider(new MarkerBlockSource(8, 0xFF)));
            Assert.Throws<NotSupportedException>(() => new WindowsAudioBlockProvider(new MarkerBlockSource(6, 0x60F)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WindowsAudioBlockProvider(new MarkerBlockSource(2, 3, 0)));
            WaveFormat stereo = WindowsAudioBlockFormat.Create(new MarkerBlockSource(2, 3));
            WaveFormat surround = WindowsAudioBlockFormat.Create(new MarkerBlockSource(6, 0x3F));
            Assert.False(WindowsAudioBlockFormat.IsExactLayout(surround, stereo));
            Assert.False(WindowsAudioBlockFormat.IsExactLayout(surround, new WaveFormat(48000, 16, 6)));
            Assert.True(WindowsAudioBlockFormat.IsExactLayout(stereo, new WaveFormat(48000, 16, 2)));
        }
    }
}
