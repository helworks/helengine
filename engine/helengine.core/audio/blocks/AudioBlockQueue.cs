namespace helengine.audio.blocks {
    /// <summary>Transports tick-rendered blocks to a device thread without advancing the mixer a second time.</summary>
    public class AudioBlockQueue : IAudioBlockQueue {
        /// <summary>Protects the producer/consumer ring and its counters.</summary>
        readonly object Sync = new object();
        /// <summary>Fixed-size interleaved ring allocated once at initialization.</summary>
        readonly float[] Ring;
        /// <summary>Read position within the interleaved ring.</summary>
        int ReadPosition;
        /// <summary>Write position within the interleaved ring.</summary>
        int WritePosition;
        /// <summary>Number of interleaved samples currently waiting for consumption.</summary>
        int QueuedSamples;
        /// <summary>Frames accepted from the tick producer.</summary>
        long Submitted;
        /// <summary>Frames copied from the producer to the device adapter, excluding silence.</summary>
        long Consumed;
        /// <summary>Frames filled with silence because the producer did not supply enough audio.</summary>
        long Missing;
        /// <summary>Validates layout and allocates a bounded queue; no output device is accessed.</summary>
        public AudioBlockQueue(int sampleRate, int channelCount, int channelMask, int capacityFrames) {
            SampleRate = sampleRate;
            ChannelCount = channelCount;
            ChannelMask = channelMask;
            AudioBlockFormat.Validate(this);
            if (capacityFrames <= 0) {
                throw new ArgumentOutOfRangeException(nameof(capacityFrames));
            }
            Ring = new float[checked(capacityFrames * channelCount)];
        }
        /// <summary>Gets the producer's unmodified sample rate.</summary>
        public int SampleRate { get; }
        /// <summary>Gets the number of interleaved speaker channels per frame.</summary>
        public int ChannelCount { get; }
        /// <summary>Gets the explicit speaker order mask.</summary>
        public int ChannelMask { get; }
        /// <summary>Gets frames accepted from the producer.</summary>
        public long FramesSubmitted { get { lock (Sync) { return Submitted; } } }
        /// <summary>Gets frames consumed by the adapter; this does not prove physical presentation.</summary>
        public long FramesConsumed { get { lock (Sync) { return Consumed; } } }
        /// <summary>Gets silence frames generated on underflow.</summary>
        public long UnderflowFrames { get { lock (Sync) { return Missing; } } }
        /// <summary>Gets the queued frames available for the next device read.</summary>
        public int BufferedFrames { get { lock (Sync) { return QueuedSamples / ChannelCount; } } }
        /// <summary>Copies one producer block; overflow is explicit and leaves queue contents unchanged.</summary>
        public void Submit(float[] interleaved, int offset, int frameCount) {
            int count = ValidateRange(interleaved, offset, frameCount);
            lock (Sync) {
                if (count > Ring.Length - QueuedSamples) {
                    throw new InvalidOperationException("Audio block transport overflow: producer advanced faster than output consumption.");
                }
                for (int index = 0; index < count; index++) {
                    Ring[WritePosition] = interleaved[offset + index];
                    WritePosition = (WritePosition + 1) % Ring.Length;
                }
                QueuedSamples += count;
                Submitted += frameCount;
            }
        }
        /// <summary>Consumes queued frames and fills shortages with counted silence; it never calls the producer mixer.</summary>
        public void Render(float[] interleaved, int offset, int frameCount) {
            int count = ValidateRange(interleaved, offset, frameCount);
            lock (Sync) {
                int available = Math.Min(count, QueuedSamples);
                for (int index = 0; index < available; index++) {
                    interleaved[offset + index] = Ring[ReadPosition];
                    ReadPosition = (ReadPosition + 1) % Ring.Length;
                }
                Array.Clear(interleaved, offset + available, count - available);
                QueuedSamples -= available;
                Consumed += available / ChannelCount;
                Missing += (count - available) / ChannelCount;
            }
        }
        /// <summary>Discards pending blocks when the caller deliberately changes timeline or seeks.</summary>
        public void Clear() {
            lock (Sync) {
                ReadPosition = 0;
                WritePosition = 0;
                QueuedSamples = 0;
            }
        }
        /// <summary>Checks sample offset and frame count before changing queue state.</summary>
        int ValidateRange(float[] buffer, int offset, int frameCount) {
            ArgumentNullException.ThrowIfNull(buffer);
            if (offset < 0 || offset > buffer.Length) {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }
            if (frameCount < 0 || frameCount > (buffer.Length - offset) / ChannelCount) {
                throw new ArgumentOutOfRangeException(nameof(frameCount));
            }
            return frameCount * ChannelCount;
        }
    }
}
