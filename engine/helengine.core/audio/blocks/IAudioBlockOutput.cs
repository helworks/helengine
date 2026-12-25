namespace helengine.audio.blocks {
    /// <summary>Plays a borrowed PCM source on a platform-selected device. The owner serializes lifecycle and progress calls.</summary>
    public interface IAudioBlockOutput : IDisposable {
        /// <summary>Stable adapter identifier used in diagnostics without depending on a device name.</summary>
        string Name { get; }
        /// <summary>Failure reported by the output thread, retained through Stop for the session owner.</summary>
        Exception PlaybackError { get; }
        /// <summary>Checks the requested format without starting playback. Start must recheck its actual device.</summary>
        IAudioBlockOutputProbe Probe(IAudioBlockSource source, bool allowSampleRateConversion);
        /// <summary>Starts pulling from the borrowed source. Conversion must be explicit and preserve the channel order.</summary>
        void Start(IAudioBlockSource source, bool allowSampleRateConversion, bool collectProgress);
        /// <summary>Reports an immutable observation, or null before the first measured session.</summary>
        IAudioBlockOutputProgress GetProgress();
        /// <summary>Yields once to the active output between drain polls. The caller must recheck progress and errors.</summary>
        void WaitForNextPoll();
        /// <summary>Quiesces callbacks and releases the current stream. The caller can then start another segment.</summary>
        void Stop();
    }
}
