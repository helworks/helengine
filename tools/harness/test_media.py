"""Exercise controller paths with synthetic files and a disposable child process."""

import hashlib
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

import drive_profile
import media
from test_optical import _sample


class MediaTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(dir=os.environ["HELWORKS_SWEET_TEMP"])
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        self.boot = self.root / "boot.z64"
        self.boot.write_bytes(b"\x80\x37\x12\x40" + bytes(4092))
        self.disc = self.root / "game.iso"
        self.disc.write_bytes(_sample(xbox=True))
        self.payload = self.root / "stream"
        self.payload.write_bytes(bytes(range(256))*4)

    def test_sizes(self):
        self.assertEqual(media.byte_size("2 GiB"), 2147483648)
        self.assertEqual(media.byte_size("4096MiB"), 4294967296)
        for bad in ["1.5GiB", "-1", "0", "2147483648GB", str(2**63)]:
            with self.assertRaises(media.argparse.ArgumentTypeError):
                media.byte_size(bad)

    def test_disc_layout(self):
        out = self.root / "stream.iso"
        report = media.main(["prepare", "xbox", str(self.disc), str(out),
                             "--iso-size", "2GiB", "--payload", str(self.payload)])
        self.assertEqual(report["media"]["iso_bytes"], 2**31)
        self.assertEqual(report["media"]["iso9660_volume_bytes"], 2**31)
        self.assertEqual(report["layout"]["payload_lba"], (2**20)-1)
        self.assertLess(report["media"]["allocated_bytes"], 2**20)
        with out.open("rb") as stream:
            stream.seek(-2048, 2)
            self.assertEqual(stream.read(), self.payload.read_bytes() + bytes(1024))
        self.assertEqual(self.disc.read_bytes(), _sample(xbox=True))
        with self.assertRaises(FileExistsError):
            media.prepare("xbox", self.disc, out, 2**32)

    @unittest.skipUnless((media.WORKSPACE/"helengine-n64/scripts/pack-experimental-cart.py").is_file(),
                         "requires sibling N64 checkout")
    def test_two_gib_cartridge(self):
        cart = self.root / "large.z64"
        report = media.main(["prepare", "n64", str(self.boot), str(cart), "--size", "2GiB",
                             "--payload", str(self.payload)])
        self.assertEqual(report["layout"]["regions"][0]["offset"], 2**31 - 1024)
        self.assertLess(report["media"]["allocated_bytes"], 2**20)
        with cart.open("rb") as stream:
            self.assertEqual(stream.read(4096), self.boot.read_bytes())
            stream.seek(-1024, 2)
            self.assertEqual(stream.read(), self.payload.read_bytes())
        plan = media.main(["plan", "n64", str(cart), "--cart-read", "8"])
        self.assertEqual(plan["environment"]["HELWORKS_CART_SIZE_BYTES"], "2147483648")
        self.assertEqual(plan["environment"]["HELWORKS_CART_READ"], "8")

    def test_ps1_track_and_profile(self):
        cue = self.root / "helengine_ps1.cue"
        cue.write_text('FILE "helengine_ps1.bin" BINARY\n TRACK 01 MODE2/2352\n')
        cue.with_suffix(".bin").write_bytes(bytes(2352))
        report = media.main(["plan", "ps1", str(cue), "--cd-read", "3", "--card-write", "2"])
        self.assertEqual(report["media"]["image_bytes"], 2352)
        self.assertGreater(report["media"]["artifact_bytes"], 2352)
        self.assertEqual(report["hardware_profile"]["io"]["card_write"], 2)
        cue.write_text('FILE "../elsewhere.bin" BINARY\n')
        with self.assertRaises(ValueError):
            media.inspect(cue)

    def test_tree_and_executable(self):
        tree = self.root / "install"
        tree.mkdir()
        boot = tree/"demo.xex"
        boot.write_bytes(bytes(24))
        (tree/"pack").write_bytes(bytes(77))
        self.assertEqual(media.inspect(tree)["artifact_bytes"], 101)
        self.assertNotIn("iso_bytes", media.inspect(boot))
        self.assertEqual(media.inspect(boot)["executable_bytes"], 24)

    def test_install_payload_past_32_bit_offsets(self):
        path = self.root / "stream.dat"
        args = ["stream", str(self.payload), str(path), "--size", "5GiB", "--payload-offset", "4GiB"]
        result = media.main(args)
        self.assertEqual(result["layout"]["payload_offset"], 2**32)
        self.assertEqual(result["media"]["artifact_bytes"], 5 * 2**30)
        self.assertLess(result["media"]["allocated_bytes"], 2**20)
        with path.open("rb") as src:
            src.seek(2**32)
            self.assertEqual(src.read(1024), self.payload.read_bytes())
        with self.assertRaises(FileExistsError):
            media.main(args)

    def test_controls(self):
        for target, drive in [("xbox", "dvd"), ("x360", "dvd"), ("ps3", "bd")]:
            report = media.main(["plan", target, str(self.disc), f"--{drive}-read", "16",
                                 f"--{drive}-seek", "5", "--hdd-read", "3", "--hdd-write", "2"])
            self.assertFalse(report["ranking_eligible"])
            self.assertEqual(report["io"], {drive+"_read":16, drive+"_seek":5, "hdd_read":3, "hdd_write":2})
            self.assertEqual(report["environment"]["HELWORKS_IO_MODE"], "paced" if target == "ps3" else "model")
            for switches in [["--card-write","1"],["--hdd-read","0"],["--hdd-write","17"],
                             ["--hdd-read","1","--bypass"]]:
                with self.assertRaises(ValueError):
                    media.main(["plan", target, str(self.disc), *switches])

    def test_witness(self):
        report = media.main(["plan", "n64", str(self.boot)])
        identity = dict(platform="n64", mode="pi", io=dict(cart_read=1), cart_size_bytes=4096, run_id="test")
        drive_profile.verify(identity, report, "test")
        for bad in (dict(io={"cart_read": True}), dict(cart_size_bytes=-1), dict(mode="paced"),
                    dict(run_id="other"), dict(io={"cart_read": 2})):
            with self.assertRaises(ValueError):
                drive_profile.verify({**identity, **bad}, report, "test")

    def test_child_environment_and_receipt(self):
        program = """
import os, json, sys
env = os.environ
assert 'HELWORKS_HDD_READ' not in env
assert env['HELWORKS_CART_READ'] == '4'
assert env['HELWORKS_CART_SIZE_BYTES'] == str(os.stat(sys.argv[1]).st_size)
print('HELWORKS_IO', json.dumps(dict(platform='n64', mode='pi', io=dict(cart_read=4),
      cart_size_bytes=4096, run_id=env['HELWORKS_IO_RUN_ID'])), file=sys.stderr)
"""
        with patch.dict(os.environ, HELWORKS_HDD_READ="16"):
            result = media.main(["run", "n64", str(self.boot), "--cart-read", "4", "--",
                                 sys.executable, "-B", "-c", program, "{media}"])
            self.assertEqual(os.environ["HELWORKS_HDD_READ"], "16")
        self.assertEqual(result["effective"]["io"]["cart_read"], 4)
        self.assertEqual(result["launch_file_sha256"], hashlib.sha256(self.boot.read_bytes()).hexdigest())

    def test_no_unverified_admission(self):
        for line in (b"", b'HELWORKS_IO {"run_id":1,"run_id":2}'):
            with self.assertRaises(ValueError):
                media.main(["run", "n64", str(self.boot), "--", sys.executable, "-B", "-c",
                            f"import sys;sys.stderr.buffer.write({line!r})", "{media}"])


if __name__ == "__main__":
    unittest.main()
