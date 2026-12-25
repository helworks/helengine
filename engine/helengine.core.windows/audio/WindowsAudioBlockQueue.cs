using helengine.audio.blocks;

namespace helengine {
    /// <summary>Preserves the Windows queue API for callers that now share the Core PCM transport.</summary>
    public sealed class WindowsAudioBlockQueue : AudioBlockQueue {
        /// <summary>Creates a bounded queue in source frames without allocating or opening any audio device.</summary>
        public WindowsAudioBlockQueue(int sampleRate, int channelCount, int channelMask, int capacityFrames)
            : base(sampleRate, channelCount, channelMask, capacityFrames) {
        }
    }
}
