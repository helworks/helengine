namespace helengine.audio.blocks {
    /// <summary>Supplies interleaved float PCM frames at the exact declared rate and speaker layout.</summary>
    public interface IAudioBlockSource {
        /// <summary>Frames per second; output must not silently resample.</summary>
        int SampleRate { get; }
        /// <summary>Number of output speakers per interleaved frame.</summary>
        int ChannelCount { get; }
        /// <summary>Windows-compatible speaker mask: stereo 3, 5.1 63, 7.1 1599.</summary>
        int ChannelMask { get; }
        /// <summary>Overwrites frameCount frames starting at a scalar sample offset; output is clamped to [-1,1].</summary>
        void Render(float[] interleaved, int offset, int frameCount);
    }
}
