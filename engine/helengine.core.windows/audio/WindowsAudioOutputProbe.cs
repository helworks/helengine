using helengine.audio.blocks;

namespace helengine {
    /// <summary>Records a read-only endpoint negotiation; acceptance is not evidence of audible physical speaker output.</summary>
    public sealed class WindowsAudioOutputProbe : IAudioBlockOutputProbe {
        /// <summary>Gets the unmodified asset and producer frame rate.</summary>
        public int SourceSampleRate { get; init; }
        /// <summary>Gets the negotiated device frame rate.</summary>
        public int OutputSampleRate { get; init; }
        /// <summary>Gets whether an explicitly enabled WDL frequency conversion is required.</summary>
        public bool SampleRateConversion => SourceSampleRate != OutputSampleRate;
        /// <summary>Gets the Windows endpoint identifier used by this negotiation.</summary>
        public string EndpointId { get; init; }
        /// <summary>Gets the endpoint's reported name.</summary>
        public string EndpointName { get; init; }
        /// <summary>Gets its configured shared mix sample rate.</summary>
        public int MixSampleRate { get; init; }
        /// <summary>Gets its configured shared mix channel count.</summary>
        public int MixChannels { get; init; }
        /// <summary>Gets its declared Windows speaker mask, or zero when unknown.</summary>
        public int MixChannelMask { get; init; }
        /// <summary>Gets whether WASAPI accepts the exact proposed float format.</summary>
        public bool FormatAccepted { get; init; }
        /// <summary>Gets whether the configured endpoint mask matches the proposal exactly.</summary>
        public bool LayoutMatches { get; init; }
        /// <summary>Gets whether playback may initialize without a hidden channel layout conversion.</summary>
        public bool CanStart => FormatAccepted && LayoutMatches;
    }
}
