namespace helengine.audio.blocks {
    /// <summary>Validates the interleaved PCM profiles shared by the default queue and output adapters.</summary>
    public static class AudioBlockFormat {
        /// <summary>Rejects unsupported rates and ambiguous speaker orders before the first sample is transferred.</summary>
        public static void Validate(IAudioBlockSource source) {
            ArgumentNullException.ThrowIfNull(source);
            if (source.SampleRate < 8000 || source.SampleRate > 192000) {
                throw new ArgumentOutOfRangeException(nameof(source), "Block sample rate must be 8000..192000 Hz.");
            }
            bool supported = (source.ChannelCount == 2 && source.ChannelMask == 3)
                || (source.ChannelCount == 6 && source.ChannelMask == 0x3F)
                || (source.ChannelCount == 8 && source.ChannelMask == 0x63F);
            if (!supported) {
                throw new NotSupportedException($"Unsupported block layout: {source.ChannelCount} channels, mask 0x{source.ChannelMask:X}. Expected FL FR [FC LFE BL BR [SL SR]].");
            }
        }
    }
}
