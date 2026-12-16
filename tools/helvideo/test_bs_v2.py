"""BS v2 compact-frame tests cover exact boundaries and corrected MDEC word counts."""

import struct
import unittest

from bs_v2 import compact_frame


def frame(block_count=6, terminal=True, count=32):
    """Encode deterministic DC-only blocks without needing an external media encoder."""
    bits = ("0000000000" + "10") * block_count
    if terminal:
        bits += "0111111111"
    bits += "0" * (-len(bits) % 16)
    return struct.pack("<HHHH", count, 0x3800, 1, 2) + b"".join(struct.pack("<H", int(bits[index:index + 16], 2)) for index in range(0, len(bits), 16))


class BsV2Tests(unittest.TestCase):
    """Reject malformed blocks while preserving valid trailing zero bits."""

    def test_padding_removed_at_terminal_marker(self):
        """Strip only data beyond a decoded frame boundary, preserving its final halfword."""
        encoded = frame()
        self.assertEqual(compact_frame(encoded + bytes(256), 16, 16), encoded)

    def test_wrong_word_count_rejected_and_normalized(self):
        """Handle the upstream terminal marker being counted as two extra RL halfwords."""
        encoded = frame(count=64)
        with self.assertRaisesRegex(ValueError, "run-level count"):
            compact_frame(encoded, 16, 16)
        self.assertEqual(compact_frame(encoded, 16, 16, normalize_count=True), frame())

    def test_incomplete_image_rejected(self):
        """A missing block must not be accepted by interpreting zero padding as image data."""
        with self.assertRaises(ValueError):
            compact_frame(frame(block_count=5) + bytes(32), 16, 16)

    def test_terminal_marker_required(self):
        """An apparently complete sequence of blocks still requires the frame end marker."""
        with self.assertRaisesRegex(ValueError, "terminal marker"):
            compact_frame(frame(terminal=False) + bytes(32), 16, 16)

    def test_nonzero_trailing_data_rejected(self):
        """Reject unexpected data beyond the frame rather than silently discarding it."""
        with self.assertRaisesRegex(ValueError, "Nonzero"):
            compact_frame(frame() + b"\x00\x01", 16, 16)


if __name__ == "__main__":
    unittest.main()
