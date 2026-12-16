namespace helengine.media.windows;
/// <summary>IEEE CRC32 used by HVID headers, packet contents and sparse indexes.</summary>
static class HvidCrc32 {
    /// <summary>Computes zlib-compatible CRC32 over up to two logically consecutive ranges.</summary>
    public static uint Compute(ReadOnlySpan<byte> first,ReadOnlySpan<byte> second=default) {
        uint crc=Update(uint.MaxValue,first);return ~Update(crc,second);
    }
    /// <summary>Extends a non-finalized CRC with the next bytes.</summary>
    static uint Update(uint crc,ReadOnlySpan<byte> bytes) {
        foreach(byte value in bytes) {crc^=value;for(int bit=0;bit<8;bit++) {crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}}
        return crc;
    }
}
