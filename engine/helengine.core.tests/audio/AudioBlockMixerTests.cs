using helengine.audio.blocks;

namespace helengine.core.tests.audio {
    /// <summary>Deterministic synthetic PCM proofs: no sound device or original game resources are opened.</summary>
    public sealed class AudioBlockMixerTests {
        /// <summary>Mono 2D pan reaches only its selected front speaker and saturates after summation.</summary>
        [Fact]
        public void PanAndClippingAreExplicit() {
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.Stereo);
            AudioVoiceParameters parameters = new AudioVoiceParameters { Pan = 1f, Gain = 2f };
            mixer.Play(new short[] { 32767 }, parameters);
            float[] output = new float[4];
            output[0] = 9f; output[3] = 9f;
            mixer.Render(output, 1, 1);
            Assert.Equal(new float[] { 9f, 0f, 1f, 9f }, output);
        }
        /// <summary>Pause holds the cursor while gain, movement and seek can be updated without a restart.</summary>
        [Fact]
        public void PausedVoiceKeepsCursorAndReceivesLiveGain() {
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.StereoEconomy);
            AudioVoiceParameters parameters = new AudioVoiceParameters { BusId = "sfx", Pan = -1f, Loop = true };
            int voice = mixer.Play(new short[] { 8192, 16384 }, parameters);
            float[] output = new float[2];
            mixer.Render(output, 0, 1); Assert.Equal(.25f, output[0]);
            mixer.SetBusPaused("sfx", true);
            parameters.Gain = .5f; parameters.Pan = 1f;
            mixer.SetVoiceParameters(voice, parameters);
            mixer.Render(output, 0, 1); Assert.Equal(new float[2], output);
            Assert.True(mixer.IsPlaying(voice));
            mixer.SetBusPaused("sfx", false);
            mixer.Render(output, 0, 1); Assert.Equal(.25f, output[1]); Assert.Equal(0f, output[0]);
            mixer.SeekVoice(voice, 0); mixer.SetBusGain("master", .5f); mixer.SetBusGain("sfx", .5f);
            mixer.Render(output, 0, 1); Assert.Equal(.03125f, output[1]);
            mixer.Stop(voice); Assert.False(mixer.IsPlaying(voice));
        }
        /// <summary>Directional matrices use documented channel order, silent LFE and listener orientation.</summary>
        [Fact]
        public void SurroundSpeakerMappingAndListenerRotationAreExplicit() {
            AudioListenerPose listener = new AudioListenerPose(new AudioPoint3(0, 0, 0), new AudioPoint3(0, 0, 1), new AudioPoint3(0, 1, 0));
            AudioVoiceParameters voice = new AudioVoiceParameters { Spatial = true, DistanceAttenuation = false, Position = new AudioPoint3(0, 0, 1) };
            float[] gains = new float[8];
            AudioSpatializer.CalculateGains(AudioOutputLayout.Surround51, listener, voice, gains, 0);
            Assert.Equal(1f, gains[2], 5); Assert.Equal(0f, gains[3]);
            voice.Position = new AudioPoint3(1, 0, 0);
            AudioSpatializer.CalculateGains(AudioOutputLayout.Surround71, listener, voice, gains, 0);
            Assert.Equal(1f, gains[7], 5); Assert.Equal(0f, gains[3]);
            listener = new AudioListenerPose(new AudioPoint3(0, 0, 0), new AudioPoint3(1, 0, 0), new AudioPoint3(0, 1, 0));
            AudioSpatializer.CalculateGains(AudioOutputLayout.Surround71, listener, voice, gains, 0);
            Assert.Equal(1f, gains[2], 5);
            Assert.Equal(0x3f, AudioSpatializer.GetChannelMask(AudioOutputLayout.Surround51));
            Assert.Equal(0x63f, AudioSpatializer.GetChannelMask(AudioOutputLayout.Surround71));
        }
        /// <summary>All angular positions remain finite and conserve full-range speaker power.</summary>
        [Fact]
        public void AngularSweepPreservesEnergyAndChannelBounds() {
            AudioListenerPose listener = new AudioListenerPose(new AudioPoint3(0, 0, 0), new AudioPoint3(0, 0, 1), new AudioPoint3(0, 1, 0));
            AudioVoiceParameters voice = new AudioVoiceParameters { Spatial = true, DistanceAttenuation = false };
            float[] gains = new float[8];
            foreach (AudioOutputLayout layout in new[] { AudioOutputLayout.Stereo, AudioOutputLayout.Surround51, AudioOutputLayout.Surround71 }) {
                for (int angle = -180; angle <= 180; angle++) {
                    float radians = angle * MathF.PI / 180f;
                    voice.Position = new AudioPoint3(MathF.Sin(radians), 0, MathF.Cos(radians));
                    AudioSpatializer.CalculateGains(layout, listener, voice, gains, 0);
                    float power = 0f;
                    for (int channel = 0; channel < AudioSpatializer.GetChannelCount(layout); channel++) {
                        Assert.True(float.IsFinite(gains[channel]));
                        Assert.InRange(gains[channel], -.000001f, 1.000001f);
                        power += gains[channel] * gains[channel];
                    }
                    Assert.InRange(power, .9999f, 1.0001f);
                }
            }
        }
        /// <summary>Coincident and extremely separated sources do not create NaN; rolloff reaches silence at maximum distance.</summary>
        [Fact]
        public void CoincidenceAndExtremeDistancesAreFinite() {
            AudioListenerPose listener = new AudioListenerPose(new AudioPoint3(0, 0, 0), new AudioPoint3(0, 0, 1), new AudioPoint3(0, 1, 0));
            AudioVoiceParameters voice = new AudioVoiceParameters { Spatial = true };
            float[] gains = new float[2];
            AudioSpatializer.CalculateGains(AudioOutputLayout.Stereo, listener, voice, gains, 0);
            Assert.Equal(gains[0], gains[1]); Assert.True(gains[0] > 0f);
            voice.Position = new AudioPoint3(float.MaxValue, 0, 0);
            AudioSpatializer.CalculateGains(AudioOutputLayout.Stereo, listener, voice, gains, 0);
            Assert.Equal(new float[2], gains);
            voice.DistanceAttenuation = false;
            AudioSpatializer.CalculateGains(AudioOutputLayout.Stereo, listener, voice, gains, 0);
            Assert.Equal(1f, gains[1]);
        }
        /// <summary>Large positive and negative sums cancel before clipping, including maximum finite gains.</summary>
        [Fact]
        public void ExtremeVoiceGainRemainsFiniteAndCancelsBeforeClipping() {
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.Stereo, 4096);
            AudioVoiceParameters voice = new AudioVoiceParameters { Gain = float.MaxValue, Pan = 1f };
            for (int i = 0; i < 2048; i++) { mixer.Play(new short[] { 16384 }, voice); }
            for (int i = 0; i < 2048; i++) { mixer.Play(new short[] { -16384 }, voice); }
            float[] output = new float[2]; mixer.Render(output, 0, 1);
            Assert.Equal(new float[2], output);
        }
        /// <summary>Steady rendering and existing-bus voice updates allocate no managed memory after warmup.</summary>
        [Fact]
        public void HotPathDoesNotAllocate() {
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.Surround71);
            AudioVoiceParameters voice = new AudioVoiceParameters { Loop = true, Spatial = true, Position = new AudioPoint3(1, 0, 1) };
            int id = mixer.Play(new short[] { 100, -100 }, voice);
            float[] output = new float[256];
            for (int i = 0; i < 50; i++) { mixer.Render(output, 0, 32); mixer.SetVoiceParameters(id, voice); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) { mixer.Render(output, 0, 32); mixer.SetVoiceParameters(id, voice); }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        /// <summary>Invalid configuration fails explicitly without changing active playback.</summary>
        [Fact]
        public void InvalidStateIsRejected() {
            Assert.Throws<ArgumentOutOfRangeException>(() => new AudioPoint3(float.NaN, 0, 0));
            Assert.Throws<ArgumentException>(() => new AudioListenerPose(default, new AudioPoint3(0, 1, 0), new AudioPoint3(0, 1, 0)));
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.Stereo, 1);
            AudioVoiceParameters voice = new AudioVoiceParameters { Gain = float.NaN };
            Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Play(new short[] { 1 }, voice));
            voice.Gain = 1f; voice.Pan = 2f;
            Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Play(new short[] { 1 }, voice));
            voice.Pan = 0f; voice.MaxDistance = voice.MinDistance;
            Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Play(new short[] { 1 }, voice));
            Assert.Throws<ArgumentOutOfRangeException>(() => mixer.SetBusGain("sfx", float.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Render(new float[2], int.MaxValue, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Render(new float[2], 0, int.MaxValue));
        }
        /// <summary>Loop boundaries, end offsets, master pause, capacity and stale voice identifiers have deterministic behavior.</summary>
        [Fact]
        public void LoopOffsetsCapacityAndMasterPauseAreStable() {
            AudioBlockMixer mixer = new AudioBlockMixer(44100, AudioOutputLayout.StereoEconomy, 1);
            AudioVoiceParameters parameters = new AudioVoiceParameters { Pan = 1f, Loop = true, StartFrame = 1 };
            int id = mixer.Play(new short[] { 8192, 16384 }, parameters);
            Assert.Throws<InvalidOperationException>(() => mixer.Play(new short[] { 1 }, parameters));
            float[] output = new float[6];
            mixer.Render(output, 0, 3);
            Assert.Equal(new float[] { 0f, .5f, 0f, .25f, 0f, .5f }, output);
            mixer.SetBusPaused("master", true); mixer.Render(output, 0, 3); Assert.Equal(new float[6], output);
            mixer.SetBusPaused("master", false); mixer.Render(output, 0, 1); Assert.Equal(.25f, output[1]);
            mixer.Stop(id); parameters.Loop = false; parameters.StartFrame = 2;
            int replacement = mixer.Play(new short[] { 1, 2 }, parameters);
            Assert.NotEqual(id, replacement);
            Assert.Throws<ArgumentException>(() => mixer.SeekVoice(id, 0));
            mixer.Render(output, 0, 1); Assert.False(mixer.IsPlaying(replacement));
            Assert.Equal(0f, output[1]);
        }
        /// <summary>Economical linear-pan endpoints cannot overflow intermediate float arithmetic at maximum source gain.</summary>
        [Fact]
        public void EconomyExtremeGainEndpointsStayFinite() {
            AudioListenerPose listener = new AudioListenerPose(default, new AudioPoint3(0, 0, 1), new AudioPoint3(0, 1, 0));
            AudioVoiceParameters voice = new AudioVoiceParameters { Gain = float.MaxValue };
            float[] gains = new float[2];
            foreach (float pan in new float[] { -1f, 0f, 1f }) {
                voice.Pan = pan;
                AudioSpatializer.CalculateGains(AudioOutputLayout.StereoEconomy, listener, voice, gains, 0);
                Assert.True(float.IsFinite(gains[0])); Assert.True(float.IsFinite(gains[1]));
                Assert.Equal(float.MaxValue * ((1f - pan) * .5f), gains[0]);
                Assert.Equal(float.MaxValue * ((1f + pan) * .5f), gains[1]);
            }
        }
    }
}
