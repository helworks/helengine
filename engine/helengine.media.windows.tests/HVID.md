# HVID reference tests

The HVID tests read `test.hvid` from `HELENGINE_HVID_FIXTURE_DIRECTORY`. If the variable is absent, they read `hvid-fixtures` beside the test assembly. No machine-specific source path is embedded in the tests.

The fixture contract is 150 frames, 256?192, 15 fps, 22050 Hz mono, ten seconds, with non-silent sound and a non-black picture. Generate it with the repository's `tools/helvideo/helvideo.py encode` command using its default size and rate. A portable synthetic source can be generated with:

```powershell
# Set these paths for the local checkout and a visible workspace-owned build directory.
$engineRoot = (Resolve-Path .).Path
$fixtureRoot = Join-Path $engineRoot 'builds/hvid/windows'
New-Item -ItemType Directory -Force $fixtureRoot | Out-Null
ffmpeg -v error -y -f lavfi -i 'testsrc2=size=320x180:rate=15:duration=10' -f lavfi -i 'sine=frequency=440:sample_rate=22050:duration=10' -c:v ffv1 -c:a pcm_s16le (Join-Path $fixtureRoot 'source.mkv')
python (Join-Path $engineRoot 'tools/helvideo/helvideo.py') encode (Join-Path $fixtureRoot 'source.mkv') (Join-Path $fixtureRoot 'test.hvid')
$env:HELENGINE_HVID_FIXTURE_DIRECTORY = $fixtureRoot
# Use the checkout's normal build-output settings when running dotnet test.
dotnet test (Join-Path $engineRoot 'engine/helengine.media.windows.tests/helengine.media.windows.tests.csproj') --filter 'FullyQualifiedName~HvidMediaSourceTests|FullyQualifiedName~WindowsHvidVideoBackendTests'
```

FFmpeg must be available on PATH and support `mdec`, `psxstr`, `vag`, and `adpcm_psx`. Encoding additionally requires psxavenc, as described by the tool's own options. An existing valid fixture can be supplied instead of regenerating it.

The tests use Direct3D WARP textures and a deterministic `IAudioOutput` test sink. They do not create a visible window or open an audio device. Native FFmpeg ADPCM decoding provides an independent PCM reference in memory; no WAV sidecar is required. The PCM comparison allows 64 signed-16-bit units for the native decoder's different predictor rounding, while seek repeatability and stereo duplication are checked exactly.

Corruption fixtures and `hvid-windows-benchmark.json` are overwritten under `HELENGINE_HVID_TEST_OUTPUT_DIRECTORY`, falling back to the fixture directory for ordinary local test runs. Agent runs must supply their exclusive MCP storage lease for this scratch output and route intermediate build artifacts there too. Durable reports can be copied to their final evidence location after validation. The benchmark includes actual MDEC decoding, texture upload/readback and SPU sample conversion; it does not measure display presentation or PS1 hardware performance.
