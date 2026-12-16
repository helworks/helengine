using helengine;

namespace helengine.core.tests.video {
    /// <summary>Deterministic stream backend that exposes forwarded controls and explicit natural completion.</summary>
    public sealed class VideoTestBackend : IVideoBackend {
        /// <summary>Gets or sets the simulated stream lifecycle.</summary>
        public VideoPlaybackState State { get; set; }
        /// <summary>Gets or sets the simulated audio clock.</summary>
        public float CurrentTime { get; set; }
        /// <summary>Gets a fixed test stream duration.</summary>
        public float Duration => 30;
        /// <summary>Gets or sets an explicit backend failure.</summary>
        public string Error { get; set; } = "";
        /// <summary>Gets stable backend-owned telemetry.</summary>
        public VideoPlaybackTelemetry Telemetry { get; } = new();
        /// <summary>Gets the last opened content path.</summary>
        public string Path { get; set; }
        /// <summary>Gets the requested looping mode.</summary>
        public bool Loop { get; set; }
        /// <summary>Gets the most recently applied volume.</summary>
        public float Volume { get; set; } = 1;
        /// <summary>Gets how often the shared update polled the backend.</summary>
        public int UpdateCount { get; set; }
        /// <summary>Opens a new deterministic stream at its beginning.</summary>
        public void Open(string path) { Path = path; CurrentTime = 0; State = VideoPlaybackState.Ready; }
        /// <summary>Starts the stream and rewinds natural completion.</summary>
        public void Play() { if (State == VideoPlaybackState.Finished) { CurrentTime = 0; } State = VideoPlaybackState.Playing; }
        /// <summary>Pauses the current stream.</summary>
        public void Pause() { State = VideoPlaybackState.Paused; }
        /// <summary>Resumes the current stream.</summary>
        public void Resume() { State = VideoPlaybackState.Playing; }
        /// <summary>Stops and rewinds without natural completion.</summary>
        public void Stop() { State = VideoPlaybackState.Stopped; CurrentTime = 0; }
        /// <summary>Clamps seek positions to the stream duration.</summary>
        public void Seek(float seconds) { CurrentTime = Math.Min(seconds, Duration); }
        /// <summary>Records looping selection.</summary>
        public void SetLoop(bool loop) { Loop = loop; }
        /// <summary>Records the validated volume.</summary>
        public void SetVolume(float volume) { Volume = volume; }
        /// <summary>Records deterministic update polling.</summary>
        public void Update() { UpdateCount++; }
    }
}
