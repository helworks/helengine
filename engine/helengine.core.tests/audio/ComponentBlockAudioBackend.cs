using helengine.audio.blocks;

namespace helengine.core.tests.audio {
    /// <summary>Device-free component test backend using the real mixer and reusable control snapshots.</summary>
    sealed class ComponentBlockAudioBackend : ISpatialAudioBackend {
        /// <summary>Real mixer used to exercise completion and cursor behavior.</summary>
        public readonly AudioBlockMixer Mixer = new AudioBlockMixer(44100, AudioOutputLayout.Stereo);
        /// <summary>Reusable snapshot for inspecting parameters without allocation in control updates.</summary>
        public readonly AudioVoiceParameters LastParameters = new AudioVoiceParameters();
        /// <summary>Reusable source data; tests do not decode or play a physical device.</summary>
        readonly short[] Samples = new short[] { 8192, 16384 };
        /// <summary>Number of Play calls used to detect accidental restarts.</summary>
        public int PlayCount;
        /// <summary>Most recent legacy request, or null for block-only tests.</summary>
        public AudioPlaybackRequest LegacyRequest;
        /// <summary>Whether this test backend supports block controls.</summary>
        public bool SupportsSpatial => true;
        /// <summary>Starts the real mixer only for explicit block parameters; legacy requests are recorded separately.</summary>
        public int Play(AudioAsset asset, AudioPlaybackRequest request) {
            PlayCount++;
            if (request.VoiceParameters == null) { LegacyRequest = request; return 100000; }
            LastParameters.CopyFrom(request.VoiceParameters);
            LastParameters.Gain = request.Gain; LastParameters.BusId = request.BusId; LastParameters.Loop = request.Loop;
            return Mixer.Play(Samples, LastParameters);
        }
        /// <summary>Updates the same source cursor without restarting.</summary>
        public void SetVoiceParameters(int voiceId, AudioVoiceParameters parameters) { Mixer.SetVoiceParameters(voiceId, parameters); LastParameters.CopyFrom(parameters); }
        /// <summary>Returns false only for a completed mixer identifier.</summary>
        public bool TrySetVoiceParameters(int voiceId, AudioVoiceParameters parameters) {
            bool active = Mixer.TrySetVoiceParameters(voiceId, parameters);
            if (active) { LastParameters.CopyFrom(parameters); }
            return active;
        }
        /// <summary>Updates the mixer's explicit listener.</summary>
        public void SetListener(AudioListenerPose listener) { Mixer.SetListener(listener); }
        /// <summary>Stops a borrowed source.</summary>
        public void Stop(int voiceId) { Mixer.Stop(voiceId); }
        /// <summary>Changes a mixer bus gain.</summary>
        public void SetBusGain(string busId, float gain) { Mixer.SetBusGain(busId, gain); }
        /// <summary>Freezes or resumes mixer cursors.</summary>
        public void SetBusPaused(string busId, bool paused) { Mixer.SetBusPaused(busId, paused); }
        /// <summary>Queries active mixer identifiers.</summary>
        public bool IsPlaying(int voiceId) { return voiceId == 100000 || Mixer.IsPlaying(voiceId); }
        /// <summary>No output-device maintenance is needed.</summary>
        public void Update() { }
    }
}
