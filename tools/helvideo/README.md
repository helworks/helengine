# Helvideo / HVID v1

HVID v1 is a container. The selected platform specifies the audio and video payloads. Encoding uses Python 3.10+, FFmpeg and FFprobe. PlayStation also requires psxavenc 0.3.1. The Python modules use only the standard library.

| Profile | Video | Audio | Alignment |
| --- | --- | --- | --- |
| ps1 (default) | BS v2 MDEC | SPU ADPCM, 22050 Hz mono | 2048 bytes |
| n64 | MPEG-1 I pictures, 256 × 144 at 24 fps | Signed PCM16 big-endian, 22050 Hz mono | 128 bytes |

## Nintendo 64

Keep the `helengine-n64` checkout beside `helengine`. The backend owns the encoder and media limits. The common writer produces the packets and index. Use the same profile for encoding and verification. N64 output files must be new.

```powershell
python -B helvideo.py encode input.mp4 intro.HVD --platform n64
python -B helvideo.py verify intro.HVD --platform n64
python -B helvideo.py benchmark intro.HVD --platform n64
```

Both profiles accept `--audio-mix` with an FFmpeg filter graph ending in a single output named `[m]`. Without a mix they use the first audio stream or encode silence for a silent source. The desktop `decode` command currently supports the PlayStation profile.

## PlayStation

```powershell
python -B C:\dev\helworks\helengine\tools\helvideo\helvideo.py encode C:\dev\helworks\builds\helengine-ps1\windows\test.mp4 C:\dev\helworks\builds\helengine-ps1\windows\test.hvid --platform ps1 --size 256x192 --fps 15 --quality 100 --max-sectors 6 --psxavenc C:\dev\helworks\builds\helengine-ps1\windows\psxavenc\bin\psxavenc.exe
python -B C:\dev\helworks\helengine\tools\helvideo\helvideo.py inspect C:\dev\helworks\builds\helengine-ps1\windows\test.hvid
python -B C:\dev\helworks\helengine\tools\helvideo\helvideo.py verify C:\dev\helworks\builds\helengine-ps1\windows\test.hvid
python -B C:\dev\helworks\helengine\tools\helvideo\helvideo.py benchmark C:\dev\helworks\builds\helengine-ps1\windows\test.hvid --iterations 3
python -B C:\dev\helworks\helengine\tools\helvideo\helvideo.py decode C:\dev\helworks\builds\helengine-ps1\windows\test.hvid C:\dev\helworks\builds\helengine-ps1\windows\preview.mp4
python -B -m unittest discover -s C:\dev\helworks\helengine\tools\helvideo -p test_*.py
```

`--quality 1..100` selects the percentage of the available video byte budget; psxavenc chooses the smallest quantization scale that fits. The minimum usable value depends on dimensions and content. Too-small budgets fail explicitly. `--fps` accepts integers and fractions such as `30000/1001`. The default size is 256x192, frame rate 15 and quality 75. The PS1 profile matches the player: width 16..320 and height 16..240 in 16-pixel multiples, frame rate 10..30, a reduced frame-rate denominator at most 100000, and 1..1000000 normalized frames. Invalid values are rejected explicitly.

Source display aspect ratio (including non-square source pixels) is preserved with centered black letterboxing inside the requested canvas. Canvas DAR is stored in the header. Limited-range source pixels and padding are explicitly expanded to full range before MDEC encoding, so black bars render black. FFmpeg downmixes/resamples audio to mono 22050 Hz; missing audio becomes silence. Every packet starts with predictor zero so seeking needs no previous packet. Audio duration follows the normalized video duration and the final ADPCM block is zero-padded.

`--max-sectors` includes the 32-byte packet header, ADPCM, BS and all sector padding. The ceiling is 10 sectors at 15 fps, 6 at 24 fps and 5 at 30 fps. Omit the option to use the calculated ceiling; an explicit zero is invalid. Verification reports actual whole-file bandwidth including the padded header and seek index; encoding refuses output above 150 sectors/second. Leave headroom: six sectors at 15 fps or four at 30 fps are useful initial settings. Maximum packet size alone does not guarantee real hardware decoder performance.

SBS processing accounts for psxavenc 0.3.1 behavior explicitly. The intermediate keeps the requested frame count but uses a 15 fps timebase because SBS does not expose `-r`. HVID timestamps and audio retain the requested rate. The SBS allocation uses an odd guard byte to prevent the upstream `flush_bits` boundary write past an even-sized allocation. Encoded BS payloads remain even-sized; the guard must be zero. A VLC parser walks every expected block and its terminal marker before removing SBS padding, then computes the MDEC DMA word count from the actual run-level stream. This also removes the upstream extra end-marker RL count. No heuristic zero trimming is used.

`inspect` and `verify` both perform complete integrity checking: header, packet and index CRC32; lengths; zero padding; sequential frame/sample timing; exact seek offsets; complete BS v2 blocks and terminal marker; ADPCM predictors and flags. `benchmark` measures this full verification workload, not console playback. The reference `decode` command renders `.mp4` as H.264/AAC or `.mkv` as FFV1/PCM through FFmpeg; it consumes the same compressed payloads used by the engine.

Intermediate encode and decode files use the destination basename and are removed after success or failure. Every working name is reserved with exclusive creation: a preexisting file causes a clear error and remains untouched. Cleanup only removes files reserved by the current invocation; it never removes a conflicting file. A verified `.hvid.pending` file atomically replaces the destination only after all checks pass. Put destinations in the visible platform build folder and do not run concurrent operations targeting the same output name.

The BS VLC table is derived from MIT-licensed PCSX-Redux bsdec. See `LICENSE-bsdec.txt`. psxavenc is an external dependency from https://github.com/WonderfulToolchain/psxavenc (zlib license).

Input validation also passed for AVI (MPEG-4 video/PCM), MOV (ProRes/PCM), and WebM (VP9/Opus), each generated from the original test MP4: all produced 150 frames/10 seconds and passed full HVID verification. Input support follows the installed FFmpeg decoders. The installed FFmpeg reports Bink video and Bink DCT/RDFT audio decoders, but no Bink encoder; no installed RAD Video encoder was found in PATH, uninstall registrations or the checked Program Files/tool directories. A real Bink round-trip could not be exercised without a locally generated Bink input, and no third-party media was used.
