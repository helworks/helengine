using System.Reflection;
using NAudio.Wave;

namespace helengine.core.windows.tests.audio {
    /// <summary>Locks the previous PCM stream behavior without initializing WaveOut or any endpoint.</summary>
    public sealed class WindowsAudioLegacyStreamTests {
        /// <summary>Preserves PCM16 stereo bytes when starting inside a stream and looping to its original beginning.</summary>
        [Fact]
        public void LegacyStereoPcmSeekAndLoopKeepTheOriginalBytes() {
            MethodInfo factory = typeof(WindowsAudioBackend).GetMethod("CreatePlaybackStream", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(factory);
            AudioAsset asset = new AudioAsset { SampleRate = 44100, Channels = 2, EncodedBytes = [1, 2, 3, 4, 5, 6, 7, 8] };
            using WaveStream stream = (WaveStream)factory.Invoke(null, [asset, new AudioPlaybackRequest { StartOffsetSeconds = 1.1f / 44100f, Loop = true }]);
            byte[] bytes = new byte[12];
            Assert.Equal(12, stream.Read(bytes, 0, bytes.Length));
            Assert.Equal(new byte[] { 5, 6, 7, 8, 1, 2, 3, 4, 5, 6, 7, 8 }, bytes);
            Assert.Equal(2, stream.WaveFormat.Channels);
            Assert.Equal(16, stream.WaveFormat.BitsPerSample);
        }
        /// <summary>Clamps a nonlooping seek beyond the asset to its exact whole-frame end.</summary>
        [Fact]
        public void NonloopingSeekBeyondEndFinishesWithoutReadingBytes() {
            MethodInfo factory = typeof(WindowsAudioBackend).GetMethod("CreatePlaybackStream", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(factory);
            AudioAsset asset = new AudioAsset { SampleRate = 44100, Channels = 1, EncodedBytes = [1, 2, 3, 4] };
            using WaveStream stream = (WaveStream)factory.Invoke(null, [asset, new AudioPlaybackRequest { StartOffsetSeconds = 10f }]);
            Assert.Equal(stream.Length, stream.Position);
            Assert.Equal(0, stream.Read(new byte[4], 0, 4));
        }
    }
}
