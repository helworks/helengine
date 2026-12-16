#include "IVideoBackend.hpp"
#include "VideoPlaybackTelemetry.hpp"
#include "VideoPlayer.hpp"
#include <cassert>
#include <cstdlib>

/// Supplies the mandatory host failure hook for this freestanding test executable.
namespace he_cpp_custom { [[noreturn]] void Fail(const char*) { std::abort(); } }

/// Verifies the generated interface against an ordinary native console backend.
class NativeVideoTestBackend final : public IVideoBackend {
public:
    VideoPlaybackState State = VideoPlaybackState::Closed;
    float Position = 0;
    float Volume = 1;
    bool Loop = false;
    int Updates = 0;
    VideoPlaybackTelemetry Measurements;
    VideoPlaybackState get_State() override { return State; }
    float get_CurrentTime() override { return Position; }
    float get_Duration() override { return 30; }
    HeCppString get_Error() override { return HeCppString(""); }
    VideoPlaybackTelemetry* get_Telemetry() override { return &Measurements; }
    void Open(HeCppString) override { State = VideoPlaybackState::Ready; Position = 0; }
    void Play() override { State = VideoPlaybackState::Playing; }
    void Pause() override { State = VideoPlaybackState::Paused; }
    void Resume() override { State = VideoPlaybackState::Playing; }
    void Stop() override { State = VideoPlaybackState::Stopped; Position = 0; }
    void Seek(float seconds) override { Position = seconds; }
    void SetLoop(bool loop) override { Loop = loop; }
    void SetVolume(float volume) override { Volume = volume; }
    void Update() override { ++Updates; }
};

/// Counts only shared Update completion dispatches.
static int Completed = 0;
/// Records a naturally completed stream through the generated native event bridge.
static void OnFinished() { ++Completed; }

/// Exercises native controls, telemetry borrowing, completion, and backend lifetime.
int main() {
    NativeVideoTestBackend backend;
    {
        VideoPlayer player(&backend);
        player.OnFinished += &OnFinished;
        player.Open(HeCppString("intro.hvid"));
        player.SetLoop(true);
        player.SetVolume(0.5f);
        player.Play();
        assert(player.get_IsPlaying());
        player.Seek(12.5f);
        player.Pause();
        assert(player.get_CurrentTime() == 12.5f && !player.get_IsPlaying());
        player.Resume();
        assert(player.get_IsPlaying() && backend.Loop && backend.Volume == 0.5f);
        assert(player.get_Telemetry() == &backend.Measurements);
        assert(player.get_Telemetry()->get_DroppedFrames() == -1);
        backend.Measurements.set_DroppedFrames(3);
        assert(player.get_Telemetry()->get_DroppedFrames() == 3);
        backend.State = VideoPlaybackState::Finished;
        player.Update();
        player.Update();
        assert(Completed == 1 && backend.Updates == 2);
        player.Play();
        backend.State = VideoPlaybackState::Finished;
        player.Update();
        assert(Completed == 2);
        player.Stop();
        player.Update();
        assert(Completed == 2 && player.get_CurrentTime() == 0);
    }
    backend.Play();
    assert(backend.get_State() == VideoPlaybackState::Playing);
    return 0;
}
