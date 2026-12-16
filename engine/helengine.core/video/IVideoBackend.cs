namespace helengine {
    /// <summary>Platform-owned single-stream video control and fullscreen presentation. Consoles implement this directly without a desktop media decoder.</summary>
    public interface IVideoBackend {
        /// <summary>Gets the latest stream lifecycle state; Finished is reserved for natural non-looping completion.</summary>
        VideoPlaybackState State { get; }
        /// <summary>Gets the current audio-clock playback position in seconds, or zero while closed.</summary>
        float CurrentTime { get; }
        /// <summary>Gets the opened stream duration in seconds, or zero while closed.</summary>
        float Duration { get; }
        /// <summary>Gets diagnostic text when State is Faulted, or an empty string otherwise.</summary>
        string Error { get; }
        /// <summary>Gets backend-owned live measurements whose lifetime covers this backend.</summary>
        [NativeBorrowedReturn]
        VideoPlaybackTelemetry Telemetry { get; }
        /// <summary>Replaces the current stream with the supplied content path, stopping previous playback. Preserves loop and volume settings and reports failures explicitly.</summary>
        void Open(string path);
        /// <summary>Starts the opened stream; rewinds a Finished stream before starting.</summary>
        void Play();
        /// <summary>Pauses playback without losing the current position.</summary>
        void Pause();
        /// <summary>Resumes paused playback from the retained position.</summary>
        void Resume();
        /// <summary>Stops playback and rewinds to the beginning without reporting natural completion.</summary>
        void Stop();
        /// <summary>Seeks to a nonnegative position in seconds, clamped to duration, while preserving playing or paused state.</summary>
        void Seek(float seconds);
        /// <summary>Enables or disables automatic restart at end; looping does not enter Finished.</summary>
        void SetLoop(bool loop);
        /// <summary>Applies linear audio volume in the inclusive range zero to one.</summary>
        void SetVolume(float volume);
        /// <summary>Advances bounded platform streaming and fullscreen presentation work once per engine update.</summary>
        void Update();
    }
}
