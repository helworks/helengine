using helengine.audio.blocks;

namespace helengine.core.tests.audio {
    /// <summary>Checks named events preserve legacy playback metadata while adding explicit optional spatial control.</summary>
    public sealed class AudioEventTests {
        /// <summary>Registration snapshots gain, loop, offset, bus and emitter defaults for repeatable starts.</summary>
        [Fact]
        public void EventDefaultsAreSnapshotsAndLiveUpdatesDoNotRestart() {
            SpatialRecordingAudioBackend backend = new SpatialRecordingAudioBackend();
            AudioManager manager = new AudioManager(backend);
            AudioPlaybackRequest request = new AudioPlaybackRequest { BusId = "sfx", Gain = 2f, Loop = true, StartOffsetSeconds = 1.25f, VoiceParameters = new AudioVoiceParameters { Spatial = true } };
            manager.RegisterEvent("impact", new AudioEventDefinition(new AudioAsset(), request));
            request.Gain = .1f; request.VoiceParameters.Pan = 1f;
            int voice = manager.PlayEvent("IMPACT");
            Assert.Equal(2f, backend.Request.Gain); Assert.True(backend.Request.Loop);
            Assert.Equal(1.25f, backend.Request.StartOffsetSeconds); Assert.Equal("sfx", backend.Request.BusId);
            Assert.Equal(0f, backend.Request.VoiceParameters.Pan);
            manager.SetVoiceParameters(voice, new AudioVoiceParameters { Gain = .4f, Spatial = true, Position = new AudioPoint3(1, 2, 3) });
            Assert.Equal(1, backend.PlayCount); Assert.Equal(.4f, backend.Parameters.Gain);
            manager.SetListener(new AudioListenerPose(default, new AudioPoint3(0, 0, 1), new AudioPoint3(0, 1, 0)));
            Assert.NotNull(backend.Listener);
        }
        /// <summary>Each play owns its default copy. A borrowed override remains valid after disposing that play.</summary>
        [Fact]
        public void EventSnapshotLifetimeDoesNotIncludeOverridesOrOtherPlays() {
            SpatialRecordingAudioBackend backend = new SpatialRecordingAudioBackend();
            AudioManager manager = new AudioManager(backend);
            AudioVoiceParameters original = new AudioVoiceParameters { Pan = .25f };
            AudioPlaybackRequest defaults = new AudioPlaybackRequest { VoiceParameters = original };
            manager.RegisterEvent("door", new AudioEventDefinition(new AudioAsset(), defaults));
            original.Pan = .75f;
            manager.PlayEvent("door");
            AudioPlaybackRequest first = backend.Request;
            Assert.NotSame(original, first.VoiceParameters);
            Assert.Equal(.25f, first.VoiceParameters.Pan);
            first.VoiceParameters.Pan = 1f;
            AudioVoiceParameters replacement = new AudioVoiceParameters { Pan = -.5f };
            manager.PlayEvent("door", replacement);
            Assert.Same(replacement, backend.Request.VoiceParameters);
            backend.Request.Dispose();
            backend.Request.Dispose();
            Assert.Null(backend.Request.VoiceParameters);
            Assert.Equal(-.5f, replacement.Pan);
            manager.PlayEvent("door");
            Assert.NotSame(first.VoiceParameters, backend.Request.VoiceParameters);
            first.Dispose();
            Assert.Equal(.25f, backend.Request.VoiceParameters.Pan);
            Assert.Equal(.75f, original.Pan);
        }

        /// <summary>An instance without spatial configuration rejects emitter work and continues to accept legacy Play.</summary>
        [Fact]
        public void UnsupportedInstanceRejectsSpatialAndPreservesLegacy() {
            SpatialRecordingAudioBackend backend = new SpatialRecordingAudioBackend { SupportsSpatial = false };
            AudioManager manager = new AudioManager(backend);
            Assert.False(manager.SupportsSpatialAudio); Assert.True(manager.SupportsStartOffset);
            Assert.Throws<NotSupportedException>(() => manager.Play(new AudioAsset(), new AudioPlaybackRequest { VoiceParameters = new AudioVoiceParameters() }));
            manager.Play(new AudioAsset(), new AudioPlaybackRequest { StartOffsetSeconds = .5f, Loop = true });
            Assert.Equal(.5f, backend.Request.StartOffsetSeconds); Assert.True(backend.Request.Loop);
            Assert.Throws<KeyNotFoundException>(() => manager.PlayEvent("absent"));
            Assert.Throws<ArgumentOutOfRangeException>(() => manager.SetBusGain("sfx", 1.1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => manager.Play(new AudioAsset(), new AudioPlaybackRequest { Gain = float.NaN }));
            backend.SupportsSpatial = true;
            Assert.True(manager.SupportsSpatialAudio);
            manager.Play(new AudioAsset(), new AudioPlaybackRequest { VoiceParameters = new AudioVoiceParameters() });
            backend.SupportsSpatial = false;
            Assert.False(manager.SupportsSpatialAudio);
        }
    }
}
