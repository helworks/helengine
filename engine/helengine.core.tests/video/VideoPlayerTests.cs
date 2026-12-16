using helengine;

namespace helengine.core.tests.video {
    /// <summary>Verifies portable controls, native-style telemetry borrowing, and engine-thread completion semantics.</summary>
    public sealed class VideoPlayerTests {
        /// <summary>Controls preserve pause position, seek units, looping, volume and backend-owned measurements.</summary>
        [Fact]
        public void ControlsForwardAndExposeLiveBackendState() {
            VideoTestBackend backend = new();
            VideoPlayer player = new(backend);
            player.Open("movies/demo.hvid");
            player.SetLoop(true);
            player.SetVolume(0.5f);
            player.Play();
            Assert.True(player.IsPlaying);
            player.Seek(12.5f);
            player.Pause();
            Assert.False(player.IsPlaying);
            Assert.Equal(12.5f, player.CurrentTime);
            player.Resume();
            Assert.True(player.IsPlaying);
            Assert.Equal(30, player.Duration);
            Assert.Equal("movies/demo.hvid", backend.Path);
            Assert.True(backend.Loop);
            Assert.Equal(0.5f, backend.Volume);
            Assert.Same(backend.Telemetry, player.Telemetry);
            Assert.Equal(-1, player.Telemetry.DroppedFrames);
            backend.Telemetry.DroppedFrames = 7;
            Assert.Equal(7, player.Telemetry.DroppedFrames);
            player.Seek(90);
            Assert.Equal(30, player.CurrentTime);
            player.Stop();
            Assert.Equal(0, player.CurrentTime);
        }
        /// <summary>Natural completion is dispatched only from Update and once per completed playback.</summary>
        [Fact]
        public void CompletionIsPolledOnceAndRearmedByPlay() {
            VideoTestBackend backend = new();
            VideoPlayer player = new(backend);
            int completed = 0;
            player.OnFinished += () => completed++;
            player.Open("movie.hvid");
            player.Play();
            backend.State = VideoPlaybackState.Finished;
            Assert.Equal(0, completed);
            player.Update(); player.Update();
            Assert.Equal(1, completed);
            player.Play();
            backend.State = VideoPlaybackState.Finished;
            player.Update();
            Assert.Equal(2, completed);
            Assert.Equal(3, backend.UpdateCount);
        }
        /// <summary>A completion handler may restart immediately without losing the following completion.</summary>
        [Fact]
        public void CompletionHandlerCanRestartPlayback() {
            VideoTestBackend backend = new();
            VideoPlayer player = new(backend);
            int completed = 0;
            player.OnFinished += () => { completed++; player.Play(); };
            backend.State = VideoPlaybackState.Finished;
            player.Update();
            Assert.True(player.IsPlaying);
            backend.State = VideoPlaybackState.Finished;
            player.Update();
            Assert.Equal(2, completed);
        }
        /// <summary>Explicit stops and backend faults never masquerade as a natural completion.</summary>
        [Fact]
        public void StopAndFailureDoNotReportCompletion() {
            VideoTestBackend backend = new();
            VideoPlayer player = new(backend);
            int completed = 0;
            player.OnFinished += () => completed++;
            player.Play(); player.Stop(); player.Update();
            backend.State = VideoPlaybackState.Faulted;
            backend.Error = "bad packet CRC";
            player.Update();
            Assert.Equal(0, completed);
            Assert.Equal("bad packet CRC", player.Error);
            Assert.Equal(VideoPlaybackState.Faulted, player.State);
        }
        /// <summary>Invalid paths and nonfinite or out-of-range control values fail before reaching native code.</summary>
        [Fact]
        public void InvalidInputsFailExplicitly() {
            Assert.Throws<ArgumentNullException>(() => new VideoPlayer(null));
            VideoTestBackend backend = new();
            VideoPlayer player = new(backend);
            Assert.Throws<ArgumentException>(() => player.Open(" "));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.Seek(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.Seek(float.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.Seek(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.SetVolume(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.SetVolume(float.NegativeInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.SetVolume(-0.01f));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.SetVolume(1.01f));
            Assert.Null(backend.Path);
            Assert.Equal(0, backend.CurrentTime);
            Assert.Equal(1, backend.Volume);
        }
        /// <summary>Installing a host backend exposes one shared player and rejects missing dependencies.</summary>
        [Fact]
        public void CoreInstallsTheSharedPlayer() {
            using Core core = new(new CoreInitializationOptions {
                ContentStreamSource = new HostFileSystemContentStreamSource(AppContext.BaseDirectory)
            });
            Assert.Null(core.VideoPlayer);
            Assert.Throws<ArgumentNullException>(() => core.SetVideoBackend(null));
            VideoTestBackend backend = new();
            core.SetVideoBackend(backend);
            core.VideoPlayer.Open("intro.hvid");
            Assert.Equal("intro.hvid", backend.Path);
            core.VideoPlayer.Play();
            VideoTestBackend replacement = new();
            core.SetVideoBackend(replacement);
            Assert.Equal(VideoPlaybackState.Stopped, backend.State);
            core.VideoPlayer.Play();
            core.Dispose();
            Assert.Equal(VideoPlaybackState.Stopped, replacement.State);
            Assert.Null(core.VideoPlayer);
            Assert.Equal(VideoPlaybackState.Stopped, backend.State);
        }
    }
}
