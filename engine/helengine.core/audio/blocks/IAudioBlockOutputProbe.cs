namespace helengine.audio.blocks {
    /// <summary>Describes format negotiation separately from stream creation and playback.</summary>
    public interface IAudioBlockOutputProbe {
        /// <summary>Original frames per second supplied by the game.</summary>
        int SourceSampleRate { get; }
        /// <summary>Frames per second proposed for the device stream.</summary>
        int OutputSampleRate { get; }
        /// <summary>Whether the adapter must convert source frames to the negotiated output rate.</summary>
        bool SampleRateConversion { get; }
        /// <summary>Configured frame rate of the endpoint mix.</summary>
        int MixSampleRate { get; }
        /// <summary>Number of speakers in the configured endpoint mix.</summary>
        int MixChannels { get; }
        /// <summary>Speaker mask of the endpoint mix, or zero for an unknown layout.</summary>
        int MixChannelMask { get; }
        /// <summary>Whether the endpoint accepts the proposed format.</summary>
        bool FormatAccepted { get; }
        /// <summary>Whether the requested speaker layout is preserved without remixing.</summary>
        bool LayoutMatches { get; }
        /// <summary>Whether the adapter can start with the requested conversion policy.</summary>
        bool CanStart { get; }
    }
}
