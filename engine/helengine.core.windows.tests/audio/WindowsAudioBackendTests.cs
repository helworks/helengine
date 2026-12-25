using helengine.audio.blocks;

namespace helengine.core.windows.tests.audio {
    /// <summary>Exercises the real manager/backend bridge through a memory-rendered mixer, never a physical stream.</summary>
    public sealed class WindowsAudioBackendTests {
        /// <summary>Checks byte interpretation, start offset, loop, paused cursor, bus/master gains and mapped stop.</summary>
        [Fact]
        public void SpatialPcmPlaybackPreservesOffsetLoopPauseAndBusSemantics() {
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.Stereo);
            using WindowsAudioBackend backend = new WindowsAudioBackend(mixer);
            AudioManager manager = new AudioManager(backend);
            AudioAsset asset = CreateAsset();
            AudioPlaybackRequest request = new AudioPlaybackRequest {
                BusId = "sfx", Loop = true, Gain = 1f, StartOffsetSeconds = 1.1f / 44100f,
                VoiceParameters = new AudioVoiceParameters { Pan = 1f }
            };
            int id = manager.Play(asset, request);
            float[] samples = new float[4];
            mixer.Render(samples, 0, 1);
            Assert.Equal(0f, samples[0]);
            Assert.Equal(0.5f, samples[1]);
            manager.SetBusPaused("sfx", true);
            mixer.Render(samples, 0, 2);
            Assert.All(samples, sample => Assert.Equal(0f, sample));
            Assert.True(backend.IsPlaying(id));
            manager.SetBusPaused("sfx", false);
            mixer.Render(samples, 0, 1);
            Assert.Equal(0.75f, samples[1]);
            mixer.Render(samples, 0, 1);
            Assert.Equal(0.25f, samples[1]);
            manager.SetBusGain("sfx", 0.5f);
            mixer.Render(samples, 0, 1);
            Assert.Equal(0.25f, samples[1]);
            manager.SetBusGain("master", 0.5f);
            mixer.Render(samples, 0, 1);
            Assert.Equal(0.1875f, samples[1]);
            manager.Stop(id);
            Assert.False(backend.IsPlaying(id));
        }
        /// <summary>Proves that complete emitter updates preserve cursor position and decode signed little endian PCM16.</summary>
        [Fact]
        public void EmitterUpdatesPreserveCursorAndSignedPcmSamples() {
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.Stereo);
            using WindowsAudioBackend backend = new WindowsAudioBackend(mixer);
            AudioAsset asset = CreateAsset();
            asset.EncodedBytes = [0, 32, 0, 128];
            int id = backend.Play(asset, new AudioPlaybackRequest { VoiceParameters = new AudioVoiceParameters { Pan = 1f } });
            float[] samples = new float[2];
            mixer.Render(samples, 0, 1);
            Assert.Equal(0.25f, samples[1]);
            backend.SetVoiceParameters(id, new AudioVoiceParameters { Pan = -1f });
            mixer.Render(samples, 0, 1);
            Assert.Equal(-1f, samples[0]);
            Assert.Equal(0f, samples[1]);
            Assert.False(backend.IsPlaying(id));
            backend.Update();
            Assert.Throws<ArgumentException>(() => backend.SetVoiceParameters(id, new AudioVoiceParameters()));
        }
        /// <summary>Fails unsupported assets before mixer consumption, preserving the legacy instance's capability.</summary>
        [Fact]
        public void InvalidSpatialInputsAreRejectedWithoutFallbackPlayback() {
            using WindowsAudioBackend legacy = new WindowsAudioBackend();
            Assert.False(legacy.SupportsSpatial);
            AudioListenerPose listener = new AudioListenerPose(new AudioPoint3(0, 0, 0), new AudioPoint3(0, 0, 1), new AudioPoint3(0, 1, 0));
            Assert.Throws<NotSupportedException>(() => legacy.SetListener(listener));
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.Stereo);
            using WindowsAudioBackend backend = new WindowsAudioBackend(mixer);
            AudioAsset asset = CreateAsset();
            AudioPlaybackRequest request = new AudioPlaybackRequest { VoiceParameters = new AudioVoiceParameters() };
            asset.SampleRate = 48000;
            Assert.Throws<NotSupportedException>(() => backend.Play(asset, request));
            asset.SampleRate = 44100;
            asset.Channels = 2;
            Assert.Throws<NotSupportedException>(() => backend.Play(asset, request));
            asset.Channels = 1;
            asset.EncodingFamilyId = "opus";
            Assert.Throws<NotSupportedException>(() => backend.Play(asset, request));
            asset.EncodingFamilyId = "pcm16";
            asset.EncodedBytes = [0];
            Assert.Throws<NotSupportedException>(() => backend.Play(asset, request));
            asset.EncodedBytes = Array.Empty<byte>();
            Assert.Throws<NotSupportedException>(() => backend.Play(asset, request));
            float[] silence = [1f, 1f];
            mixer.Render(silence, 0, 1);
            Assert.Equal(new float[] { 0f, 0f }, silence);
        }
        /// <summary>Creates explicit mono PCM16 samples 0.25, 0.5 and 0.75 at the source clock rate.</summary>
        static AudioAsset CreateAsset() {
            return new AudioAsset { SampleRate = 44100, Channels = 1, EncodingFamilyId = "pcm16", EncodedBytes = [0, 32, 0, 64, 0, 96] };
        }
    }
}
