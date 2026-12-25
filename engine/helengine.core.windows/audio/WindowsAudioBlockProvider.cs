using NAudio.Wave;
using helengine.audio.blocks;

namespace helengine {
    /// <summary>Adapts the engine's frame-based float mixer to NAudio's byte-based pull contract without remixing.</summary>
    public sealed class WindowsAudioBlockProvider : IWaveProvider, ISampleProvider {
        /// <summary>Source advanced exclusively by this provider's reads.</summary>
        readonly IAudioBlockSource Source;
        /// <summary>Reusable bounded render buffer; large device reads are split into whole frames.</summary>
        readonly float[] Samples;
        /// <summary>Source frames successfully requested, including silence supplied by a queue on underflow.</summary>
        long RequestedSourceFrames;
        /// <summary>Checks the format before the source can be consumed.</summary>
        public WindowsAudioBlockProvider(IAudioBlockSource source) {
            WaveFormat = WindowsAudioBlockFormat.Create(source);
            Source = source;
            Samples = new float[1024 * source.ChannelCount];
        }
        /// <summary>Gets the precise float format and speaker mask passed to WASAPI.</summary>
        public WaveFormat WaveFormat { get; }
        /// <summary>Gets completed source-frame requests in the producer's original clock.</summary>
        public long SourceFramesRequested => Interlocked.Read(ref RequestedSourceFrames);
        /// <summary>Supplies the same source frames as floats for NAudio's established frequency converter.</summary>
        public int Read(float[] buffer, int offset, int count) {
            ArgumentNullException.ThrowIfNull(buffer);
            if (offset < 0 || count < 0 || offset > buffer.Length - count || count % Source.ChannelCount != 0) { throw new ArgumentOutOfRangeException(nameof(count)); }
            Source.Render(buffer, offset, count / Source.ChannelCount);
            Interlocked.Add(ref RequestedSourceFrames, count / Source.ChannelCount);
            return count;
        }
        /// <summary>Renders whole frames, preserving interleaving, offsets and little endian IEEE float samples.</summary>
        public int Read(byte[] buffer, int offset, int count) {
            ArgumentNullException.ThrowIfNull(buffer);
            if (offset < 0 || count < 0 || offset > buffer.Length - count || count % WaveFormat.BlockAlign != 0) {
                throw new ArgumentOutOfRangeException(nameof(count), "Reads must fit the buffer and contain whole sample frames.");
            }
            int written = 0;
            while (written < count) {
                int samples = Math.Min(Samples.Length, (count - written) / sizeof(float));
                Source.Render(Samples, 0, samples / Source.ChannelCount);
                Interlocked.Add(ref RequestedSourceFrames, samples / Source.ChannelCount);
                Buffer.BlockCopy(Samples, 0, buffer, offset + written, samples * sizeof(float));
                written += samples * sizeof(float);
            }
            return written;
        }
    }
}
