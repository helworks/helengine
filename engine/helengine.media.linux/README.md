# Linux video decoding and RGBA HEVC encoding


`LinuxMediaSourceResolver` implements `IMediaSourceResolver` for hash-pinned local
video references. It verifies source bytes and dimensions, rejects relative-path
escapes and symlinks, retains the verified file descriptor, and returns independent
`LinuxVideoMediaSource` cursors implementing `IMediaSource`. Concrete `Open` and
`ReadVideoFrame` overloads accept cancellation tokens without changing the shared
media interfaces. Audio reads throw `NotSupportedException` explicitly.

Supply trusted absolute paths for installed FFmpeg and FFprobe (defaults:
`/usr/bin/ffmpeg` and `/usr/bin/ffprobe`). The decoder never downloads codecs,
uses a shell, or writes decoded pixels to disk. `FfmpegVideoProbe.Probe` exposes
stored geometry, exact codec time base, source duration and counterclockwise
rotation for host validation. Source bytes must stay unchanged while opened.

For each requested source instant, FFprobe streams frame metadata from a nearby
keyframe until the next decoded PTS, retaining no whole-video frame index.
FFmpeg then selects the covering frame by its original integer PTS and returns
exactly one bounded packed RGBA surface. Presentation timestamps are normalized
to the primary stream origin using exact rational arithmetic. Neighboring PTS
establish VFR intervals; the final frame uses decoded frame/packet duration,
rejecting unavailable timing rather than inventing it from container duration.
Distinct decoded frames sharing a PTS resolve to the last covering occurrence,
matching the Windows cursor. Their pixels overwrite one reused bounded buffer.
Stored pixels remain unrotated; `MediaVideoFrame.RotationDegrees` preserves the
display transform. Frames own their pixels independently of source lifetime.

The managed pixel limit is 128 MiB per frame, metadata is capped at 64 KiB per
probe document and 4096 characters per row, and child stderr retains only a
16 KiB suffix. One source accepts one read at a time and has no queued frames.
Each child operation has a 30-second deadline. Cancellation, source disposal,
early metadata completion and failures terminate and reap only owned children.
Diagnostic draining has independent cancellation and closes its owned reader,
so an inherited stderr writer cannot bypass the operation deadline after the
direct parent exits. Cleanup bounds each child-reap and diagnostic-drain wait
to two seconds, including when the direct parent has already exited.
Per-sample process startup favors correctness over real-time throughput.

`FfmpegCompositionEncoder` implements the existing `ICompositionEncoder` CPU
readback boundary. The host supplies a trusted FFmpeg executable. Existing
constructors default to software `libx265`; the `(executable, encoderName)`
overload explicitly selects `libx265` or NVIDIA `hevc_nvenc`. There is no
automatic fallback. The backend never downloads binaries or installs packages.
`SelectedEncoder` remains empty until an actual initialization preflight with
the requested resolution and codec parameters succeeds. `IsHardwareAccelerated`
becomes true only after successful NVIDIA preflight; capture remains CPU RGBA.
NVIDIA mode uses GPU 0, preset p4, low-latency tuning, VBR, zero lookahead and
output delay, and four encoding surfaces. It requires an installed working
NVIDIA driver and fails explicitly when initialization is unavailable.

Resolve `mp4-hevc-silent.v1` and pass a document with matching even dimensions,
60/1 frame rate, positive duration, disabled audio, and no audio clips. Supply
exactly `ceil(duration * 60)` frames in order, starting at index zero, each with
timestamp `index/60`, duration `1/60`, no unapplied rotation, and exactly
`width * height * 4` packed RGBA bytes. Audio block submission always throws.
The encoder owns no input frame or surface and never disposes them.

Output is Main HEVC, 8-bit YUV420, limited-range SDR BT.709, `hvc1` MP4,
CFR60, target 40 Mbps, maximum 60 Mbps, 120 Mbps VBV buffer, closed GOP120,
and no B frames. The rate-control target is not a promise that short or simple
recordings consume 40 Mbps. Very small dimensions may be rejected by the
selected encoder's conformance rules; the actual preflight reports this failure.

Writes go directly to bounded OS stdin buffering with one producer allowed in
flight. A concurrent producer is rejected, and there is no managed frame queue.
Writes, preflight, finalization and complete-file verification have a 30-second
deadline per operation; hosts may configure a positive timeout up to five
minutes. Cancellation kills the owned process tree. Dispose after any failure
or cancellation to release handles. No unrelated process is discovered or killed.

The passed output path must not exist. The fixed sibling `output.partial` must
also not exist; the backend reserves it exclusively and never deletes a stale
partial that it did not create. After EOF and successful muxing, FFmpeg decodes
the entire partial with error escalation and checks the exact frame count. Only
then does an exclusive rename publish the final output. Publication refuses a
destination created by another writer during recording. Failed recordings are
deleted, never advertised as a usable prefix. The caller should invoke the
encoder directly when it requires this exclusive publication policy; the shared
`CompositionExporter` has its own separate publication behavior.

Tests require an installed FFmpeg and matching FFprobe, discovered from the
host's PATH or explicitly selected by `HELENGINE_TEST_FFMPEG` and
`HELENGINE_TEST_FFPROBE`. On Linux, run from the real checkout:

```sh
/home/helena/.dotnet/dotnet test /home/helena/dev/helworks/helengine/engine/helengine.media.linux.tests/helengine.media.linux.tests.csproj -c Release --artifacts-path /tmp/helengine/linux -m:1 /nodeReuse:false
```

The tests independently decode ordered gray frames, inspect stream/frame
metadata, reject malformed frames and audio, exercise destination races and
cancellation, and on native Linux run owned helper children to verify stalled
stdin, preflight timeouts, concurrent-write rejection and process reaping.
Set `HELENGINE_TEST_SCRATCH_ROOT` to place encoder fixtures and lifecycle helpers
under a host-selected fixed scratch directory. Without it, fixtures use their
existing platform scratch paths. Fixtures remove their scripts and outputs;
the build output directory is reused on every invocation.

Set `HELENGINE_TEST_NVENC=1` on a native Linux NVIDIA host to additionally run
`FfmpegCompositionEncoderTests.ExplicitNvidiaEncoderPublishesVerifiedMainHevc`.
This opt-in test initializes the real driver, verifies hardware identity and
independently checks decoded Main 8-bit, hvc1, BT.709, CFR60 and no-B-frame
output. Other hosts report a visible skip without requiring NVIDIA hardware.
