using NAudio.Wave;

namespace helengine {
    /// <summary>Records completed output acquisitions around the existing provider without decoding, mixing or steady-state allocation.</summary>
    public sealed class WindowsAudioMeteredProvider : IWaveProvider {
        /// <summary>Serializes snapshots with the completion of a whole device read.</summary>
        readonly object Sync = new object();
        /// <summary>Existing direct or WDL frequency-converting provider.</summary>
        readonly IWaveProvider Source;
        /// <summary>Reads the source-frame counter owned by the existing provider.</summary>
        readonly Func<long> SourceCounter;
        /// <summary>Original producer clock, independent of the output rate.</summary>
        readonly int SourceRate;
        /// <summary>Total output frames returned successfully to the device adapter.</summary>
        long CompletedFrames;
        /// <summary>Frame count of the first successful device acquisition.</summary>
        int FirstFrames;
        /// <summary>Frame count of the last successful device acquisition.</summary>
        int LastFrames;
        /// <summary>Builds telemetry around an existing PCM provider and a source-counter accessor.</summary>
        public WindowsAudioMeteredProvider(IWaveProvider source, int sourceSampleRate, Func<long> sourceCounter) {
            Source = source ?? throw new ArgumentNullException(nameof(source));
            SourceCounter = sourceCounter ?? throw new ArgumentNullException(nameof(sourceCounter));
            if (sourceSampleRate <= 0) { throw new ArgumentOutOfRangeException(nameof(sourceSampleRate)); }
            SourceRate = sourceSampleRate;
        }
        /// <summary>Gets the exact negotiated provider format.</summary>
        public WaveFormat WaveFormat => Source.WaveFormat;
        /// <summary>Counts only successfully returned whole output frames, after frequency conversion.</summary>
        public int Read(byte[] buffer, int offset, int count) {
            lock (Sync) {
                int read = Source.Read(buffer, offset, count);
                if (read % WaveFormat.BlockAlign != 0) { throw new InvalidOperationException("An audio provider returned an incomplete output frame."); }
                int frames = read / WaveFormat.BlockAlign;
                if (CompletedFrames == 0 && frames != 0) { FirstFrames = frames; }
                LastFrames = frames;
                CompletedFrames += frames;
                return read;
            }
        }
        /// <summary>Captures completed-read counters; a caller-supplied clock observation stays explicitly separate.</summary>
        public WindowsAudioOutputProgress Capture(long deviceClockPositionFrames, bool deviceClockAvailable, bool outputActive) {
            lock (Sync) {
                return new WindowsAudioOutputProgress {
                    SourceSampleRate = SourceRate, OutputSampleRate = WaveFormat.SampleRate,
                    SourceFramesRequested = SourceCounter(), OutputFramesRead = CompletedFrames,
                    InitialAcquisitionFrames = FirstFrames, LastAcquisitionFrames = LastFrames,
                    DeviceClockPositionFrames = deviceClockPositionFrames, DeviceClockAvailable = deviceClockAvailable,
                    DeviceClockUsesQpcExtrapolation = deviceClockAvailable && System.Diagnostics.Stopwatch.IsHighResolution,
                    OutputActive = outputActive
                };
            }
        }
    }
}
