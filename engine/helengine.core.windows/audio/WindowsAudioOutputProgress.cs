using helengine.audio.blocks;

namespace helengine {
    /// <summary>Separates source requests, completed output reads and the observed WASAPI clock for one output session.</summary>
    public sealed class WindowsAudioOutputProgress : IAudioBlockOutputProgress {
        /// <summary>Gets the producer's original sample rate.</summary>
        public int SourceSampleRate { get; init; }
        /// <summary>Gets the negotiated rate of output frames and device position.</summary>
        public int OutputSampleRate { get; init; }
        /// <summary>Gets source frames requested, including counted queue shortages and converter lookahead.</summary>
        public long SourceFramesRequested { get; init; }
        /// <summary>Gets frames returned by completed output reads, including silence; these are not yet necessarily presented.</summary>
        public long OutputFramesRead { get; init; }
        /// <summary>Gets the first actual output acquisition size; NAudio fills its complete initialized buffer in this read.</summary>
        public int InitialAcquisitionFrames { get; init; }
        /// <summary>Gets the most recent completed output acquisition size.</summary>
        public int LastAcquisitionFrames { get; init; }
        /// <summary>Gets the duration of the observed first acquisition, not analog or end-to-end hardware latency.</summary>
        public double InitialAcquisitionSeconds => OutputSampleRate > 0 ? InitialAcquisitionFrames / (double)OutputSampleRate : 0d;
        /// <summary>Gets NAudio's adjusted device-clock position in output frames, never bytes or hundred-nanosecond units.</summary>
        public long DeviceClockPositionFrames { get; init; }
        /// <summary>Gets whether NAudio extrapolates its playing device position using the high resolution host clock.</summary>
        public bool DeviceClockUsesQpcExtrapolation { get; init; }
        /// <summary>Gets whether device position was sampled from an active stream for this snapshot.</summary>
        public bool DeviceClockAvailable { get; init; }
        /// <summary>Gets whether the stream still owns an output device when this snapshot was captured.</summary>
        public bool OutputActive { get; init; }
        /// <summary>Accounts for the first full WASAPI acquisition after the last source read.</summary>
        public long GetDrainTarget() {
            if (!DeviceClockAvailable || InitialAcquisitionFrames <= 0 || OutputFramesRead < InitialAcquisitionFrames) {
                throw new InvalidDataException("No observed WASAPI acquisition.");
            }
            return checked(OutputFramesRead + InitialAcquisitionFrames);
        }

        /// <summary>Requires both completed output reads and the adjusted playback position to reach the fixed target.</summary>
        public bool HasPresented(long target) {
            return DeviceClockAvailable && OutputFramesRead >= target && DeviceClockPositionFrames >= target;
        }

        /// <summary>Converts WasapiOut.GetPosition bytes using output block alignment, without applying sample-rate or 100ns conversion.</summary>
        public static long BytesToFrames(long bytes, int blockAlign) {
            if (bytes < 0) { throw new ArgumentOutOfRangeException(nameof(bytes)); }
            if (blockAlign <= 0) { throw new ArgumentOutOfRangeException(nameof(blockAlign)); }
            return bytes / blockAlign;
        }
    }
}
