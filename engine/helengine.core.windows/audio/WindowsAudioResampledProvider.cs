using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using helengine.audio.blocks;

namespace helengine {
    /// <summary>Uses NAudio's existing WDL frequency converter while preserving all interleaved channels and their explicit mask.</summary>
    public sealed class WindowsAudioResampledProvider : IWaveProvider {
        /// <summary>Established converter, owned by this output adapter and retaining source clock units.</summary>
        readonly WdlResamplingSampleProvider Resampler;
        /// <summary>Reusable float output storage for whole-frame device reads.</summary>
        readonly float[] Samples;
        /// <summary>Tracks requests made by WDL before conversion, retaining the producer clock.</summary>
        readonly WindowsAudioBlockProvider SourceProvider;
        /// <summary>Builds a frequency-only conversion after explicit caller opt-in; no device is opened.</summary>
        public WindowsAudioResampledProvider(IAudioBlockSource source, int outputSampleRate) {
            WaveFormat = WindowsAudioBlockFormat.Create(source, outputSampleRate);
            SourceSampleRate = source.SampleRate;
            SourceProvider = new WindowsAudioBlockProvider(source);
            Resampler = new WdlResamplingSampleProvider(SourceProvider, outputSampleRate);
            Samples = new float[1024 * source.ChannelCount];
        }
        /// <summary>Gets the unchanged frame rate of source assets and the producer queue.</summary>
        public int SourceSampleRate { get; }
        /// <summary>Gets original source frames requested by WDL, including lookahead and queue-underflow silence.</summary>
        public long SourceFramesRequested => SourceProvider.SourceFramesRequested;
        /// <summary>Gets the negotiated device rate with the original channel mask.</summary>
        public WaveFormat WaveFormat { get; }
        /// <summary>Converts only frequency; all channel values remain in their original slots.</summary>
        public int Read(byte[] buffer, int offset, int count) {
            ArgumentNullException.ThrowIfNull(buffer);
            if (offset < 0 || count < 0 || offset > buffer.Length - count || count % WaveFormat.BlockAlign != 0) { throw new ArgumentOutOfRangeException(nameof(count)); }
            int written = 0;
            while (written < count) {
                int requested = Math.Min(Samples.Length, (count - written) / sizeof(float));
                int read = Resampler.Read(Samples, 0, requested);
                if (read != requested) { throw new InvalidOperationException("Block source ended unexpectedly during frequency conversion."); }
                Buffer.BlockCopy(Samples, 0, buffer, offset + written, read * sizeof(float));
                written += read * sizeof(float);
            }
            return written;
        }
    }
}
