"""Media preparation and measured I/O profiles for the console harnesses."""

import argparse
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import sys

from drive_profile import launch, plan, options, targets

WORKSPACE = Path(__file__).resolve().parents[3]
UNITS = {"B": 1, "KIB": 1024, "MIB": 1024**2, "GIB": 1024**3, "TIB": 1024**4}


def byte_size(text):
    """Parse a count without floating-point rounding or signed 32-bit narrowing."""
    match = re.fullmatch(r"([1-9][0-9]*)\s*(B|KiB|MiB|GiB|TiB)?", text, re.I)
    if not match:
        raise argparse.ArgumentTypeError("Expected positive bytes or e.g. 2GiB")
    size = int(match[1]) * UNITS[(match[2] or "B").upper()]
    if size >= 1 << 63:
        raise argparse.ArgumentTypeError("Size exceeds signed 64-bit file offsets")
    return size


def byte_offset(text):
    """Allow zero and hexadecimal offsets as well as aligned binary units."""
    if text == "0":
        return 0
    if re.fullmatch(r"0[xX][0-9a-fA-F]{1,16}", text):
        return int(text, 16)
    return byte_size(text)


def allocated(path, stat):
    """Return allocated host bytes when the filesystem exposes this measurement."""
    if hasattr(stat, "st_blocks"):
        return stat.st_blocks * 512
    if os.name == "nt":
        import ctypes
        from ctypes import wintypes
        get_size = ctypes.WinDLL("kernel32", use_last_error=True).GetCompressedFileSizeW
        get_size.argtypes = [wintypes.LPCWSTR, ctypes.POINTER(wintypes.DWORD)]
        get_size.restype = wintypes.DWORD
        high = wintypes.DWORD()
        ctypes.set_last_error(0)
        low = get_size(str(path), ctypes.byref(high))
        if low != 0xffffffff or ctypes.get_last_error() == 0:
            return (high.value << 32) | low
    return None


def media_files(path):
    """Account for the complete install tree or single-track PS1 media pair."""
    if path.is_dir():
        pending = [path]
        while pending:
            for child in pending.pop().iterdir():
                if child.is_symlink() or getattr(child.lstat(), "st_file_attributes", 0) & 1024:
                    raise ValueError("Install tree contains a link or junction")
                if child.is_dir():
                    pending.append(child)
                elif child.is_file():
                    yield child
                else:
                    raise ValueError("Unexpected install entry")
    elif path.is_file():
        yield path
        if path.suffix.lower() == ".cue":
            if path.stat().st_size > 65536:
                raise ValueError("CUE too large")
            refs = re.findall(r'^\s*FILE\s+"([^"]+)"\s+BINARY\s*$', path.read_text(encoding="utf-8-sig"), re.I | re.M)
            if len(refs) != 1 or re.search(r'[:/\\]', refs[0]) or not refs[0].lower().endswith(".bin"):
                raise ValueError("Expected a single local BIN")
            track = path.with_name(refs[0])
            if track.is_symlink() or not track.is_file():
                raise ValueError("Missing BIN or invalid link")
            yield track
    else:
        raise ValueError("Expected regular media or install tree")


def inspect(path):
    """Measure artifact bytes separately from allocation and guest addressing."""
    path = Path(path).resolve(strict=True)
    size = used = count = image_bytes = 0
    tree = path.is_dir()
    for entry in media_files(path):
        stat = entry.stat()
        count += 1
        size += stat.st_size
        physical = allocated(entry, stat)
        used = used + physical if used is not None and physical is not None else None
        if not tree and entry.suffix.lower() != ".cue":
            image_bytes = stat.st_size
    if not size:
        raise ValueError("Empty media")
    suffix = path.suffix.lower()
    report = dict(files=count, artifact_bytes=size, allocated_bytes=used,
                  kind="install_tree" if tree else suffix.lstrip(".") or "file")
    if tree:
        return report
    if suffix in {".xex", ".self", ".elf", ".exe"}:
        report["executable_bytes"] = size
        return report
    report["image_bytes"] = image_bytes
    if suffix in {".iso", ".xiso"}:
        report["iso_bytes"] = image_bytes
        report["complete_sectors_2048"] = image_bytes // 2048
        with path.open("rb") as src:
            src.seek(16 * 2048)
            pvd = src.read(2048)
            if pvd[:7] == b"\x01CD001\x01":
                sectors = int.from_bytes(pvd[80:84], "little")
                block = int.from_bytes(pvd[128:130], "little")
                if (not sectors or not block or sectors * block > image_bytes
                        or sectors != int.from_bytes(pvd[84:88], "big")
                        or block != int.from_bytes(pvd[130:132], "big")):
                    raise ValueError("Inconsistent ISO9660 volume")
                report["iso9660_volume_bytes"] = sectors * block
    return report


def prepare(platform, source, output, size, payload=None, offset=None):
    """Produce a separate, opt-in streaming artifact without changing the source."""
    source = Path(source).resolve(strict=True)
    output = Path(output).absolute()
    if output.exists() or output.is_symlink():
        raise FileExistsError(output)
    if offset is not None and (platform != "n64" or not payload):
        raise ValueError("--payload-offset requires a cartridge payload")
    if platform == "n64":
        if output.suffix.lower() != ".z64":
            raise ValueError("Cartridge output requires the .z64 suffix")
        packer = WORKSPACE / "helengine-n64/scripts/pack-experimental-cart.py"
        argv = [sys.executable, "-B", str(packer), "--rom", str(source),
                "--output", str(output), "--size-bytes", str(size)]
        if payload is not None:
            argv.extend(["--payload", str(payload)])
        if offset is not None:
            argv.extend(["--payload-offset", str(offset)])
        result = subprocess.run(argv, check=True, stdout=subprocess.PIPE)
        layout = json.loads(result.stdout)
    else:
        if source.suffix.lower() not in {".iso", ".xiso"}:
            raise ValueError("Expansion requires an ISO/XISO image or N64 Z64 input")
        if output.suffix.lower() not in {".iso", ".xiso"}:
            raise ValueError("The output must be an ISO or XISO")
        from optical import expand_iso
        layout = expand_iso(source, output, size, payload)
    result = inspect(output)
    if result.get("image_bytes") != size:
        raise ValueError("Unexpected output size")
    return dict(platform=platform, layout=layout, media=result, ranking_eligible=False)


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__)
    subs = parser.add_subparsers(dest="action", required=True)
    info = subs.add_parser("inspect", help="Report logical and host allocation sizes")
    info.add_argument("media", type=Path)
    stream = subs.add_parser("stream", help="Create a data file for a mounted install tree")
    stream.add_argument("payload", type=Path)
    stream.add_argument("output", type=Path)
    stream.add_argument("--size", type=byte_size, required=True)
    stream.add_argument("--payload-offset", type=byte_offset)
    create = subs.add_parser("prepare", help="Build an enlarged experimental image")
    create.add_argument("platform", choices=(*targets(), "iso"))
    create.add_argument("media", type=Path)
    create.add_argument("output", type=Path)
    create.add_argument("--size", "--iso-size", "--cart-size", type=byte_size, required=True)
    create.add_argument("--payload", type=Path)
    create.add_argument("--payload-offset", type=byte_offset)
    for name in ("plan", "run"):
        sub = subs.add_parser(name)
        sub.add_argument("platform", choices=targets())
        sub.add_argument("media", type=Path)
        options(sub)
        if name == "run":
            sub.add_argument("--io-log", type=Path, help="New per-run adapter stderr log, if captured by MCP")
    command = []
    if argv[:1] == ["run"]:
        if "--" not in argv:
            parser.error("run requires -- COMMAND ... {media}")
        split = argv.index("--")
        argv, command = argv[:split], argv[split+1:]
    args = parser.parse_args(argv)
    if args.action == "inspect":
        return inspect(args.media)
    if args.action == "stream":
        if args.output.suffix.lower() in {".z64", ".iso", ".xiso", ".xex", ".self", ".cue"}:
            raise ValueError("Use a separate data file for the stream")
        from optical import stream_file
        layout = stream_file(args.payload, args.output, args.size, args.payload_offset)
        return dict(layout=layout, media=inspect(args.output), ranking_eligible=False)
    if args.action == "prepare":
        return prepare(args.platform, args.media, args.output, args.size, args.payload, args.payload_offset)
    if args.platform == "n64":
        if args.media.is_symlink() or not args.media.is_file():
            parser.error("N64 needs a regular ROM")
        with args.media.open("rb") as rom:
            if rom.read(4) != b"\x80\x37\x12\x40":
                parser.error("Expected big-endian Z64")
    report = plan(args, inspect(args.media))
    if args.action == "run":
        launch(command, args.media.resolve(strict=True), report, secrets.token_hex(16), args.io_log)
    return report


if __name__ == "__main__":
    try:
        print(json.dumps(main(sys.argv[1:]), indent=2, allow_nan=False))
    except (ValueError, OSError, subprocess.CalledProcessError) as exc:
        sys.exit(str(exc))
