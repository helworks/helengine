using helengine.audio.blocks;

namespace helengine.core.windows.tests.audio {
    /// <summary>Supplies a distinct bounded constant per speaker to detect channel swaps and unintended remixing.</summary>
    sealed class MarkerBlockSource : IAudioBlockSource {
        /// <summary>Declares the source rate and exact speaker order without opening any device.</summary>
        public MarkerBlockSource(int channels, int mask, int sampleRate = 44100) {
            ChannelCount = channels;
            ChannelMask = mask;
            SampleRate = sampleRate;
        }
        /// <summary>Gets the unchanged producer frame rate.</summary>
        public int SampleRate { get; }
        /// <summary>Gets interleaved speaker values per frame.</summary>
        public int ChannelCount { get; }
        /// <summary>Gets the explicit source speaker mask.</summary>
        public int ChannelMask { get; }
        /// <summary>Gets source frames requested by the output adapter.</summary>
        public int Frames { get; private set; }
        /// <summary>Writes channel markers independently of frame index and records consumption.</summary>
        public void Render(float[] interleaved, int offset, int frameCount) {
            for (int frame = 0; frame < frameCount; frame++) {
                for (int channel = 0; channel < ChannelCount; channel++) {
                    interleaved[offset + frame * ChannelCount + channel] = (channel + 1) / 16f;
                }
            }
            Frames += frameCount;
        }
    }
}
