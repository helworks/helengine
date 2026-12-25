namespace helengine {
    /// <summary>
    /// Describes one runtime playback request issued through the shared audio manager.
    /// </summary>
    public sealed class AudioPlaybackRequest : IDisposable {
        /// <summary>Only a copy of event defaults belongs to the request. A caller-supplied emitter stays borrowed.</summary>
        [NativeOwnedMember]
        audio.blocks.AudioVoiceParameters VoiceSnapshot;

        /// <summary>Creates a playback request without an emitter.</summary>
        public AudioPlaybackRequest() {
        }

        /// <summary>Copies the event emitter before the caller can mutate its defaults.</summary>
        internal AudioPlaybackRequest(audio.blocks.AudioVoiceParameters source) {
            if (source != null) {
                VoiceSnapshot = new audio.blocks.AudioVoiceParameters();
                VoiceSnapshot.CopyFrom(source);
                VoiceParameters = VoiceSnapshot;
            }
        }

        /// <summary>Releases only the private snapshot, even after the emitter was overridden.</summary>
        public void Dispose() {
            VoiceParameters = null;
            NativeOwnership.Release(ref VoiceSnapshot);
        }

        /// <summary>Optional mono emitter configuration. Null preserves the existing backend path; request bus, gain, loop and offset take precedence at start.</summary>
        public audio.blocks.AudioVoiceParameters VoiceParameters { get; set; }

        /// <summary>
        /// Gets or sets the target mixer bus identifier.
        /// </summary>
        public string BusId { get; set; } = "master";

        /// <summary>
        /// Gets or sets whether playback should loop.
        /// </summary>
        public bool Loop { get; set; }

        /// <summary>
        /// Gets or sets the linear gain multiplier applied to playback.
        /// </summary>
        public float Gain { get; set; } = 1f;

        /// <summary>
        /// Gets or sets how many seconds into the asset playback should begin (0 plays from the start). Only backends that
        /// implement <see cref="ISeekableAudioBackend"/> honour it; other backends (for example consoles that stream
        /// fixed sound banks) ignore it and always start at the beginning, so callers that need an exact position check
        /// <see cref="AudioManager.SupportsStartOffset"/> first.
        /// </summary>
        public float StartOffsetSeconds { get; set; }
    }
}
