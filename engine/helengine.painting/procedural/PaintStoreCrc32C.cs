namespace helengine.painting {
    /// <summary>Portable reflected Castagnoli CRC for framing integrity, not resource identity.</summary>
    public static class PaintStoreCrc32C {
        /// <summary>Computes CRC32C for an explicitly bounded slice without allocating a lookup table.</summary>
        public static uint Compute([NativeNoEscape] byte[] bytes, int offset, int count) {
            if (bytes == null || offset < 0 || count < 0 || offset > bytes.Length || count > bytes.Length - offset) throw new ArgumentOutOfRangeException(nameof(count));
            uint crc = 0xffffffffu;
            for (int i = 0; i < count; i++) {
                crc ^= bytes[offset + i];
                for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0x82f63b78u);
            }
            return ~crc;
        }
    }
}
