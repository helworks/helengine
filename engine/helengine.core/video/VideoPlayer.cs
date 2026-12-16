namespace helengine {
    /// <summary>Exposes shared video controls and dispatches natural completion on the engine update thread.</summary>
    public sealed class VideoPlayer {
        /// <summary>Borrows the platform backend for the lifetime of this player.</summary>
        readonly IVideoBackend Backend;
        /// <summary>Prevents duplicate completion events until playback is restarted or replaced.</summary>
        bool FinishedReported;

        /// <summary>Creates the shared controls over a required platform-owned backend.</summary>
        public VideoPlayer([NativeRetainsBorrow] IVideoBackend backend) {
            Backend = backend ?? throw new ArgumentNullException(nameof(backend));
        }

        /// <summary>Raised once when non-looping playback naturally finishes; explicit Stop and failures do not raise it.</summary>
        public event Action OnFinished;
        /// <summary>Gets the latest backend lifecycle state.</summary>
        public VideoPlaybackState State => Backend.State;
        /// <summary>Gets whether playback is currently advancing.</summary>
        public bool IsPlaying => Backend.State == VideoPlaybackState.Playing;
        /// <summary>Gets the audio-clock playback position in seconds.</summary>
        public float CurrentTime => Backend.CurrentTime;
        /// <summary>Gets the opened stream duration in seconds.</summary>
        public float Duration => Backend.Duration;
        /// <summary>Gets explicit platform failure details when State is Faulted.</summary>
        public string Error => Backend.Error;
        /// <summary>Gets backend-owned live metrics, with unavailable measurements represented by -1.</summary>
        [NativeBorrowedReturn]
        public VideoPlaybackTelemetry Telemetry => Backend.Telemetry;

        /// <summary>Replaces the opened stream with a required content path and resets completion reporting.</summary>
        public void Open(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                throw new ArgumentException("Video content path is required.", nameof(path));
            }
            Backend.Open(path);
            FinishedReported = false;
        }
        /// <summary>Starts or restarts the opened stream and arms its natural completion event.</summary>
        public void Play() {
            Backend.Play();
            FinishedReported = false;
        }
        /// <summary>Pauses playback at its current position.</summary>
        public void Pause() { Backend.Pause(); }
        /// <summary>Resumes playback from the paused position.</summary>
        public void Resume() { Backend.Resume(); }
        /// <summary>Stops and rewinds the stream without synthesizing a completion event.</summary>
        public void Stop() {
            Backend.Stop();
            FinishedReported = true;
        }
        /// <summary>Seeks to finite nonnegative seconds; the platform clamps to the opened stream duration.</summary>
        public void Seek(float seconds) {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0) {
                throw new ArgumentOutOfRangeException(nameof(seconds));
            }
            Backend.Seek(seconds);
            FinishedReported = false;
        }
        /// <summary>Controls automatic looping; loop boundaries do not raise OnFinished.</summary>
        public void SetLoop(bool loop) { Backend.SetLoop(loop); }
        /// <summary>Sets finite linear audio gain between zero and one.</summary>
        public void SetVolume(float volume) {
            if (float.IsNaN(volume) || float.IsInfinity(volume) || volume < 0 || volume > 1) {
                throw new ArgumentOutOfRangeException(nameof(volume));
            }
            Backend.SetVolume(volume);
        }
        /// <summary>Advances streaming and dispatches each natural end exactly once, before allowing event handlers to restart playback.</summary>
        public void Update() {
            Backend.Update();
            if (Backend.State == VideoPlaybackState.Finished && !FinishedReported) {
                FinishedReported = true;
                OnFinished?.Invoke();
            }
        }
    }
}
