"""CLI profile limits and work-file ownership regression tests."""

import argparse
from contextlib import nullcontext
import json
from pathlib import Path
import unittest
from unittest.mock import MagicMock, patch

import helvideo
from working_files import reserved_files


def options(**overrides):
    """Build a valid encoder request whose external calls can be isolated."""
    values = dict(input="test.mp4", output="encoder-unit.hvid", fps="15", size="256x192",
                  quality=75, max_sectors=None, ffmpeg=None, ffprobe=None, psxavenc=None)
    values.update(overrides)
    return argparse.Namespace(**values)


class CliTests(unittest.TestCase):
    """Enforce player compatibility before encoding and preserve caller-owned files."""

    def test_invalid_profile_rejected_before_external_tools(self):
        """Reject out-of-profile dimensions, rational rates and explicit zero sector ceilings."""
        for values in (dict(size="320x256"), dict(size="0x192"), dict(size="255x192"), dict(fps="9"), dict(fps="31"), dict(fps="2000001/100001"), dict(fps="10/0"), dict(max_sectors=0), dict(max_sectors=-1)):
            with self.subTest(values=values), patch.object(Path, "is_file", return_value=True), patch("helvideo.executable") as external:
                with self.assertRaises(ValueError):
                    helvideo.encode(options(**values))
                external.assert_not_called()

    def test_profile_boundary_values_reach_external_phase(self):
        """Accept the minimum and maximum player dimensions and rates."""
        for values in (dict(size="16x16", fps="10"), dict(size="320x240", fps="30"), dict(fps="1500001/100000")):
            with self.subTest(values=values), patch.object(Path, "is_file", return_value=True), patch("helvideo.executable", side_effect=RuntimeError("external reached")):
                with self.assertRaisesRegex(RuntimeError, "external reached"):
                    helvideo.encode(options(**values))

    def test_million_frame_limit_after_normalization(self):
        """Reject excessive or empty actual frame counts before audio, BS or mux allocation."""
        for frames in (0, 1000001):
            probe = json.dumps(dict(streams=[dict(codec_type="video", width=256, height=192, display_aspect_ratio="4:3")])).encode()
            count = json.dumps(dict(streams=[dict(nb_read_frames=str(frames))])).encode()
            with self.subTest(frames=frames), patch.object(Path, "is_file", return_value=True), patch.object(Path, "mkdir"), patch("helvideo.executable", return_value="tool"), patch("helvideo.reserved_files", return_value=nullcontext()), patch("helvideo.run", side_effect=(probe, b"", count)) as run:
                with self.assertRaisesRegex(ValueError, "frame count"):
                    helvideo.encode(options())
                self.assertEqual(run.call_count, 3)

    def test_existing_work_file_is_never_modified(self):
        """If any name already exists, preserve it and release only earlier exclusive reservations."""
        owned, existing = MagicMock(), MagicMock()
        existing.open.side_effect = FileExistsError("sentinel")
        with self.assertRaisesRegex(ValueError, "preserving"):
            with reserved_files((owned, existing)):
                self.fail("Reservation must fail before body executes")
        owned.open.assert_called_once_with("xb")
        owned.unlink.assert_called_once_with()
        existing.unlink.assert_not_called()

    def test_owned_work_files_released_after_failure(self):
        """A failed media tool must not leave partial intermediates for the next invocation."""
        owned = MagicMock()
        with self.assertRaisesRegex(RuntimeError, "tool failure"):
            with reserved_files((owned,)):
                raise RuntimeError("tool failure")
        owned.unlink.assert_called_once_with()

    def test_owned_work_files_released_after_success(self):
        """Successful muxing also removes only files created for that invocation."""
        owned = MagicMock()
        with reserved_files((owned,)):
            pass
        owned.unlink.assert_called_once_with()


if __name__ == "__main__":
    unittest.main()
