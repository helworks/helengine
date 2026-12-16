"""Process-scoped device settings and readback for patched console adapters."""

import hashlib
import json
import os
import subprocess
import sys

HDD = ("hdd_read", "hdd_write")
DEVICES = {
    "n64": ("cart_read",),
    "xbox": ("dvd_read", "dvd_seek", *HDD),
    "x360": ("dvd_read", "dvd_seek", *HDD),
    "ps3": ("bd_read", "bd_seek", *HDD),
    "ps1": ("cd_read", "cd_seek", "card_read", "card_write"),
}
FACTORS = sorted(set().union(*DEVICES.values()))
PREFIX = b"HELWORKS_IO "


def targets():
    return tuple(DEVICES)


def options(parser):
    for factor in FACTORS:
        parser.add_argument("--" + factor.replace("_", "-"), type=int, metavar="1..16")
    parser.add_argument("--bypass", action="store_true", help="Use native host I/O without pacing")


def plan(args, media):
    """Resolve every multiplier for one device set, including unchanged controls."""
    platform = args.platform
    requested = {key: getattr(args, key) for key in FACTORS if getattr(args, key) is not None}
    unsupported = set(requested).difference(DEVICES[platform])
    if unsupported:
        raise ValueError(f"{platform} does not expose {sorted(unsupported)}")
    if any(type(value) is not int or not 1 <= value <= 16 for value in requested.values()):
        raise ValueError("Multipliers must be integers from 1 to 16")
    if args.bypass and (requested or platform in ("ps1", "n64")):
        raise ValueError("Bypass is an independent host baseline for Xbox, X360 or PS3")
    factors = {key: requested.get(key, 1) for key in DEVICES[platform]}
    profile = dict(platform=platform, io=factors, media=media, ranking_eligible=False)
    if platform == "ps1":
        if media["kind"] != "cue":
            raise ValueError("PS1 requires a single-track CUE/BIN")
        return dict(profile, mode="mcp", hardware_profile=dict(cpu_percent=100, ram_mib={"ram": 2}, io=factors))
    env = {"HELWORKS_" + key.upper(): str(value) for key, value in factors.items()}
    if platform == "n64":
        size = media.get("image_bytes", 0)
        if media["kind"] != "z64" or not 4096 <= size <= 2**31 or size % 4 or (size >= 2**26 and size % 1024):
            raise ValueError("Expected big-endian Z64 up to 2 GiB")
        env["HELWORKS_CART_SIZE_BYTES"] = str(media["image_bytes"])
        mode = "pi"
    elif args.bypass:
        mode = "host" if platform == "xbox" else "bypass"
        env = {"HELWORKS_IO_MODE": mode}
    else:
        mode = "paced"
        env["HELWORKS_IO_MODE"] = "paced" if platform == "ps3" else "model"
    return dict(profile, mode=mode, environment=env)


def unique(pairs):
    data = dict(pairs)
    if len(data) != len(pairs):
        raise ValueError("Duplicate readback key")
    return data


def verify(actual, profile, run_id):
    """Match the live generation, device set, integer values and mapped ROM length."""
    if not isinstance(actual, dict) or actual.get("run_id") != run_id:
        raise ValueError("Wrong I/O generation")
    if any(actual.get(key) != profile[key] for key in ("platform", "io", "mode")):
        raise ValueError("I/O profile was not applied")
    if any(type(x) is not int for x in actual["io"].values()):
        raise ValueError("Invalid multiplier type")
    if profile["platform"] == "n64":
        size = actual.get("cart_size_bytes")
        if type(size) is not int or size != profile["media"]["image_bytes"]:
            raise ValueError("Cartridge mapping does not match the artifact")


def readback(lines, report, run_id, *, forward):
    receipt = None
    for line in lines:
        if not line.startswith(PREFIX):
            if forward:
                sys.stderr.buffer.write(line)
            continue
        if receipt is not None:
            raise ValueError("More than one I/O activation")
        receipt = json.loads(line[len(PREFIX):], object_pairs_hook=unique)
        verify(receipt, report, run_id)
    return receipt


def digest(path):
    sha = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            sha.update(chunk)
    return sha.hexdigest()


def launch(command, media, report, run_id, log=None):
    """Run a finite adapter command and require exactly one matching activation."""
    if report["mode"] == "mcp":
        raise ValueError("Use the PS1 hardware-profiles/experiment.py managed launcher for MCP admission")
    if command.count("{media}") != 1 or command[0] == "{media}":
        raise ValueError("Supply a command with one {media} argument")
    if not media.is_file():
        raise ValueError("Run needs a file. Use the installed entry point for a tree")
    if log is not None and (log.exists() or log.is_symlink()):
        raise ValueError("Adapter log must belong to a new run")
    argv = [str(media) if x == "{media}" else x for x in command]
    env = os.environ.copy()
    for key in list(env):
        if key.startswith(("HELWORKS_IO_", "HELWORKS_CART_", "HELWORKS_CD_", "HELWORKS_BD_",
                           "HELWORKS_DVD_", "HELWORKS_CARD_", "HELWORKS_HDD_")):
            del env[key]
    env.update(report["environment"])
    env["HELWORKS_IO_RUN_ID"] = run_id
    before = media.stat()
    checksum = digest(media)
    receipt = None
    with subprocess.Popen(argv, env=env, stdout=sys.stderr, stderr=subprocess.PIPE) as proc:
        try:
            receipt = readback(proc.stderr, report, run_id, forward=True)
            if proc.wait() != 0:
                raise subprocess.CalledProcessError(proc.returncode, argv[0])
        except BaseException:
            if proc.poll() is None:
                proc.terminate()
                try:
                    proc.wait(timeout=3)
                except subprocess.TimeoutExpired:
                    proc.kill()
            raise
    if log is not None:
        if receipt is not None or log.is_symlink() or not log.is_file():
            raise ValueError("Expected one new adapter log only")
        with log.open("rb") as stream:
            receipt = readback(stream, report, run_id, forward=False)
    if receipt is None:
        raise ValueError("No HELWORKS_IO readback from adapter")
    after = media.stat()
    if (not os.path.samestat(before, after) or before.st_size != after.st_size
            or before.st_mtime_ns != after.st_mtime_ns or checksum != digest(media)):
        raise ValueError("Launch media changed during the experiment")
    report["launch_file_sha256"] = checksum
    report["effective"] = receipt
