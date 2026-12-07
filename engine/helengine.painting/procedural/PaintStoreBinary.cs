namespace helengine.painting {
    /// <summary>Explicit little-endian and canonical UUID conversions shared by procedural codecs.</summary>
    public static class PaintStoreBinary {
        /// <summary>Lowercase hexadecimal digits used for canonical UUID text without separators.</summary>
        const string Hex = "0123456789abcdef";
        /// <summary>Rejects empty identities and noncanonical text without allocating.</summary>
        public static bool IsId(string id) {
            if (id == null || id.Length != 32) return false;
            bool nonzero = false;
            for (int i = 0; i < 32; i++) {
                char c = id[i];
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
                if (c != '0') nonzero = true;
            }
            return nonzero;
        }
        /// <summary>Compares validated canonical identities by byte order without culture or allocation.</summary>
        public static int CompareIds(string left, string right) {
            for (int i = 0; i < 32; i++) { int difference = left[i] - right[i]; if (difference != 0) return difference; }
            return 0;
        }
        /// <summary>Reads four already bounds-checked bytes in wire order.</summary>
        public static uint Read32([NativeNoEscape] byte[] bytes, int offset) {
            return (uint)bytes[offset] | ((uint)bytes[offset + 1] << 8) | ((uint)bytes[offset + 2] << 16) | ((uint)bytes[offset + 3] << 24);
        }
        /// <summary>Writes four already bounds-checked bytes in wire order.</summary>
        public static void Write32([NativeNoEscape] byte[] bytes, int offset, uint value) {
            for (int i = 0; i < 4; i++) bytes[offset + i] = (byte)(value >> (i * 8));
        }
        /// <summary>Reads a nonnegative signed wire sequence, rejecting the unsupported high bit.</summary>
        public static long ReadSequence([NativeNoEscape] byte[] bytes, int offset) {
            if ((bytes[offset + 7] & 128) != 0) throw new FormatException("Paint sequence exceeds signed 64-bit range.");
            return (long)Read32(bytes, offset) | ((long)Read32(bytes, offset + 4) << 32);
        }
        /// <summary>Writes a nonnegative 64-bit logical sequence.</summary>
        public static void WriteSequence([NativeNoEscape] byte[] bytes, int offset, long value) {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            Write32(bytes, offset, (uint)value); Write32(bytes, offset + 4, (uint)(value >> 32));
        }
        /// <summary>Reads sixteen UUID bytes in textual order rather than host Guid layout.</summary>
        public static string ReadId([NativeNoEscape] byte[] bytes, int offset) {
            char[] chars = new char[32];
            try {
                for (int i = 0; i < 16; i++) { chars[i * 2] = Hex[bytes[offset + i] >> 4]; chars[i * 2 + 1] = Hex[bytes[offset + i] & 15]; }
                return CopyCharacters(chars);
            } finally { NativeOwnership.Release(ref chars); }
        }
        /// <summary>Copies borrowed characters into a value string without transferring the native array.</summary>
        static string CopyCharacters([NativeNoEscape] char[] chars) { return new string(chars, 0, chars.Length); }
        /// <summary>Writes a validated UUID as sixteen bytes in text order.</summary>
        public static void WriteId([NativeNoEscape] byte[] bytes, int offset, string id) {
            if (!IsId(id)) throw new ArgumentException("Paint identity must be nonzero lowercase 32-digit hexadecimal.");
            for (int i = 0; i < 16; i++) bytes[offset + i] = (byte)(Nibble(id[i * 2]) * 16 + Nibble(id[i * 2 + 1]));
        }
        /// <summary>Converts one already validated lowercase hexadecimal character.</summary>
        static int Nibble(char value) { return value <= '9' ? value - '0' : value - 'a' + 10; }
    }
}
