using helengine.audio.blocks;

namespace helengine.core.tests.audio {
    /// <summary>Exercises the actual Core, Entity hierarchy and AudioSourceComponent against synthetic silent-device mixing.</summary>
    public sealed class AudioSourceSpatialTests {
        /// <summary>Default component playback retains the legacy request with no implicit channel conversion.</summary>
        [Fact]
        public void DefaultSourcePreservesLegacyPlayback() {
            ComponentBlockAudioBackend backend = new ComponentBlockAudioBackend();
            Core core = CreateCore(backend);
            AudioSourceComponent source = AddSource(CreateEntity(core), null);
            source.Loop = true; source.Gain = .3f; source.BusId = "music";
            source.Play(); source.Update();
            Assert.Null(source.VoiceParameters); Assert.Null(backend.LegacyRequest.VoiceParameters);
            Assert.True(backend.LegacyRequest.Loop); Assert.Equal(.3f, backend.LegacyRequest.Gain);
            Assert.Equal("music", backend.LegacyRequest.BusId); Assert.Equal(1, backend.PlayCount);
        }
        /// <summary>Spatial emitters use the composed world location and live gain while paused without advancing or restarting the source.</summary>
        [Fact]
        public void SpatialSourceFollowsParentWorldTransformAndLiveControls() {
            ComponentBlockAudioBackend backend = new ComponentBlockAudioBackend();
            Core core = CreateCore(backend);
            Entity parent = CreateEntity(core); parent.LocalPosition = new float3(10, 2, -20); parent.LocalScale = new float3(2, 2, 2);
            float4.CreateFromYawPitchRoll(.5f, 0f, 0f, out float4 rotation); parent.LocalOrientation = rotation;
            Entity emitter = CreateEntity(core); emitter.LocalPosition = new float3(3, 4, 5); parent.AddChild(emitter);
            AudioSourceComponent source = AddSource(emitter, new AudioVoiceParameters { Spatial = true, DistanceAttenuation = false });
            source.Loop = true; source.BusId = "sfx"; source.Play();
            AssertPosition(emitter.Position, backend.LastParameters.Position);
            core.AudioManager.SetBusPaused("sfx", true);
            parent.LocalPosition = new float3(-4, 1, -9); source.Gain = .25f; source.Update();
            AssertPosition(emitter.Position, backend.LastParameters.Position); Assert.Equal(.25f, backend.LastParameters.Gain);
            float[] output = new float[4]; backend.Mixer.Render(output, 0, 2); Assert.Equal(new float[4], output);
            core.AudioManager.SetBusPaused("sfx", false); source.Update(); backend.Mixer.Render(output, 0, 1);
            Assert.True(output[0] != 0f || output[1] != 0f); Assert.Equal(1, backend.PlayCount);
            Assert.True(core.AudioManager.TrySetVoiceParameters(source.ActiveVoiceId, backend.LastParameters));
        }
        /// <summary>Engine -Z camera basis and a rotated/scaled parent preserve audible left/right through the shared Z reflection.</summary>
        [Fact]
        public void CameraListenerAndParentedSourcesPreserveLeftRight() {
            ComponentBlockAudioBackend backend = new ComponentBlockAudioBackend(); Core core = CreateCore(backend);
            Entity parent = CreateEntity(core); parent.LocalPosition = new float3(10, 2, -20); parent.LocalScale = new float3(2, 3, 4);
            float4.CreateFromYawPitchRoll(.75f, 0f, 0f, out float4 rotation); parent.LocalOrientation = rotation;
            Entity camera = CreateEntity(core); parent.AddChild(camera);
            AudioListenerPose listener = AudioSourceComponent.CreateListenerPose(camera);
            float3 expectedForward = float4.RotateVector(new float3(0, 0, -1), camera.Orientation);
            AssertPosition(expectedForward, listener.Forward);
            Assert.Equal(1f, MathF.Sqrt(listener.Forward.X * listener.Forward.X + listener.Forward.Y * listener.Forward.Y + listener.Forward.Z * listener.Forward.Z), 5);
            Entity emitter = CreateEntity(core); emitter.LocalPosition = new float3(1, 0, 0); parent.AddChild(emitter);
            AudioSourceComponent source = AddSource(emitter, new AudioVoiceParameters { Spatial = true, DistanceAttenuation = false }); source.Loop = true; source.Play();
            float[] gains = new float[2]; AudioSpatializer.CalculateGains(AudioOutputLayout.Stereo, listener, backend.LastParameters, gains, 0);
            Assert.InRange(gains[0], 0f, .001f); Assert.InRange(gains[1], .999f, 1f);
            emitter.LocalPosition = new float3(-1, 0, 0); source.Update();
            AudioSpatializer.CalculateGains(AudioOutputLayout.Stereo, listener, backend.LastParameters, gains, 0);
            Assert.InRange(gains[1], 0f, .001f); Assert.InRange(gains[0], .999f, 1f);
            Entity identityCamera = CreateEntity(core);
            AudioListenerPose identity = AudioSourceComponent.CreateListenerPose(identityCamera);
            Assert.Equal(1f, identity.Forward.Z); Assert.Equal(1f, identity.Right.X);
        }
        /// <summary>Completion between component updates is a normal false result while malformed parameters still throw and Set stays strict.</summary>
        [Fact]
        public void FinishedVoiceRetiresWithoutMaskingInvalidParameters() {
            ComponentBlockAudioBackend backend = new ComponentBlockAudioBackend(); Core core = CreateCore(backend);
            AudioSourceComponent source = AddSource(CreateEntity(core), new AudioVoiceParameters { Pan = 1f });
            int id = source.Play(); float[] output = new float[4]; backend.Mixer.Render(output, 0, 2);
            Assert.False(backend.Mixer.IsPlaying(id)); source.Update(); Assert.Equal(-1, source.ActiveVoiceId);
            Assert.False(core.AudioManager.TrySetVoiceParameters(id, new AudioVoiceParameters()));
            Assert.Throws<ArgumentOutOfRangeException>(() => core.AudioManager.TrySetVoiceParameters(id, new AudioVoiceParameters { Gain = float.NaN }));
            Assert.Throws<ArgumentException>(() => backend.Mixer.SetVoiceParameters(id, new AudioVoiceParameters()));
            Assert.False(backend.Mixer.TrySetVoiceParameters(id, new AudioVoiceParameters()));
        }
        /// <summary>In-place 2D updates can change pan and source gain with no managed allocation after warmup.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ComponentHotUpdateDoesNotAllocateOrRestart(bool spatial) {
            ComponentBlockAudioBackend backend = new ComponentBlockAudioBackend(); Core core = CreateCore(backend);
            Entity parent = CreateEntity(core); Entity emitter = CreateEntity(core); parent.AddChild(emitter);
            AudioSourceComponent source = AddSource(emitter, new AudioVoiceParameters { Spatial = spatial, Pan = -1f }); source.Loop = true; source.Play();
            for (int i = 0; i < 50; i++) { source.Update(); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) { parent.LocalPosition = new float3(i, 0, -1); source.Gain = .25f; source.VoiceParameters.Pan = 1f; source.Update(); }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Equal(1, backend.PlayCount); Assert.Equal(1f, backend.LastParameters.Pan); Assert.Equal(.25f, backend.LastParameters.Gain);
            Assert.Throws<InvalidOperationException>(() => source.VoiceParameters = null);
            source.Stop(); source.VoiceParameters = null;
        }
        /// <summary>Replacing an authored asset reference does not dereference null or change the current clip's loop default midvoice.</summary>
        [Fact]
        public void ChangingClipReferenceLeavesActiveVoiceControlsValid() {
            ComponentBlockAudioBackend backend = new ComponentBlockAudioBackend(); Core core = CreateCore(backend);
            AudioSourceComponent source = AddSource(CreateEntity(core), new AudioVoiceParameters());
            source.Clip.DefaultLoop = true; source.Play(); source.Clip = null; source.Gain = .5f; source.Update();
            Assert.True(backend.LastParameters.Loop); Assert.Equal(.5f, backend.LastParameters.Gain); Assert.Equal(1, backend.PlayCount);
        }
        /// <summary>Configures a real headless Core with an explicit test backend.</summary>
        static Core CreateCore(ComponentBlockAudioBackend backend) {
            Core core = new Core(new CoreInitializationOptions { ContentStreamSource = new HostFileSystemContentStreamSource(AppContext.BaseDirectory) });
            core.Initialize(null, null, null, new PlatformInfo("test", "test-version")); core.SetAudioBackend(backend); return core;
        }
        /// <summary>Creates a real entity ready to own children and components.</summary>
        static Entity CreateEntity(Core core) { Entity entity = new Entity(core); entity.InitComponents(); entity.InitChildren(); return entity; }
        /// <summary>Attaches a manually controlled source without triggering automatic starts.</summary>
        static AudioSourceComponent AddSource(Entity entity, AudioVoiceParameters parameters) {
            AudioSourceComponent source = new AudioSourceComponent { PlayOnStart = false, Clip = new AudioAsset(), VoiceParameters = parameters };
            entity.AddComponent(source); return source;
        }
        /// <summary>Checks the shared world-to-audio reflection with finite precision at the PCM boundary.</summary>
        static void AssertPosition(float3 expected, AudioPoint3 actual) {
            Assert.Equal((float)expected.X, actual.X, 4); Assert.Equal((float)expected.Y, actual.Y, 4); Assert.Equal(-(float)expected.Z, actual.Z, 4);
        }
    }
}
