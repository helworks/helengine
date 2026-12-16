"""Locate the exact BS v2 frame end without mistaking fixed SBS padding for data."""

import struct

# Sony standard VLC code book, packed for count-leading-zeros dispatch.
# Table derived from PCSX-Redux bsdec, Copyright (c) 2026 PCSX-Redux authors.
# See LICENSE-bsdec.txt for the MIT license and attribution.
SUFFIX_BITS = (2, 3, 6, 3, 3, 0, 4, 5, 5, 5, 5, 5)
OFFSETS = (0, 4, 12, 76, 84, 92, 93, 109, 141, 173, 205, 237)
VLC = (0x00a1fe00, 0x00a1fe00, 0x00820001, 0x008203ff, 0x00830002, 0x008303fe, 0x00830801, 0x00830bff, 0x00820401, 0x00820401, 0x008207ff, 0x008207ff, 0x00863401, 0x008637ff, 0x00860006, 0x008603fa, 0x00863001, 0x008633ff, 0x00862c01, 0x00862fff, 0x00860c02, 0x00860ffe, 0x00860403, 0x008607fd, 0x00860005, 0x008603fb, 0x00862801, 0x00862bff, 0x00830003, 0x00830003, 0x00830003, 0x00830003, 0x00830003, 0x00830003, 0x00830003, 0x00830003, 0x008303fd, 0x008303fd, 0x008303fd, 0x008303fd, 0x008303fd, 0x008303fd, 0x008303fd, 0x008303fd, 0x00831001, 0x00831001, 0x00831001, 0x00831001, 0x00831001, 0x00831001, 0x00831001, 0x00831001, 0x008313ff, 0x008313ff, 0x008313ff, 0x008313ff, 0x008313ff, 0x008313ff, 0x008313ff, 0x008313ff, 0x00830c01, 0x00830c01, 0x00830c01, 0x00830c01, 0x00830c01, 0x00830c01, 0x00830c01, 0x00830c01, 0x00830fff, 0x00830fff, 0x00830fff, 0x00830fff, 0x00830fff, 0x00830fff, 0x00830fff, 0x00830fff, 0x00831c01, 0x00831fff, 0x00831801, 0x00831bff, 0x00830402, 0x008307fe, 0x00831401, 0x008317ff, 0x00830802, 0x00830bfe, 0x00832401, 0x008327ff, 0x00830004, 0x008303fc, 0x00832001, 0x008323ff, 0x00c00000, 0x00844001, 0x008443ff, 0x00841402, 0x008417fe, 0x00840007, 0x008403f9, 0x00840803, 0x00840bfd, 0x00840404, 0x008407fc, 0x00843c01, 0x00843fff, 0x00843801, 0x00843bff, 0x00841002, 0x008413fe, 0x0085000b, 0x008503f5, 0x00852002, 0x008523fe, 0x00851003, 0x008513fd, 0x0085000a, 0x008503f6, 0x00850804, 0x00850bfc, 0x00851c02, 0x00851ffe, 0x00855401, 0x008557ff, 0x00855001, 0x008553ff, 0x00850009, 0x008503f7, 0x00854c01, 0x00854fff, 0x00854801, 0x00854bff, 0x00850405, 0x008507fb, 0x00850c03, 0x00850ffd, 0x00850008, 0x008503f8, 0x00851802, 0x00851bfe, 0x00854401, 0x008547ff, 0x00852802, 0x00852bfe, 0x00852402, 0x008527fe, 0x00851403, 0x008517fd, 0x00850c04, 0x00850ffc, 0x00850805, 0x00850bfb, 0x00850407, 0x008507f9, 0x00850406, 0x008507fa, 0x0085000f, 0x008503f1, 0x0085000e, 0x008503f2, 0x0085000d, 0x008503f3, 0x0085000c, 0x008503f4, 0x00856801, 0x00856bff, 0x00856401, 0x008567ff, 0x00856001, 0x008563ff, 0x00855c01, 0x00855fff, 0x00855801, 0x00855bff, 0x0085001f, 0x008503e1, 0x0085001e, 0x008503e2, 0x0085001d, 0x008503e3, 0x0085001c, 0x008503e4, 0x0085001b, 0x008503e5, 0x0085001a, 0x008503e6, 0x00850019, 0x008503e7, 0x00850018, 0x008503e8, 0x00850017, 0x008503e9, 0x00850016, 0x008503ea, 0x00850015, 0x008503eb, 0x00850014, 0x008503ec, 0x00850013, 0x008503ed, 0x00850012, 0x008503ee, 0x00850011, 0x008503ef, 0x00850010, 0x008503f0, 0x00850028, 0x008503d8, 0x00850027, 0x008503d9, 0x00850026, 0x008503da, 0x00850025, 0x008503db, 0x00850024, 0x008503dc, 0x00850023, 0x008503dd, 0x00850022, 0x008503de, 0x00850021, 0x008503df, 0x00850020, 0x008503e0, 0x0085040e, 0x008507f2, 0x0085040d, 0x008507f3, 0x0085040c, 0x008507f4, 0x0085040b, 0x008507f5, 0x0085040a, 0x008507f6, 0x00850409, 0x008507f7, 0x00850408, 0x008507f8, 0x00850412, 0x008507ee, 0x00850411, 0x008507ef, 0x00850410, 0x008507f0, 0x0085040f, 0x008507f1, 0x00851803, 0x00851bfd, 0x00854002, 0x008543fe, 0x00853c02, 0x00853ffe, 0x00853802, 0x00853bfe, 0x00853402, 0x008537fe, 0x00853002, 0x008533fe, 0x00852c02, 0x00852ffe, 0x00857c01, 0x00857fff, 0x00857801, 0x00857bff, 0x00857401, 0x008577ff, 0x00857001, 0x008573ff, 0x00856c01, 0x00856fff, 0x00a0fe00)


def peek(words, position, count):
    """Read MSB-first bits from little-endian 16-bit BS words, with zero lookahead."""
    index, bit = divmod(position, 16)
    window = (words[index] << 32) | (words[index + 1] << 16) | words[index + 2]
    return (window >> (48 - bit - count)) & ((1 << count) - 1)


def compact_frame(data, width, height, normalize_count=False):
    """Validate every block and remove only padding beyond the frame's terminal marker."""
    if len(data) < 10 or len(data) % 2:
        raise ValueError("BS v2 input must contain a complete even-sized frame")
    count, magic, quant, version = struct.unpack_from("<HHHH", data)
    if magic != 0x3800 or version != 2 or not 1 <= quant <= 63 or not count or count % 32:
        raise ValueError("Invalid BS v2 header")
    words = list(struct.unpack(f"<{(len(data) - 8) // 2}H", data[8:])) + [0, 0, 0]
    available = (len(data) - 8) * 8
    position = halfwords = 0
    for _ in range(width // 16 * (height // 16) * 6):
        if position + 10 > available:
            raise ValueError("Truncated BS v2 DC coefficient")
        position += 10
        halfwords += 1
        coefficient = 0
        while True:
            if position + 2 > available:
                raise ValueError("Truncated BS v2 AC coefficients")
            leading = 32 - peek(words, position, 32).bit_length()
            if leading >= len(SUFFIX_BITS):
                raise ValueError("Invalid BS v2 VLC prefix")
            suffix = peek(words, position + leading + 1, SUFFIX_BITS[leading])
            entry = VLC[OFFSETS[leading] + suffix]
            position += leading + 1 + ((entry >> 16) & 31)
            kind = (entry >> 21) & 3
            halfwords += 1
            if kind == 1:
                break
            if kind == 2:
                run = peek(words, position, 16) >> 10
                position += 16
            else:
                run = (entry & 65535) >> 10
            coefficient += run + 1
            if coefficient > 63 or position > available:
                raise ValueError("BS v2 AC coefficient exceeds its block or payload")
    # psxavenc writes the standard 10-bit end marker after all blocks.
    if position + 10 > available or peek(words, position, 10) != 0x1FF:
        raise ValueError("Missing BS v2 terminal marker")
    position += 10
    expected_count = (halfwords + 63) // 64 * 32
    if not normalize_count and expected_count != count:
        raise ValueError("BS v2 run-level count differs from its header")
    end = 8 + (position + 15) // 16 * 2
    if any(data[end:]):
        raise ValueError("Nonzero data follows BS v2 terminal marker")
    return struct.pack("<H", expected_count) + data[2:end]
