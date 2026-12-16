"""HVID v1 binary layout, strict integrity checking and muxing primitives."""

from contextlib import nullcontext
import os
import struct
import zlib
from bs_v2 import compact_frame

ALIGNMENT = 2048
HEADER_SIZE = 96
SAMPLE_RATE = 22050
HEADER = struct.Struct("<4sHHIHHIIII4s4sIHHIIIIQQIIII")
PACKET = struct.Struct("<4sIIIIIII")
INDEX = struct.Struct("<IIQ")
HEADER_KEYS = ("magic", "version", "header_size", "alignment", "width", "height", "dar_num", "dar_den", "fps_num", "fps_den", "video_codec", "audio_codec", "sample_rate", "channels", "bit_depth", "frame_count", "duration_samples", "max_packet_bytes", "index_count", "index_offset", "file_size", "index_crc32", "flags", "reserved", "header_crc32")


def align(value, alignment=ALIGNMENT):
    """Round a byte or sample count upward to its required alignment."""
    return (value + alignment - 1) // alignment * alignment


def pts(frame, header):
    """Express the frame's rational presentation time in audio samples."""
    return frame * header["sample_rate"] * header["fps_den"] // header["fps_num"]


def first_audio_sample(frame, header):
    """Align frame audio boundaries downward to whole 28-sample ADPCM blocks."""
    return pts(frame, header) // 28 * 28


def read_header(stream, profile=None):
    """Read and validate the fixed header before trusting offsets or allocation sizes."""
    stream.seek(0)
    raw = stream.read(HEADER_SIZE)
    if len(raw) != HEADER_SIZE:
        raise ValueError("Truncated HVID header")
    header = dict(zip(HEADER_KEYS, HEADER.unpack(raw)))
    if header["magic"] != b"HVID" or header["version"] != 1 or header["header_size"] != HEADER_SIZE:
        raise ValueError("Unsupported HVID signature, version or header size")
    if zlib.crc32(raw[:92]) != header["header_crc32"]:
        raise ValueError("Header CRC32 mismatch")
    alignment = ALIGNMENT if profile is None else profile.ALIGNMENT
    if header["alignment"] != alignment or header["flags"] or header["reserved"]:
        raise ValueError("Unsupported alignment, flags or reserved fields")
    if profile is not None:
        profile.validate_header(header)
    else:
        if header["video_codec"] != b"BSV2" or header["audio_codec"] != b"SPUA":
            raise ValueError("Unsupported codec")
        if (header["sample_rate"], header["channels"], header["bit_depth"]) != (SAMPLE_RATE, 1, 4):
            raise ValueError("Unsupported SPU audio configuration")
        if not (0 < header["width"] <= 320 and 0 < header["height"] <= 240) or header["width"] % 16 or header["height"] % 16:
            raise ValueError("Invalid MDEC dimensions")
    if not all(header[key] > 0 for key in ("fps_num", "fps_den", "dar_num", "dar_den", "frame_count", "duration_samples")):
        raise ValueError("Invalid timing, dimensions or empty stream")
    n, d, frames = header["fps_num"], header["fps_den"], header["frame_count"]
    if d > 100000 or not 10*d <= n <= 30*d or frames > 1000000:
        raise ValueError("Frame rate or count exceeds the HVID profile")
    if header["duration_samples"] != (frames * header["sample_rate"] * d + n - 1) // n:
        raise ValueError("Duration differs from rational frame timing")
    if profile is None and header["max_packet_bytes"] > ALIGNMENT * min(10, 150 * d // n):
        raise ValueError("Packet exceeds the PS1 CD bandwidth budget")
    if header["index_count"] != (header["frame_count"] + 14) // 15:
        raise ValueError("Invalid index entry count")
    if header["index_offset"] % alignment or header["index_offset"] < alignment:
        raise ValueError("Invalid index offset")
    if header["file_size"] != header["index_offset"] + INDEX.size * header["index_count"]:
        raise ValueError("Invalid file size or trailing data")
    if header["max_packet_bytes"] % alignment or header["max_packet_bytes"] < alignment:
        raise ValueError("Invalid maximum packet size")
    if stream.seek(0, os.SEEK_END) != header["file_size"]:
        raise ValueError("Actual file size differs from header")
    stream.seek(HEADER_SIZE)
    if any(stream.read(alignment - HEADER_SIZE)):
        raise ValueError("Header padding must be zero")
    return header


def iter_packets(stream, header, include_payload=True, profile=None):
    """Yield checked packets in frame order, never reading beyond their container range."""
    from spu import decode_spu_packet
    stream.seek(header["alignment"])
    for frame in range(header["frame_count"]):
        offset = stream.tell()
        if offset + PACKET.size > header["index_offset"]:
            raise ValueError("Packet header overlaps index")
        raw = stream.read(PACKET.size)
        if len(raw) != PACKET.size:
            raise ValueError("Truncated frame header")
        magic, number, timestamp, first, audio_size, video_size, total, checksum = PACKET.unpack(raw)
        if profile is None:
            expected_first = first_audio_sample(frame, header)
            end = first_audio_sample(frame + 1, header) if frame + 1 < header["frame_count"] else align(header["duration_samples"], 28)
            expected_audio = (end - expected_first) // 28 * 16
        else:
            expected_first, expected_audio = profile.audio_span(frame, header)
        if magic != b"FRM1" or number != frame or timestamp != pts(frame, header) or first != expected_first:
            raise ValueError(f"Frame {frame}: invalid signature, sequence or timestamp")
        if audio_size != expected_audio or not audio_size or video_size < 8:
            raise ValueError(f"Frame {frame}: invalid audio or video size")
        if total != align(PACKET.size + audio_size + video_size, header["alignment"]) or total > header["max_packet_bytes"] or offset + total > header["index_offset"]:
            raise ValueError(f"Frame {frame}: invalid packet size")
        audio = stream.read(audio_size)
        video = stream.read(video_size)
        if zlib.crc32(raw[:28] + audio + video) != checksum:
            raise ValueError(f"Frame {frame}: CRC32 mismatch")
        if any(stream.read(total - PACKET.size - audio_size - video_size)):
            raise ValueError(f"Frame {frame}: padding must be zero")
        if profile is not None:
            profile.validate_packet(header, video, audio)
        else:
            if struct.unpack_from("<H", video, 2)[0] != 0x3800 or struct.unpack_from("<H", video, 6)[0] != 2 or not (1 <= struct.unpack_from("<H", video, 4)[0] <= 63):
                raise ValueError(f"Frame {frame}: invalid BS v2 header")
            if len(compact_frame(video, header["width"], header["height"])) != len(video):
                raise ValueError(f"Frame {frame}: video includes non-bitstream padding")
            decode_spu_packet(audio)
        packet = dict(frame_number=frame, pts=timestamp, first_audio_sample=first, audio_bytes=audio_size, video_bytes=video_size, total_packet_bytes=total, offset=offset)
        if include_payload:
            packet.update(audio=audio, video=video)
        yield packet
    if stream.tell() != header["index_offset"]:
        raise ValueError("Unexpected gap before index")


def verify(path, profile=None):
    """Validate every CRC, packet boundary, audio block and index entry; return measured statistics."""
    with (nullcontext(path) if hasattr(path, "read") else open(path, "rb")) as stream:
        header = read_header(stream, profile)
        alignment = header["alignment"]
        entries = []
        maximum = audio_total = video_total = packet_total = 0
        for packet in iter_packets(stream, header, False, profile):
            maximum = max(maximum, packet["total_packet_bytes"])
            audio_total += packet["audio_bytes"]
            video_total += packet["video_bytes"]
            packet_total += packet["total_packet_bytes"]
            if packet["frame_number"] % 15 == 0:
                entries.append((packet["frame_number"], packet["pts"], packet["offset"]))
        if maximum != header["max_packet_bytes"]:
            raise ValueError("Maximum packet size does not match observed maximum")
        raw_index = stream.read(header["index_count"] * INDEX.size)
        if zlib.crc32(raw_index) != header["index_crc32"]:
            raise ValueError("Index CRC32 mismatch")
        if list(INDEX.iter_unpack(raw_index)) != entries:
            raise ValueError("Index does not match frame offsets and presentation times")
    duration = header["duration_samples"] / header["sample_rate"]
    summary = {key: value.decode("ascii") if isinstance(value, bytes) else value for key, value in header.items()}
    summary.update(duration_seconds=duration, audio_payload_bytes=audio_total, video_payload_bytes=video_total, padding_and_headers_bytes=header["file_size"] - audio_total - video_total, max_sectors_per_frame=maximum // alignment, average_sectors_per_second=header["file_size"] / alignment / duration, packet_sectors_per_second=packet_total / alignment / duration, whole_file_bytes_per_second=header["file_size"] / duration, valid=True)
    return summary


def pack_header(header):
    """Serialize a HVID header with its CRC computed from the first 92 bytes."""
    values = dict(header)
    values["header_crc32"] = 0
    raw = HEADER.pack(*(values[key] for key in HEADER_KEYS))
    return raw[:92] + struct.pack("<I", zlib.crc32(raw[:92]))


def write_packet(destination, header, entries, frame, first, audio, video):
    """Write one coded frame and its adjacent samples using the v1 packet grammar."""
    total = align(PACKET.size + len(audio) + len(video), header["alignment"])
    offset = destination.tell()
    timestamp = pts(frame, header)
    if frame % 15 == 0:
        entries.append(INDEX.pack(frame, timestamp, offset))
    raw = PACKET.pack(b"FRM1", frame, timestamp, first, len(audio), len(video), total, 0)
    destination.write(raw[:28] + struct.pack("<I", zlib.crc32(raw[:28] + audio + video)))
    destination.write(audio)
    destination.write(video)
    destination.write(bytes(total - PACKET.size - len(audio) - len(video)))
    header["max_packet_bytes"] = max(header["max_packet_bytes"], total)
    return total


def finalize(destination, header, entries):
    """Commit the seek table and patch the header after writing the final packet."""
    header["index_offset"] = destination.tell()
    index = b"".join(entries)
    header["index_crc32"] = zlib.crc32(index)
    destination.write(index)
    header["file_size"] = destination.tell()
    destination.seek(0)
    destination.write(pack_header(header))
