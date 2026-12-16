# Helengine Video v1

The file is a stream of independent, time-stamped pictures with adjacent audio. All offsets are measured in bytes from the start of the file. Integers are unsigned and little-endian. Signatures and four-character codec identifiers are literal ASCII. A reader rejects unsupported versions, flags, codec combinations and platform limits before allocating storage. A playable file includes both tracks. Encode silence if the source has no audio.

## Header

The fixed part is 96 bytes. Zero-fill through the first alignment boundary A. The PS1 profile uses A = 2048. Other profiles may define a different power of two at least 96, subject to reader support. The N64 profile uses A = 128. Each reader checks its own platform profile.

| Offset | Encoding | Meaning |
|---:|---|---|
| 0 | char[4] | HVID |
| 4 | u16 | Version 1 |
| 6 | u16 | Fixed header size 96 |
| 8 | u32 | A, the alignment and offset of the first packet |
| 12, 14 | u16 each | Coded width and height |
| 16, 20 | u32 each | Canvas display aspect numerator and denominator |
| 24, 28 | u32 each | Frames per second numerator N and denominator D |
| 32, 36 | char[4] each | Video and audio codecs, BSV2 and SPUA for PS1 |
| 40 | u32 | Sample rate R in Hz and timeline ticks per second |
| 44, 46 | u16 each | Channels and encoded audio bits per sample |
| 48 | u32 | Frame count F |
| 52 | u32 | Duration in ticks, ceil(F × R × D / N) |
| 56 | u32 | Largest complete packet including padding |
| 60 | u32 | Index entry count, ceil(F / 15) |
| 64, 72 | u64 each | Aligned index start and exact file length |
| 80 | u32 | CRC of the full index |
| 84, 88 | u32 each | Flags and reserved word, both zero |
| 92 | u32 | CRC of bytes 0 through 91 |

Every CRC is CRC-32/ISO-HDLC, identical to zlib.crc32, with check value 0xcbf43926 for ASCII 123456789. CRCs detect damage and do not authenticate a publisher.

## Packet

Each of F packets starts at a multiple of A and contains one frame. No holes occur between packets. Timestamps are absolute, with zero-based frame number i. Use wide arithmetic before division to prevent accumulation of rounding errors at fractional rates.

| Offset | Encoding | Meaning |
|---:|---|---|
| 0 | char[4] | FRM1 |
| 4 | u32 | i |
| 8 | u32 | PTS(i) = floor(i × R × D / N) |
| 12 | u32 | First audio sample S(i) as defined by the codec profile |
| 16, 20 | u32 each | Audio and video payload lengths, a and v |
| 24 | u32 | A × ceil((32 + a + v) / A) |
| 28 | u32 | CRC of the first 28 header bytes followed by audio and video, excluding CRC and padding |
| 32 | a bytes | Encoded audio samples |
| 32 + a | v bytes | One independently decodable picture |
| 32 + a + v | variable | Zero padding up to the declared packet size |

The profile specifies S(F) and the audio length for every packet. Trim decoded audio to duration. The end of the last packet is the index start. The index contains one 16-byte record for every frame numbered 0, 15, 30 and so on. Each record contains frame number u32, PTS u32 and packet offset u64. No footer or trailing bytes are allowed. On seek, validate index CRC and entry bounds, then scan from the preceding entry to the requested picture. No earlier pictures need decoding. The PS1 starts sound at the selected packet's first ADPCM block, up to 27 samples before the picture.

## Nintendo 64 playback profile

The N64 uses the same v1 header, FRM1 packet grammar, CRCs and seek table. The alignment is 128 bytes. Packets including padding can occupy at most 16 KiB. File length fits a signed 32-bit DragonFS offset. Unused cartridge slot capacity lies outside the HVID length.

* MPG1 stores MPEG-1 video at 256 × 144, 16:9, 24/1 fps. Each packet starts a new sequence with exactly one I picture. The encoder disables B pictures and uses a GOP length of one.
* S16B stores mono signed 16-bit PCM at 22050 Hz in big-endian sample order. Container integers remain little-endian. S(i) = PTS(i) and S(F) = duration. Each audio payload holds 2 × (S(i+1) − S(i)) bytes, with sample boundaries calculated from the absolute frame number.
* The Helengine N64 backend checks the immutable ROM stream before starting the audio clock. Two independent read cursors present the packet payloads to the libdragon MPEG-1 decoder and mixer, each using a 16 KiB buffer. The mixer receives a synthesized WAV64 header. Only the HVID is stored in the cartridge slot.

## PS1 playback profile

For SPUA use S(i) = 28 × floor(PTS(i) / 28) and S(F) = 28 × ceil(duration / 28). The audio length is exactly 16 × (S(i+1) − S(i)) / 28.

* BSV2 uses a PS1 BS v2 header of four u16 values. These give the DMA word count rounded to 32 words, 0x3800, quantizer 1 through 63 and version 2. Run-level count includes DMA padding, computed from six complete blocks per 16×16 macroblock. Macroblocks advance vertically first. The MSB-first codes occupy little-endian 16-bit words. Keep the 10-bit 0x1ff terminal marker and round to a halfword. Exclude fixed SBS slot padding. Use standard PS1 quantization and IDCT tables. A host verifier walks each coefficient and end marker before publication.
* SPUA is mono 22050 Hz, four bits per sample. Each block has 16 bytes and represents 28 samples. Predictor 0 starts every packet. Only filters 0 through 4, shifts 0 through 12 and zero flags are accepted. The PS1 supplies circular playback flags while uploading to SPU RAM. No loop address from the file reaches hardware.
* Coded dimensions are multiples of 16 up to 320×240. Store the canvas display aspect. Scale and letterbox the source before compression. The initial NTSC output is 320×240, 15-bit color. Smaller pictures are centered at native size. Playback at 10 to 30 FPS, D at most 100000, up to 1000000 pictures, requires a file fitting a 32-bit disc range. A packet must fit in min(10, floor(150 × D / N)) sectors. Leave room for drive restarts and seeks. A file at the exact theoretical limit has no margin.
* Decoder reservation is independent of movie duration. The PS1 allocates a ring of 64 data sectors and five compressed packets, a run-level workspace bounded by both the packet bit count and block geometry and one RGB555 frame. The GPU copies the reserved picture into alternating display buffers. Voice 23 uses 32 KiB of SPU RAM at 0x70000 and owns the SPU interrupt while open. Sample progression is observed every eight ADPCM blocks or sooner at end-of-stream. Video catch-up skips old pictures while retaining their audio. Loop and seek incur a refill and are not gapless.
* Playback controls, volume and automatic looping belong to the caller. A natural end fires OnFinished once. Stop releases playback resources and rewinds. Continue pumping the player while the CD drive is completing PAUSE. A scene can reopen another file while release is pending.
* Future profiles must assign new codec identifiers and document payload, timing, alignment and limits. A change incompatible with the packet or index grammar requires another container version. Texture playback is outside v1's initial fullscreen implementation.

## Integration and trade-offs

The PS1 data disc provides 150 × 2048 = 307200 payload bytes/s at 2×. Mono SPU consumes 12600 bytes/s before container padding. XA would provide the CD controller's hardware audio route but requires interleaving Mode 2 Form 2 sectors and authoring their subheaders. SPUA keeps the existing data image, a common packet verifier and the same file on Windows. It costs a voice, DMA transfers and interrupt service. The regular PSYQo read operation pauses after every request. A dedicated device action keeps ReadN active until the ring fills, a seek occurs or the stream stops.

Use the engine's VideoPlayer and supply a platform video backend at Core initialization. The scene calls Open, SetLoop, SetVolume and Play, pauses or seeks in seconds, and calls Stop before returning to the menu. The host invokes Update through Core. The backend and its telemetry are borrowed. On Windows HvidMediaSource implements IMediaSource for reference reads in MediaTime and PCM sample coordinates. The PS1 path avoids converting MDEC output to a CPU media surface.

The encoder and verifier commands are documented in C:\dev\helworks\helengine\tools\helvideo\README.md. PS1 staging is described in C:\dev\helworks\helengine-ps1\docs\HvidAssets.md. For an example project see C:\dev\helprojs\demodisc\docs\video-playback.md.

## Sources and licensing

* [PSX-SPX MDEC](https://psx-spx.consoledev.net/macroblockdecodermdec/), [SPU](https://psx-spx.consoledev.net/soundprocessingunitspu/) and [CD controller](https://psx-spx.consoledev.net/cdromdrive/) describe the hardware contracts.
* [Nugget](https://github.com/pcsx-redux/nugget/tree/12c22eed2175d11991cb6508682fcde8b632f745) supplies the MIT decoder and PSYQo drivers. The encoder preserves the bsdec notice with its derived VLC table.
* [PSn00bSDK STR player](https://github.com/Lameguy64/PSn00bSDK/blob/master/examples/mdec/strvideo/main.c) and the GPL PSoXide player were consulted for scheduling, bounded buffering and end-of-stream handling. Their player source is not incorporated.
* [psxavenc](https://github.com/WonderfulToolchain/psxavenc) is an external SBS encoder. [mkpsxiso](https://github.com/Lameguy64/mkpsxiso) supports more complex disc layouts. Existing Helengine packaging suffices for the 2048-byte data profile. FFmpeg and FFprobe are external programs. Check the licenses of shipped binary builds separately.
