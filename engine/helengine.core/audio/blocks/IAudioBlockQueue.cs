namespace helengine.audio.blocks {
    /// <summary>Transfers whole PCM frames from simulation ticks to an independent output reader.</summary>
    public interface IAudioBlockQueue : IAudioBlockSource {
        /// <summary>Total frames accepted by successful submissions, including any later discarded by Clear.</summary>
        long FramesSubmitted { get; }
        /// <summary>Frames actually copied to readers, excluding silence inserted during shortages.</summary>
        long FramesConsumed { get; }
        /// <summary>Frames of silence returned to readers when no submitted data remained.</summary>
        long UnderflowFrames { get; }
        /// <summary>Whole frames still available for the next reader.</summary>
        int BufferedFrames { get; }
        /// <summary>Copies a complete block at a scalar sample offset or rejects it without accepting partial data.</summary>
        void Submit(float[] interleaved, int offset, int frameCount);
        /// <summary>Discards unconsumed frames on a timeline change while retaining cumulative counts.</summary>
        void Clear();
    }
}
