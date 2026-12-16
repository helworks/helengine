"""Expand cooked 2048-byte data images for raw LBA streaming.

File capacity includes padding. ISO9660 declares a separate logical volume length
in both byte orders. A standalone Xbox XDVDFS descriptor has a root directory
length but no volume length. For Xbox images with an ISO9660 wrapper we update
the wrapper too. Added bytes are available by sector, with no new directory entry.
"""
from __future__ import annotations

import os
from pathlib import Path
import stat
from contextlib import ExitStack
from typing import BinaryIO


SECTOR = 2048
XBOX_MAGIC = b"MICROSOFT*XBOX*MEDIA"


def _both(data: bytes) -> int:
    """Decode a paired little/big-endian ISO field only when the halves agree."""
    half = len(data) // 2
    if data[:half] != data[half:][::-1]:
        raise ValueError("ISO9660 byte orders disagree")
    return int.from_bytes(data[:half], "little")


def _layout(image: BinaryIO, sectors: int) -> dict:
    """Identify compact Xbox and single-volume ISO data tracks, rejecting ambiguous layouts."""
    header = image.read(min(sectors, 64) * SECTOR)
    if len(header) < 18 * SECTOR:
        raise ValueError("image too short for a volume descriptor")
    if header[510:512] == b"\x55\xaa" or header[512:520] == b"EFI PART":
        raise ValueError("partitioned images cannot be expanded as data tracks")
    for offset in range(16 * SECTOR, len(header), SECTOR):
        if header[offset+1:offset+6] in (b"BEA01", b"NSR02", b"NSR03", b"TEA01"):
            raise ValueError("UDF or ISO/UDF bridge requires a filesystem rebuild")

    xbox = header[32*SECTOR:33*SECTOR]
    is_xbox = xbox.startswith(XBOX_MAGIC)
    if is_xbox != xbox.endswith(XBOX_MAGIC):
        raise ValueError("incomplete Xbox descriptor")
    if is_xbox:
        root = int.from_bytes(xbox[20:24], "little")
        length = int.from_bytes(xbox[24:28], "little")
        if not root or not length or root*SECTOR + length > sectors*SECTOR:
            raise ValueError("Xbox root directory outside source")

    descriptors = []
    previous = None
    primary = False
    if header[16*SECTOR+1:16*SECTOR+6] == b"CD001":
        for lba in range(16, min(64, sectors)):
            record = header[lba*SECTOR:(lba+1)*SECTOR]
            if record[1:7] != b"CD001\x01":
                raise ValueError("invalid ISO9660 descriptor sequence")
            kind = record[0]
            if kind == 255:
                if not primary or previous <= lba:
                    raise ValueError("missing or truncated primary volume")
                break
            if kind == 0:
                continue
            if kind not in (1, 2):
                raise ValueError("unsupported ISO9660 descriptor")
            if (_both(record[128:132]) != SECTOR or _both(record[120:124]) != 1
                    or _both(record[124:128]) != 1):
                raise ValueError("expected a single ISO9660 volume with 2048-byte blocks")
            count = _both(record[80:88])
            if count > sectors or (previous is not None and count != previous):
                raise ValueError("inconsistent ISO9660 volume length")
            previous = count
            primary |= kind == 1
            descriptors.append(lba)
        else:
            raise ValueError("missing ISO9660 terminator in the supported descriptor window")
    elif not is_xbox:
        raise ValueError("unsupported optical image")
    return {"format": "xiso" if is_xbox else "iso9660", "descriptor_lbas": descriptors,
            "source_volume_sectors": previous}


def _sparse(output: BinaryIO) -> None:
    """Enable NTFS sparse allocation before any file extension. POSIX uses holes directly."""
    if os.name != "nt":
        return
    import ctypes
    import msvcrt
    from ctypes import wintypes

    control = ctypes.WinDLL("kernel32", use_last_error=True).DeviceIoControl
    control.argtypes = [wintypes.HANDLE, wintypes.DWORD, wintypes.LPVOID, wintypes.DWORD,
                        wintypes.LPVOID, wintypes.DWORD, ctypes.POINTER(wintypes.DWORD),
                        wintypes.LPVOID]
    control.restype = wintypes.BOOL
    returned = wintypes.DWORD()
    handle = msvcrt.get_osfhandle(output.fileno())
    if not control(handle, 0x000900C4, None, 0, None, 0, ctypes.byref(returned), None):
        raise ctypes.WinError(ctypes.get_last_error())


def _snapshot(stream: BinaryIO) -> os.stat_result:
    """Use sizes from open regular files so all copy bounds refer to the actual inputs."""
    info = os.fstat(stream.fileno())
    if not stat.S_ISREG(info.st_mode):
        raise ValueError("optical inputs must be regular files")
    return info


def _copy(stream: BinaryIO, output: BinaryIO, info: os.stat_result) -> None:
    """Copy bounded chunks while retaining zero-filled holes and detecting changing inputs."""
    stream.seek(0)
    remaining = info.st_size
    while remaining:
        chunk = stream.read(min(remaining, 1024*1024))
        if not chunk:
            raise OSError("short read while expanding image")
        if chunk.count(0) == len(chunk):
            output.seek(len(chunk), os.SEEK_CUR)
        else:
            output.write(chunk)
        remaining -= len(chunk)
    after = _snapshot(stream)
    if after.st_size != info.st_size or after.st_mtime_ns != info.st_mtime_ns:
        raise OSError("input changed while expanding image")


def stream_file(source: Path, destination: Path, size_bytes: int, offset: int | None = None) -> dict:
    """Place a stream in an independent file for installed games with no optical image."""
    target = Path(destination)
    with Path(source).open("rb") as data:
        info = _snapshot(data)
        if offset is None:
            offset = size_bytes - info.st_size
        if not info.st_size or offset < 0 or offset + info.st_size > size_bytes or size_bytes >= 1 << 63:
            raise ValueError("payload must fit the requested stream file")
        output = target.open("xb")
        created = os.fstat(output.fileno())
        try:
            with output:
                _sparse(output)
                output.seek(size_bytes - 1)
                output.write(b"\0")
                output.seek(offset)
                _copy(data, output, info)
                output.flush()
                os.fsync(output.fileno())
                if os.fstat(output.fileno()).st_size != size_bytes:
                    raise OSError("incorrect stream file size")
        except BaseException:
            if target.exists() and os.path.samestat(created, target.lstat()):
                target.unlink()
            raise
    return dict(format="stream", size_bytes=size_bytes, payload_offset=offset, payload_bytes=info.st_size)


def expand_iso(source: Path, destination: Path, size_bytes: int, payload: Path | None = None) -> dict:
    """Create a larger sparse data track without overwriting any path.

    The payload begins at payload_lba * sector_size and occupies the final whole
    sectors with zero padding after its last byte. Read only payload_bytes there.
    volume_sectors is null when XDVDFS has no ISO9660 volume length to update.
    Supports compact Xbox images and a single ISO9660 volume whose descriptor
    set fits in LBAs 16 through 63. Target capacity is at most 0xffffffff sectors.
    The host file can be larger than the capacity supported by a specific drive.
    """
    if type(size_bytes) is not int or size_bytes % SECTOR or not 0 < size_bytes//SECTOR <= 0xffffffff:
        raise ValueError("target must be an integral number of 2048-byte sectors in uint32 range")
    sectors = size_bytes // SECTOR
    with ExitStack() as inputs:
        image = inputs.enter_context(Path(source).open("rb"))
        original = _snapshot(image)
        if original.st_size % SECTOR or original.st_size >= size_bytes:
            raise ValueError("source must be sector-aligned and smaller than the target")
        layout = _layout(image, original.st_size // SECTOR)
        data = None
        lba = None
        length = 0
        if payload is not None:
            data = inputs.enter_context(Path(payload).open("rb"))
            content = _snapshot(data)
            length = content.st_size
            if not 0 < length <= size_bytes - original.st_size:
                raise ValueError("payload must be non-empty and fit entirely in the extension")
            lba = sectors - (length + SECTOR - 1) // SECTOR

        target = Path(destination)
        output = target.open("xb")
        created = os.fstat(output.fileno())
        try:
            with output:
                _sparse(output)
                # Some Windows CRTs zero-fill an extension made with truncate().
                # Establish EOF with one byte before writing the prefix or the tail.
                output.seek(size_bytes - 1)
                output.write(b"\0")
                output.seek(0)
                _copy(image, output, original)
                field = sectors.to_bytes(4, "little") + sectors.to_bytes(4, "big")
                for descriptor in layout["descriptor_lbas"]:
                    output.seek(descriptor*SECTOR + 80)
                    output.write(field)
                if data is not None:
                    output.seek(lba * SECTOR)
                    _copy(data, output, content)
                output.flush()
                os.fsync(output.fileno())
                if os.fstat(output.fileno()).st_size != size_bytes:
                    raise OSError("incorrect optical output length")
        except BaseException:
            if target.exists() and os.path.samestat(created, target.lstat()):
                target.unlink()
            raise
    return {**layout, "source_bytes": original.st_size, "size_bytes": size_bytes,
            "sector_size": SECTOR, "sectors": sectors,
            "volume_sectors": sectors if layout["descriptor_lbas"] else None,
            "payload_lba": lba, "payload_bytes": length}
