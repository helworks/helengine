namespace helengine {
    /// <summary>Backend-owned live video measurements. A value of -1 means the platform cannot measure that metric; other signed A/V drift values are valid.</summary>
    public sealed class VideoPlaybackTelemetry {
        /// <summary>Zero-based displayed frame number; -1 when unavailable.</summary>
        public int CurrentFrame { get; set; } = -1;
        /// <summary>Measured video presentation rate in frames per second; -1 when unavailable.</summary>
        public float VideoFramesPerSecond { get; set; } = -1;
        /// <summary>Time spent decoding the latest frame in milliseconds; -1 when unavailable.</summary>
        public float DecodeMilliseconds { get; set; } = -1;
        /// <summary>Time spent transferring the latest frame in milliseconds; -1 when unavailable.</summary>
        public float DmaMilliseconds { get; set; } = -1;
        /// <summary>Buffered compressed input bytes currently occupied; -1 when unavailable.</summary>
        public int ReadBufferUsed { get; set; } = -1;
        /// <summary>Total compressed input buffer capacity in bytes; -1 when unavailable.</summary>
        public int ReadBufferCapacity { get; set; } = -1;
        /// <summary>Buffered audio bytes currently occupied; -1 when unavailable.</summary>
        public int AudioBufferUsed { get; set; } = -1;
        /// <summary>Total audio buffer capacity in bytes; -1 when unavailable.</summary>
        public int AudioBufferCapacity { get; set; } = -1;
        /// <summary>RAM bytes owned by the video backend; -1 when unavailable.</summary>
        public int RamBytes { get; set; } = -1;
        /// <summary>VRAM bytes owned by video presentation; -1 when unavailable.</summary>
        public int VramBytes { get; set; } = -1;
        /// <summary>Measured compressed input throughput in bytes per second; -1 when unavailable.</summary>
        public float ReadBytesPerSecond { get; set; } = -1;
        /// <summary>Video frames skipped since the most recent Open; -1 when unavailable.</summary>
        public int DroppedFrames { get; set; } = -1;
        /// <summary>Audio starvation events since the most recent Open; -1 when unavailable.</summary>
        public int AudioUnderruns { get; set; } = -1;
        /// <summary>Signed video presentation time minus audio clock time in milliseconds; -1 when unavailable.</summary>
        public float AvDriftMilliseconds { get; set; } = -1;
    }
}
