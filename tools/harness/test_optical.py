"""Exercise ISO expansion in an explicitly assigned scratch directory."""
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from optical import SECTOR, XBOX_MAGIC, expand_iso


def _pair(value: int, width: int) -> bytes:
    """Encode the two independent numeric representations required by ISO9660."""
    return value.to_bytes(width, "little") + value.to_bytes(width, "big")


def _sample(xbox=False, iso=True, supplementary=False) -> bytearray:
    """Create a small track with recognizable prefix bytes, directories and tail padding."""
    data = bytearray(48 * SECTOR)
    data[:8] = b"ORIGINAL"
    data[-8:] = b"END-DATA"
    if iso:
        kinds = [1, 2, 255] if supplementary else [1, 255]
        for lba, kind in enumerate(kinds, 16):
            start = lba * SECTOR
            data[start:start+7] = bytes([kind]) + b"CD001\x01"
            if kind != 255:
                data[start+80:start+88] = _pair(47, 4)
                data[start+120:start+132] = _pair(1, 2)*2 + _pair(SECTOR, 2)
                data[start+156:start+174] = b"\x22\x00" + _pair(35, 4) + _pair(SECTOR, 4)
    if xbox:
        start = 32 * SECTOR
        data[start:start+20] = XBOX_MAGIC
        data[start+20:start+28] = (36).to_bytes(4, "little") + (48).to_bytes(4, "little")
        data[start+SECTOR-20:start+SECTOR] = XBOX_MAGIC
    return data


def _allocated(path: Path) -> int:
    """Measure physical allocation independently of the sparse attribute or logical length."""
    if os.name != "nt":
        return path.stat().st_blocks * 512
    import ctypes
    from ctypes import wintypes
    get_size = ctypes.WinDLL("kernel32", use_last_error=True).GetCompressedFileSizeW
    get_size.argtypes = [wintypes.LPCWSTR, ctypes.POINTER(wintypes.DWORD)]
    get_size.restype = wintypes.DWORD
    high = wintypes.DWORD()
    ctypes.set_last_error(0)
    low = get_size(str(path), ctypes.byref(high))
    if low == 0xffffffff and ctypes.get_last_error():
        raise ctypes.WinError(ctypes.get_last_error())
    return (high.value << 32) | low


class OpticalTests(unittest.TestCase):
    """Validate sector alignment, descriptor updates, sparse gaps and exclusive output."""

    def setUp(self):
        """Place each small fixture under the assigned storage lease."""
        root = os.getenv("OPTICAL_TEST_ROOT") or os.getenv("TMPDIR") or os.getenv("TMP")
        if not root:
            self.skipTest("Set OPTICAL_TEST_ROOT to a scratch directory")
        folder = tempfile.TemporaryDirectory(dir=root)
        self.addCleanup(folder.cleanup)
        self.source = Path(folder.name) / "source.iso"
        self.dest = self.source.with_name("expanded.iso")
        self.payload = self.source.with_name("stream.bin")

    def test_iso9660_and_supplementary(self):
        """Check both volume fields, preserved padding, free space and unaligned tail data."""
        raw = _sample(supplementary=True)
        self.source.write_bytes(raw)
        payload = b"A" * SECTOR + b"tail"
        self.payload.write_bytes(payload)
        size = 32 * 1024**2
        report = expand_iso(self.source, self.dest, size, self.payload)
        self.assertEqual(self.source.read_bytes(), raw)
        self.assertEqual(self.payload.read_bytes(), payload)
        self.assertEqual(report["source_volume_sectors"], 47)
        self.assertEqual(report["volume_sectors"], size // SECTOR)
        self.assertEqual(report["descriptor_lbas"], [16, 17])
        self.assertEqual(report["payload_lba"], size // SECTOR - 2)
        self.assertEqual(report["payload_bytes"], len(payload))
        self.assertEqual(self.dest.stat().st_size, size)
        self.assertLess(_allocated(self.dest), 2 * 1024**2)
        for lba in [16, 17]:
            raw[lba*SECTOR+80:lba*SECTOR+88] = _pair(size // SECTOR, 4)
        with self.dest.open("rb") as image:
            self.assertEqual(image.read(len(raw)), raw)
            self.assertEqual(image.read(SECTOR), bytes(SECTOR))
            image.seek(report["payload_lba"] * SECTOR)
            self.assertEqual(image.read(), payload.ljust(2 * SECTOR, b"\0"))

    def test_xbox_with_and_without_iso_wrapper(self):
        """Leave XDVDFS metadata intact while updating any separate ISO wrapper."""
        for wrapped in [False, True]:
            raw = _sample(xbox=True, iso=wrapped)
            self.source.write_bytes(raw)
            dest = self.dest.with_suffix(f".{wrapped}.iso")
            report = expand_iso(self.source, dest, 64 * SECTOR)
            self.assertEqual(report["format"], "xiso")
            self.assertEqual(report["volume_sectors"], 64 if wrapped else None)
            self.assertIsNone(report["payload_lba"])
            if wrapped:
                raw[16*SECTOR+80:16*SECTOR+88] = _pair(64, 4)
            self.assertEqual(dest.read_bytes(), raw + bytes(16 * SECTOR))

    def test_sparse_large_offset(self):
        """Probe allocation cheaply before testing a final sector beyond 32-bit offsets."""
        self.source.write_bytes(_sample(xbox=True))
        small = self.dest.with_name("probe.iso")
        expand_iso(self.source, small, 8 * 1024**2)
        self.assertLess(_allocated(small), 1024**2)
        self.payload.write_bytes(b"Z" * SECTOR)
        size = 2**32 + SECTOR
        report = expand_iso(self.source, self.dest, size, self.payload)
        self.assertLess(_allocated(self.dest), 1024**2)
        self.assertEqual(report["payload_lba"] * SECTOR, 2**32)
        with self.dest.open("rb") as image:
            image.seek(2**32 - SECTOR)
            self.assertEqual(image.read(), bytes(SECTOR) + b"Z" * SECTOR)

    def test_exact_fit_and_failed_sync(self):
        """An exact fit starts after the source. Failed persistence leaves no partial output."""
        self.source.write_bytes(_sample())
        self.payload.write_bytes(b"p" * SECTOR)
        with patch("optical.os.fsync", side_effect=OSError("simulated sync failure")):
            with self.assertRaisesRegex(OSError, "sync failure"):
                expand_iso(self.source, self.dest, 49 * SECTOR, self.payload)
        self.assertFalse(self.dest.exists())
        result = expand_iso(self.source, self.dest, 49 * SECTOR, self.payload)
        self.assertEqual(result["payload_lba"], 48)
        self.assertEqual(self.dest.read_bytes()[-SECTOR:], self.payload.read_bytes())
        with self.assertRaises(FileExistsError):
            expand_iso(self.source, self.dest, 50 * SECTOR)
        self.assertEqual(self.dest.stat().st_size, 49 * SECTOR)

    def test_invalid_inputs_and_cleanup(self):
        """Reject ambiguous or damaged images, unsafe sizes and writes over existing files."""
        size = 49 * SECTOR
        for offset, corrupt in [(16*SECTOR+80, b"\x12"), (16*SECTOR+80, _pair(50, 4)),
                                (16*SECTOR+128, _pair(512, 2)), (17*SECTOR, b"\x01"),
                                (18*SECTOR+1, b"NSR03"), (32*SECTOR, XBOX_MAGIC)]:
            raw = _sample()
            raw[offset:offset+len(corrupt)] = corrupt
            self.source.write_bytes(raw)
            with self.assertRaises(ValueError):
                expand_iso(self.source, self.dest, size)
        for raw in [bytes(48 * SECTOR), _sample()[:-1]]:
            self.source.write_bytes(raw)
            with self.assertRaises(ValueError):
                expand_iso(self.source, self.dest, size)
        self.source.write_bytes(_sample())
        for bad in [0, True, size - SECTOR, size + 1, 2**32 * SECTOR]:
            with self.assertRaises(ValueError):
                expand_iso(self.source, self.dest, bad)
        self.payload.write_bytes(bytes(SECTOR + 1))
        with self.assertRaises(ValueError):
            expand_iso(self.source, self.dest, size, self.payload)
        with self.assertRaises(FileExistsError):
            expand_iso(self.source, self.source, size)
        self.assertEqual(self.source.read_bytes(), _sample())
        with patch("optical._copy", side_effect=OSError("simulated write error")):
            with self.assertRaises(OSError):
                expand_iso(self.source, self.dest, size)
        self.assertFalse(self.dest.exists())
