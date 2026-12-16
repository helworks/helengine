#!/usr/bin/env python3
"""Encode, inspect, verify and benchmark HVID v1 video containers."""

import argparse
import array
from fractions import Fraction
import json
import math
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import time

import hvid_format as hvid
from spu import encode_spu_packet
from bs_v2 import compact_frame
from working_files import reserved_files


def run(command):
    """Run a media tool and surface its bounded diagnostic output on failure."""
    result = subprocess.run([str(item) for item in command], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if result.returncode:
        raise RuntimeError(f"{command[0]} failed ({result.returncode}):\n{result.stderr.decode(errors='replace')[-6000:]}")
    return result.stdout


def executable(value, name):
    """Resolve an explicitly selected media dependency or its PATH installation."""
    resolved = shutil.which(value or name)
    if not resolved:
        raise ValueError(f"{name} was not found; supply --{name} with its absolute executable path")
    return resolved


def sector_limit(fps):
    """Allow 2x CD-ROM throughput with rational-rate support and a 10-sector packet ceiling."""
    return min(10, int(Fraction(150, 1) / fps))


def n64_profile():
    """Load the console-owned profile only when this backend is requested."""
    directory = Path(__file__).resolve().parents[3] / "helengine-n64/tools/harness"
    sys.path.insert(0, str(directory))
    try:
        import n64_movie
        return n64_movie
    except ImportError as error:
        raise ValueError("The helengine-n64 HVID profile is unavailable") from error
    finally:
        sys.path.pop(0)


def encode(args):
    """Normalize video with letterboxing, encode BS v2 and mux independently seekable audio packets."""
    source, output = Path(args.input).resolve(), Path(args.output).resolve()
    if source == output or not source.is_file():
        raise ValueError("Input must exist and differ from output")
    if getattr(args, "platform", "ps1") == "n64":
        if args.max_sectors is not None or args.psxavenc or args.quality is not None:
            raise ValueError("PS1 sector, encoder and quality options cannot configure N64")
        return n64_profile().encode_file(source, output, args.size or "256x144", args.fps or "24",
                                         args.audio_mix, executable(args.ffmpeg, "ffmpeg"),
                                         executable(args.ffprobe, "ffprobe"))
    if args.size is None:
        args.size = "256x192"
    if args.fps is None:
        args.fps = "15"
    if args.quality is None:
        args.quality = 75
    try:
        fps = Fraction(args.fps)
    except (ValueError, ZeroDivisionError) as error:
        raise ValueError("Frame rate must be an integer or nonzero-denominator fraction") from error
    if not Fraction(10) <= fps <= Fraction(30) or fps.denominator > 100000:
        raise ValueError("PS1 frame rate must be 10..30 with reduced denominator at most 100000")
    try:
        width, height = (int(value) for value in args.size.lower().split("x"))
    except ValueError as error:
        raise ValueError("Size must be WIDTHxHEIGHT") from error
    if width % 16 or height % 16 or not (16 <= width <= 320 and 16 <= height <= 240):
        raise ValueError("PS1 size must use 16-pixel multiples within 320x240")
    if not 1 <= args.quality <= 100:
        raise ValueError("Quality must be in 1..100 (video budget percentage)")
    limit = sector_limit(fps) if args.max_sectors is None else args.max_sectors
    if limit < 1 or limit > sector_limit(fps):
        raise ValueError(f"Sector ceiling must be 1..{sector_limit(fps)} at this frame rate")
    ffmpeg = executable(args.ffmpeg, "ffmpeg")
    ffprobe = executable(args.ffprobe, "ffprobe")
    psxavenc = executable(args.psxavenc, "psxavenc")
    probe = json.loads(run([ffprobe, "-v", "error", "-show_streams", "-show_format", "-of", "json", source]))
    video_streams = [stream for stream in probe["streams"] if stream["codec_type"] == "video"]
    if not video_streams:
        raise ValueError("Input has no video stream")
    output.parent.mkdir(parents=True, exist_ok=True)
    normalized = output.with_suffix(".normalized.mkv")
    audio_path = output.with_suffix(".audio.s16le")
    bs_path = output.with_suffix(".sbs")
    pending = output.with_suffix(".hvid.pending")
    if any(path in (source, output) for path in (normalized, audio_path, bs_path, pending)):
        raise ValueError("Input or output path conflicts with encoder working files")
    # Physical display aspect is the stored canvas aspect; source DAR is preserved inside it.
    dar = Fraction(width, height)
    video = video_streams[0]
    source_dar_text = video.get("display_aspect_ratio", "0:1")
    try:
        source_dar = Fraction(source_dar_text.replace(":", "/"))
    except (ValueError, ZeroDivisionError):
        source_dar = Fraction(video["width"], video["height"])
    if source_dar <= 0:
        source_dar = Fraction(video["width"], video["height"])
    active_width = width if source_dar >= dar else max(2, int(height * source_dar) // 2 * 2)
    active_height = height if source_dar < dar else max(2, int(width / source_dar) // 2 * 2)
    filtergraph = f"fps={fps.numerator}/{fps.denominator},scale={active_width}:{active_height}:flags=lanczos:out_range=tv,setsar=1,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:color=black,scale=in_range=tv:out_range=pc,setparams=range=full,setpts=N/(15*TB)"
    started = time.perf_counter()
    print(f"Normalizing {width}x{height} at {fps} fps; active image {active_width}x{active_height}", file=sys.stderr)
    with reserved_files((normalized, audio_path, bs_path, pending)):
        run([ffmpeg, "-v", "error", "-y", "-i", source, "-map", "0:v:0", "-an", "-vf", filtergraph, "-r", "15", "-c:v", "ffv1", "-pix_fmt", "yuv420p", "-color_range", "pc", normalized])
        normalized_probe = json.loads(run([ffprobe, "-v", "error", "-count_frames", "-select_streams", "v:0", "-show_entries", "stream=nb_read_frames", "-of", "json", normalized]))
        frames = int(normalized_probe["streams"][0]["nb_read_frames"])
        if not 1 <= frames <= 1000000:
            raise ValueError("PS1 frame count must be 1..1000000")
        duration_samples = math.ceil(Fraction(frames * hvid.SAMPLE_RATE, 1) / fps)
        if duration_samples > 0xFFFFFFFF:
            raise ValueError("Duration exceeds HVID v1 sample counter")
        padded_samples = hvid.align(duration_samples, 28)
        if any(stream["codec_type"] == "audio" for stream in probe["streams"]):
            mix = getattr(args, "audio_mix", None)
            filters = f"aresample={hvid.SAMPLE_RATE},apad,atrim=end_sample={padded_samples}"
            selection = (["-filter_complex", mix + ";[m]" + filters + "[hvid_audio]", "-map", "[hvid_audio]"]
                         if mix else ["-map", "0:a:0", "-af", filters])
            run([ffmpeg, "-v", "error", "-y", "-i", source, *selection, "-vn", "-ac", "1", "-ar", hvid.SAMPLE_RATE, "-f", "s16le", audio_path])
        else:
            run([ffmpeg, "-v", "error", "-y", "-f", "lavfi", "-i", f"anullsrc=r={hvid.SAMPLE_RATE}:cl=mono", "-af", f"atrim=end_sample={padded_samples}", "-f", "s16le", audio_path])
        # Reserve the worst whole-block audio span, including final rounding, before video allocation.
        max_audio_samples = hvid.align(math.ceil(Fraction(hvid.SAMPLE_RATE, 1) / fps) + 27, 28)
        video_budget = (limit * hvid.ALIGNMENT - hvid.PACKET.size - max_audio_samples // 28 * 16) // 4 * 4
        video_size = max(256, int(video_budget * args.quality / 100) // 4 * 4)
        minimum_video = 8 + ((width // 16 * (height // 16) * 6 * 12 + 10 + 15) // 16) * 2
        if video_size < minimum_video:
            raise ValueError("Quality budget cannot hold even DC-only blocks; increase quality or reduce dimensions")
        if video_size > video_budget:
            raise ValueError("Sector limit leaves insufficient room for audio and BS v2")
        print(f"Encoding BS v2: {video_size} bytes/frame, packet ceiling {limit} sectors", file=sys.stderr)
        # Odd allocation prevents the upstream flush_bits one-byte overrun at an even buffer end.
        # Bitstream words and the actual published BS payload remain even-sized.
        run([psxavenc, "-q", "-t", "sbs", "-v", "v2", "-s", f"{width}x{height}", "-I", "-a", video_size + 1, normalized, bs_path])
        if bs_path.stat().st_size != frames * (video_size + 1):
            raise ValueError(f"BS frame count differs: expected {frames * (video_size + 1)} bytes, received {bs_path.stat().st_size}")
        header = dict(magic=b"HVID", version=1, header_size=96, alignment=2048, width=width, height=height, dar_num=dar.numerator, dar_den=dar.denominator, fps_num=fps.numerator, fps_den=fps.denominator, video_codec=b"BSV2", audio_codec=b"SPUA", sample_rate=hvid.SAMPLE_RATE, channels=1, bit_depth=4, frame_count=frames, duration_samples=duration_samples, max_packet_bytes=0, index_count=(frames + 14) // 15, index_offset=0, file_size=0, index_crc32=0, flags=0, reserved=0, header_crc32=0)
        entries = []
        with pending.open("w+b") as destination, audio_path.open("rb") as pcm, bs_path.open("rb") as bs:
            destination.write(bytes(hvid.ALIGNMENT))
            for frame in range(frames):
                first = hvid.first_audio_sample(frame, header)
                end = hvid.first_audio_sample(frame + 1, header) if frame + 1 < frames else padded_samples
                raw_pcm = pcm.read((end - first) * 2)
                if len(raw_pcm) != (end - first) * 2:
                    raise ValueError("Audio normalization produced insufficient samples")
                samples = array.array("h", raw_pcm)
                if sys.byteorder != "little":
                    samples.byteswap()
                audio = encode_spu_packet(samples)
                sbs_frame = bs.read(video_size + 1)
                if sbs_frame[-1]:
                    raise ValueError("SBS allocation guard contains unexpected encoded data")
                encoded_video = compact_frame(sbs_frame[:-1], width, height, normalize_count=True)
                if hvid.write_packet(destination, header, entries, frame, first, audio, encoded_video) > limit * hvid.ALIGNMENT:
                    raise ValueError("Packet exceeds configured CD sector ceiling")
            hvid.finalize(destination, header, entries)
        summary = hvid.verify(pending)
        # Include header, index and padding in the sustained 2x-CD throughput check.
        if summary["average_sectors_per_second"] > 150:
            raise ValueError("Whole-file throughput exceeds 150 sectors/second including index and header")
        pending.replace(output)
        summary.update(output=str(output), encoding_seconds=time.perf_counter() - started, source_dar=str(source_dar), active_image=f"{active_width}x{active_height}", quality=args.quality)
        return summary


def benchmark(args):
    """Measure full verification throughput rather than extrapolating from payload sizes."""
    if args.iterations < 1:
        raise ValueError("Iterations must be positive")
    started = time.perf_counter()
    for _ in range(args.iterations):
        summary = hvid.verify(args.input, n64_profile() if getattr(args, "platform", "ps1") == "n64" else None)
    elapsed = time.perf_counter() - started
    return dict(iterations=args.iterations, seconds=elapsed, verified_megabytes_per_second=summary["file_size"] * args.iterations / elapsed / 1_000_000, verified_frames_per_second=summary["frame_count"] * args.iterations / elapsed, stream=summary)


def main(argv=None):
    """Dispatch the standalone encoder CLI and return a conventional exit status."""
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    encoder = commands.add_parser("encode", help="Encode a platform-specific HVID file")
    encoder.add_argument("input")
    encoder.add_argument("output")
    encoder.add_argument("--platform", choices=("ps1", "n64"), default="ps1")
    encoder.add_argument("--size")
    encoder.add_argument("--fps")
    encoder.add_argument("--quality", type=int, help="1..100: percentage of available BS v2 byte budget")
    encoder.add_argument("--max-sectors", type=int, help="Packet ceiling including header, audio, video and padding")
    encoder.add_argument("--audio-mix", help="FFmpeg audio filter graph with a single [m] output")
    encoder.add_argument("--ffmpeg")
    encoder.add_argument("--ffprobe")
    encoder.add_argument("--psxavenc")
    for name in ("inspect", "verify"):
        child = commands.add_parser(name, help="Validate container and print measured metadata")
        child.add_argument("input")
        child.add_argument("--platform", choices=("ps1", "n64"), default="ps1")
    bench = commands.add_parser("benchmark", help="Measure verified frame and byte throughput")
    bench.add_argument("input")
    bench.add_argument("--platform", choices=("ps1", "n64"), default="ps1")
    bench.add_argument("--iterations", type=int, default=3)
    decoder = commands.add_parser("decode", help="Decode to MP4 or lossless Matroska")
    decoder.add_argument("input")
    decoder.add_argument("output")
    args = parser.parse_args(argv)
    try:
        if args.command == "encode":
            result = encode(args)
        elif args.command == "benchmark":
            result = benchmark(args)
        elif args.command == "decode":
            from decode import decode
            result = decode(args.input, args.output)
        else:
            result = hvid.verify(args.input, n64_profile() if args.platform == "n64" else None)
        print(json.dumps(result, indent=2, ensure_ascii=False))
        return 0
    except (OSError, ValueError, RuntimeError, subprocess.CalledProcessError) as error:
        print(f"helvideo: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
