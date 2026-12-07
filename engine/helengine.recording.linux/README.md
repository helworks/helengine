# Linux window recording

Records one explicit X11/Xwayland client window as HEVC MP4 at constant 60 FPS, mirroring the
Windows recorder's contract (`WindowRecorder`, `WindowRecordingOptions`, `WindowRecordingResult`,
`WindowRecordingStopReason`) in the `helengine.recording.linux` namespace.

```csharp
using helengine.recording.linux;

using var stop = new CancellationTokenSource();
var result = await new WindowRecorder().RecordAsync(new WindowRecordingOptions {
    WindowId = 0x2000010, ProcessId = emulatorPid, DisplayName = ":97",
    OutputPath = "/videos/menu.mp4", Duration = TimeSpan.FromSeconds(30)
}, stop.Token);
```

Source: `helengine.capture.linux` `LinuxWindowCapture` (XComposite, synchronous CPU readback) for the
explicit window id, which must keep declaring `ProcessId` through `_NET_WM_PID`. `DisplayName` is
explicit; `XAUTHORITY` comes from the process environment. Nothing is enumerated or inferred.

Encoding: raw RGBA frames are piped to an owned `/usr/bin/ffmpeg` child (`-f rawvideo -pix_fmt rgba
-framerate 60/1 -i pipe:0`, explicit argument list, no shell) producing Main HEVC 8-bit 4:2:0,
BT.709 limited, `hvc1`, `+faststart`, CFR 60/1, GOP 120, no B-frames, no audio, VBR 40/60 Mbit/s.
`Automatic` (default) opens a real one-frame `hevc_nvenc` session at the output size first and falls
back to `libx265 -preset ultrafast` when the driver refuses (for example when other processes hold
all NVENC sessions), reporting `Encoder`, `AdapterName` (NVIDIA model from procfs) and
`EncoderFallbackReason`. `Hardware` requires NVENC; `Software` always uses libx265. Odd sizes get at
most one black column/row on the right/bottom, never scaling.

Pacing: one monotonic (Stopwatch) 60 FPS slot timeline starting after encoder setup; a duration D
yields exactly ceil(D*60) frames. Each slot captures once. A capture identical to the previous output
counts as `UnchangedFrames`; when the loop is already past the next slot's deadline the previous frame
is repeated without capturing (`LateFrames`); an unmapped (minimized) window repeats the last frame
(`UnavailableFrames`) and recording continues, as a minimized window does on Windows.
`RepeatedFrames` is their sum. `ResampledSourceDiscards` is always 0 (one capture per slot).
`CapturedFrames`, `AverageCaptureTime`, `MaxCaptureTime` and `MaxLag` report the real throughput.

Stops: cancellation = `StopRequested`; duration = `DurationReached`; window destroyed =
`WindowClosed` (all three are successes); resize/visual change = `Resized` and lag above 250 ms =
`EncoderTooSlow` (both still publish the accepted prefix, `Succeeded=false`); a changed
`_NET_WM_PID` = `CaptureFailed`; nothing captured within ten seconds = `NoFrames`. Encoder writes and
finalization have liveness deadlines (10 s per frame, 60 s plus 0.1 s per recorded second to
finalize) that kill and reap the child and fail explicitly; stderr retention is bounded to 16 KiB.

Publication: the output must not exist and its directory must exist. FFmpeg writes a hidden
`.<name>.<guid>.partial.mp4` in the same directory; after FFmpeg exits 0 and FFprobe counts exactly
the encoded HEVC packets, it is renamed without overwriting. Failed work files are deleted.

Measured on the GTX 1070 host with a private Xvfb: 1280x720 capture averages ~6-7 ms (about 160
captures/s back to back), so 60 distinct FPS is sustained with NVENC (480/480 frames, 1-2 late slots,
max lag ~45 ms). libx265 ultrafast encodes only ~80 FPS at 720p on that loaded 16-core host and stops
with `EncoderTooSlow` at 1280x720; it sustains 960x540 at 60 FPS.

Tests (Release, artifacts outside the checkout):

```sh
dotnet test engine/helengine.recording.linux.tests/helengine.recording.linux.tests.csproj -c Release --artifacts-path /tmp/helenui-recorder-linux/artifacts/engine
```

Without opt-in, unit tests and real-FFmpeg encoder tests run and the X11 tests are skipped. To run
the integration tests, start a private test-owned server (for example `Xvfb :97 -screen 0
1280x720x24 -nolisten tcp`) and set `DISPLAY=:97 HELENGINE_LINUX_CAPTURE_TESTS=1`
(`HELENGINE_TEST_SCRATCH_ROOT` chooses the scratch directory). They create their own animated,
frame-numbered windows, never capture anything else, and verify the files with ffprobe/ffmpeg.
