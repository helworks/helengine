"""Reference decode of HVID's real PS1 MDEC/SPU payloads through FFmpeg."""

import array
import os
from pathlib import Path
import struct
import subprocess
import sys
import wave

from hvid_format import iter_packets, read_header, verify
from spu import decode_spu_packet
from working_files import reserved_files


def write_str_frame(stream, video, width, height, frame):
    """Wrap one complete BS v2 packet in raw sectors understood by FFmpeg psxstr."""
    chunks = (len(video) + 2015) // 2016
    for chunk in range(chunks):
        sector = bytearray(2352)
        sector[1:11] = b"\xff" * 10
        sector[15] = 2
        sector[18] = sector[22] = 2
        struct.pack_into("<IHHIIHH", sector, 24, 0x80010160, chunk, chunks, frame, len(video), width, height)
        payload = video[chunk * 2016:(chunk + 1) * 2016]
        sector[56:56 + len(payload)] = payload
        stream.write(sector)


def decode(source, output):
    """Verify all bytes, decode actual PS1 payloads and render a portable MP4 or lossless MKV."""
    source = Path(source).resolve()
    output = Path(output).resolve()
    if source == output:
        raise ValueError("Reference output must differ from the HVID input")
    if output.suffix.lower() not in (".mp4", ".mkv"):
        raise ValueError("Reference output must use .mp4 or .mkv")
    verify(source)
    output.parent.mkdir(parents=True, exist_ok=True)
    str_path = output.with_suffix(".decode.str")
    wav_path = output.with_suffix(".decode.wav")
    if source in (str_path, wav_path) or output in (str_path, wav_path):
        raise ValueError("Reference output conflicts with decode intermediates")
    with reserved_files((str_path, wav_path)):
        with source.open("rb") as container:
            header = read_header(container)
            with str_path.open("wb") as video, wave.open(str(wav_path), "wb") as audio:
                audio.setnchannels(1)
                audio.setsampwidth(2)
                audio.setframerate(header["sample_rate"])
                for packet in iter_packets(container, header):
                    write_str_frame(video, packet["video"], header["width"], header["height"], packet["frame_number"])
                    samples = decode_spu_packet(packet["audio"])
                    remaining = header["duration_samples"] - packet["first_audio_sample"]
                    pcm = array.array("h", samples[:remaining])
                    if sys.byteorder != "little":
                        pcm.byteswap()
                    audio.writeframesraw(pcm.tobytes())
        fps = f"{header['fps_num']}/{header['fps_den']}"
        aspect = f"{header['dar_num']}/{header['dar_den']}"
        command = [os.environ.get("FFMPEG", "ffmpeg"), "-hide_banner", "-loglevel", "error", "-xerror", "-y", "-r", fps, "-f", "psxstr", "-i", str(str_path), "-i", str(wav_path), "-map", "0:v:0", "-map", "1:a:0", "-frames:v", str(header["frame_count"]), "-aspect", aspect]
        if output.suffix.lower() == ".mp4":
            command += ["-c:v", "libx264", "-crf", "16", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "96k", "-movflags", "+faststart"]
        else:
            command += ["-c:v", "ffv1", "-c:a", "pcm_s16le"]
        command.append(str(output))
        result = subprocess.run(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, timeout=300, check=False)
        if result.returncode:
            raise RuntimeError("FFmpeg reference decode failed: " + result.stderr[:65536].decode("utf-8", "replace"))
        return dict(output=str(output), frame_count=header["frame_count"], duration_samples=header["duration_samples"], width=header["width"], height=header["height"])
