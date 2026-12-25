using helengine.audio.blocks;

namespace helengine.core.tests.audio {
    /// <summary>Device-free capability double that records manager forwarding and active voice updates.</summary>
    sealed class SpatialRecordingAudioBackend : ISpatialAudioBackend, ISeekableAudioBackend {
        /// <summary>Last request delivered through Play.</summary>
        public AudioPlaybackRequest Request;
        /// <summary>Number of starts; updates must not increase this count.</summary>
        public int PlayCount;
        /// <summary>Last live parameter snapshot reference delivered by the manager.</summary>
        public AudioVoiceParameters Parameters;
        /// <summary>Last listener pose delivered by the manager.</summary>
        public AudioListenerPose Listener;
        /// <summary>Instance capability, allowing a legacy configuration to decline spatial output.</summary>
        public bool SupportsSpatial { get; set; } = true;
        /// <summary>Records a start and returns the count as a stable identifier.</summary>
        public int Play(AudioAsset asset, AudioPlaybackRequest request) { Request = request; return ++PlayCount; }
        /// <summary>Records the listener without opening a device.</summary>
        public void SetListener(AudioListenerPose listener) { Listener = listener; }
        /// <summary>Records a live update without starting playback.</summary>
        public void SetVoiceParameters(int voiceId, AudioVoiceParameters parameters) { Parameters = parameters; }
        /// <summary>Records a valid active update without starting playback.</summary>
        public bool TrySetVoiceParameters(int voiceId, AudioVoiceParameters parameters) { parameters.Validate(); Parameters = parameters; return true; }
        /// <summary>Device-free stop stub.</summary>
        public void Stop(int voiceId) { }
        /// <summary>Device-free bus gain stub.</summary>
        public void SetBusGain(string busId, float gain) { }
        /// <summary>Device-free pause stub.</summary>
        public void SetBusPaused(string busId, bool paused) { }
        /// <summary>Reports active identifiers until the manager stops tracking them.</summary>
        public bool IsPlaying(int voiceId) { return true; }
        /// <summary>Device-free maintenance stub.</summary>
        public void Update() { }
    }
}
