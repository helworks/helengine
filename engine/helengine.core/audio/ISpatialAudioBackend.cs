namespace helengine {
    /// <summary>Optional backend capability for live listener and mono-emitter updates; existing console backends need not implement it.</summary>
    public interface ISpatialAudioBackend : IAudioBackend {
        /// <summary>Whether this instance was configured for live spatial audio output.</summary>
        bool SupportsSpatial { get; }
        /// <summary>Moves or rotates the listener without restarting existing voices.</summary>
        void SetListener(audio.blocks.AudioListenerPose listener);
        /// <summary>Updates the complete voice parameters without changing its source cursor.</summary>
        void SetVoiceParameters(int voiceId, audio.blocks.AudioVoiceParameters parameters);
        /// <summary>Atomically updates a voice or returns false if it has finished; invalid parameters still throw.</summary>
        bool TrySetVoiceParameters(int voiceId, audio.blocks.AudioVoiceParameters parameters);
    }
}
