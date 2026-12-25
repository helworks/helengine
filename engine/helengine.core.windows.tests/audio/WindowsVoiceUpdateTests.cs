using helengine.audio.blocks;

namespace helengine.core.windows.tests.audio {
    /// <summary>Checks real Windows backend routing without initializing WaveOut or WASAPI devices.</summary>
    public sealed class WindowsVoiceUpdateTests {
        /// <summary>Mixer completion before or after backend cleanup yields false atomically, while invalid parameters remain errors.</summary>
        [Fact]
        public void ExpiredBlockUpdatesReturnFalseAndStrictUpdatesThrow() {
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.Stereo);
            using WindowsAudioBackend backend = new WindowsAudioBackend(mixer);
            AudioManager manager = new AudioManager(backend);
            AudioAsset asset = new AudioAsset { Channels = 1, SampleRate = 44100, EncodingFamilyId = "pcm16", EncodedBytes = new byte[] { 0, 32 } };
            int id = manager.Play(asset, new AudioPlaybackRequest { VoiceParameters = new AudioVoiceParameters() });
            Assert.True(manager.TrySetVoiceParameters(id, new AudioVoiceParameters { Gain = .5f }));
            float[] output = new float[2]; mixer.Render(output, 0, 1);
            Assert.False(backend.TrySetVoiceParameters(id, new AudioVoiceParameters()));
            Assert.Throws<ArgumentException>(() => backend.SetVoiceParameters(id, new AudioVoiceParameters()));
            Assert.Throws<ArgumentOutOfRangeException>(() => backend.TrySetVoiceParameters(id, new AudioVoiceParameters { Gain = float.NaN }));
            Assert.False(manager.TrySetVoiceParameters(id, new AudioVoiceParameters()));
            backend.Update();
            Assert.False(backend.TrySetVoiceParameters(id, new AudioVoiceParameters()));
            Assert.False(manager.TrySetVoiceParameters(id, new AudioVoiceParameters()));
        }
    }
}
