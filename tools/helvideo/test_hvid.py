"""Contract and corruption tests for the HVID muxer and independent SPU packets."""

import io
import math
import struct
import unittest
from unittest.mock import patch
import zlib

import helvideo
import hvid_format as hvid
from spu import decode_spu_packet, encode_spu_packet


def fixture(frame_count=31, fps_num=24, fps_den=1):
    """Build an in-memory multi-index stream with fractional ADPCM boundaries."""
    header = dict(magic=b"HVID", version=1, header_size=96, alignment=2048, width=256, height=192, dar_num=4, dar_den=3, fps_num=fps_num, fps_den=fps_den, video_codec=b"BSV2", audio_codec=b"SPUA", sample_rate=22050, channels=1, bit_depth=4, frame_count=frame_count, duration_samples=math.ceil(frame_count * 22050 * fps_den / fps_num), max_packet_bytes=0, index_count=(frame_count + 14) // 15, index_offset=0, file_size=0, index_crc32=0, flags=0, reserved=0, header_crc32=0)
    data = bytearray(2048)
    entries = []
    for frame in range(frame_count):
        first = hvid.first_audio_sample(frame, header)
        end = hvid.first_audio_sample(frame + 1, header) if frame + 1 < frame_count else hvid.align(header["duration_samples"], 28)
        audio = bytes((12, 0)) + bytes(14)
        audio *= (end - first) // 28
        bits = ("0" * 10 + "10") * (16 * 12 * 6) + "0111111111"
        bits += "0" * (-len(bits) % 16)
        video = struct.pack("<HHHH", 1152, 0x3800, 1, 2) + b"".join(struct.pack("<H", int(bits[index:index + 16], 2)) for index in range(0, len(bits), 16))
        total = hvid.align(32 + len(audio) + len(video))
        if frame % 15 == 0:
            entries.append(hvid.INDEX.pack(frame, hvid.pts(frame, header), len(data)))
        raw = hvid.PACKET.pack(b"FRM1", frame, hvid.pts(frame, header), first, len(audio), len(video), total, 0)
        data.extend(raw[:28] + struct.pack("<I", zlib.crc32(raw[:28] + audio + video)))
        data.extend(audio + video + bytes(total - 32 - len(audio) - len(video)))
        header["max_packet_bytes"] = max(header["max_packet_bytes"], total)
    header["index_offset"] = len(data)
    index = b"".join(entries)
    header["index_crc32"] = zlib.crc32(index)
    data.extend(index)
    header["file_size"] = len(data)
    data[:96] = hvid.pack_header(header)
    return data, header


def verify_bytes(data):
    """Run the public file verification entry point against an isolated memory stream."""
    with patch("builtins.open", return_value=io.BytesIO(data)):
        return hvid.verify("in-memory.hvid")


class HvidTests(unittest.TestCase):
    """Exercise integrity checks and rational audio/video packet timing."""

    def test_common_writer_preserves_ps1_packet_layout(self):
        """Compare against the independent PS1 fixture across two index boundaries."""
        expected, _ = fixture(31, 24000, 1001)
        source = io.BytesIO(expected)
        header = hvid.read_header(source)
        packets = list(hvid.iter_packets(source, header))
        output = io.BytesIO()
        output.write(bytes(header["alignment"]))
        entries = []
        header["max_packet_bytes"] = 0
        for packet in packets:
            size = hvid.write_packet(output, header, entries, packet["frame_number"],
                                     packet["first_audio_sample"], packet["audio"], packet["video"])
            self.assertEqual(size, packet["total_packet_bytes"])
        hvid.finalize(output, header, entries)
        self.assertEqual(output.getvalue(), expected)
        self.assertTrue(hvid.verify(output)["valid"])
        self.assertFalse(output.closed)

    def test_layout_and_indexes(self):
        """Accept a complete stream with entries at frames zero, fifteen and thirty."""
        data, header = fixture()
        result = verify_bytes(data)
        self.assertTrue(result["valid"])
        self.assertEqual(hvid.HEADER.size, 96)
        self.assertEqual(result["index_count"], 3)
        self.assertEqual(result["file_size"], len(data))
        self.assertEqual(header["index_offset"] % 2048, 0)
        self.assertGreater(result["average_sectors_per_second"], result["packet_sectors_per_second"])

    def test_fractional_frame_rate_has_contiguous_audio(self):
        """Avoid cumulative drift when 30000/1001 fps does not divide the sample rate."""
        data, _ = fixture(61, 30000, 1001)
        stream = io.BytesIO(data)
        header = hvid.read_header(stream)
        end = 0
        for packet in hvid.iter_packets(stream, header):
            self.assertEqual(packet["first_audio_sample"], end)
            end += packet["audio_bytes"] // 16 * 28
            self.assertEqual(packet["pts"], packet["frame_number"] * 22050 * 1001 // 30000)
        self.assertEqual(end, hvid.align(header["duration_samples"], 28))

    def test_header_crc(self):
        """Reject corrupted dimensions before processing any media packets."""
        data, _ = fixture()
        data[12] ^= 16
        with self.assertRaisesRegex(ValueError, "Header CRC32"):
            verify_bytes(data)

    def test_payload_crc(self):
        """Reject a flipped compressed payload byte."""
        data, _ = fixture()
        data[2048 + 35] ^= 1
        with self.assertRaisesRegex(ValueError, "CRC32"):
            verify_bytes(data)

    def test_index_crc(self):
        """Reject an altered seek offset even when all media packets are intact."""
        data, _ = fixture()
        data[-1] ^= 1
        with self.assertRaisesRegex(ValueError, "Index CRC32"):
            verify_bytes(data)

    def test_index_semantics(self):
        """Reject incorrect index offsets even when their CRC is recomputed."""
        data, header = fixture()
        data[-1] ^= 1
        header["index_crc32"] = zlib.crc32(data[header["index_offset"]:])
        data[:96] = hvid.pack_header(header)
        with self.assertRaisesRegex(ValueError, "Index does not match"):
            verify_bytes(data)

    def test_truncated_file(self):
        """Reject missing tail bytes using the declared file size."""
        data, _ = fixture()
        with self.assertRaisesRegex(ValueError, "Actual file size"):
            verify_bytes(data[:-1])

    def test_nonzero_padding(self):
        """Require the zero packet padding specified by the format contract."""
        data, _ = fixture()
        data[2048 + struct.unpack_from("<I", data, 2048 + 24)[0] - 1] = 1
        with self.assertRaisesRegex(ValueError, "padding must be zero"):
            verify_bytes(data)

    def test_false_max_packet_size(self):
        """Do not trust a maximum allocation size larger than any observed packet."""
        data, header = fixture()
        header["max_packet_bytes"] += 2048
        data[:96] = hvid.pack_header(header)
        with self.assertRaisesRegex(ValueError, "Maximum packet size"):
            verify_bytes(data)

    def test_cd_sector_limits(self):
        """Respect the approved 15/24/30 fps CD-ROM packet ceilings."""
        from fractions import Fraction
        self.assertEqual([helvideo.sector_limit(Fraction(rate)) for rate in (15, 24, 30)], [10, 6, 5])

    def test_spu_quality_and_reset(self):
        """Each independently encoded packet reconstructs a sine wave with useful fidelity."""
        samples = [int(20000 * math.sin(index * math.tau * 440 / 22050)) for index in range(28 * 40)]
        encoded = encode_spu_packet(samples)
        decoded = decode_spu_packet(encoded)
        self.assertEqual(len(decoded), len(samples))
        self.assertEqual(encoded[0] >> 4, 0)
        self.assertTrue(all(encoded[index + 1] == 0 for index in range(0, len(encoded), 16)))
        mse = sum((original - restored) ** 2 for original, restored in zip(samples, decoded)) / len(samples)
        self.assertLess(math.sqrt(mse), 500)
        self.assertEqual(encode_spu_packet(samples), encoded)

    def test_spu_rejects_invalid_control(self):
        """Reject invalid shift, predictor, flags and missing initial predictor reset."""
        for control, flags in ((13, 0), (0x50, 0), (0x10, 0), (12, 1)):
            with self.assertRaises(ValueError):
                decode_spu_packet(bytes((control, flags)) + bytes(14))


if __name__ == "__main__":
    unittest.main()
