namespace helengine.painting {
    /// <summary>Canonical hexadecimal hash encoding for transaction manifests and commit-chain links.</summary>
    public static class PaintStoreHashBytes {
        /// <summary>Lowercase wire alphabet.</summary>
        const string Hex = "0123456789abcdef";
        /// <summary>Canonical absent-chain hash; valid only for the first commit's predecessor.</summary>
        public const string ZeroHash = "0000000000000000000000000000000000000000000000000000000000000000";
        /// <summary>Canonical absent-chain identity; ordinary record identities cannot be zero.</summary>
        public const string ZeroId = "00000000000000000000000000000000";
        /// <summary>Validates a SHA-256 hex value without culture or allocation.</summary>
        public static bool IsHash(string value) {
            if (value == null || value.Length != 64) return false;
            for (int i = 0; i < value.Length; i++) if (!(value[i] >= '0' && value[i] <= '9') && !(value[i] >= 'a' && value[i] <= 'f')) return false;
            return true;
        }
        /// <summary>Writes an already bounded destination with 32 canonical hash bytes.</summary>
        public static void Write([NativeNoEscape] byte[] bytes, int offset, string value) {
            if (!IsHash(value)) throw new ArgumentException("Invalid paint SHA-256.");
            for (int i = 0; i < 32; i++) bytes[offset + i] = (byte)(Nibble(value[i * 2]) * 16 + Nibble(value[i * 2 + 1]));
        }
        /// <summary>Reads 32 hash bytes from an already validated payload.</summary>
        public static string Read([NativeNoEscape] byte[] bytes, int offset) {
            char[] chars = new char[64];
            try { for (int i = 0; i < 32; i++) { chars[i * 2] = Hex[bytes[offset + i] >> 4]; chars[i * 2 + 1] = Hex[bytes[offset + i] & 15]; } return Copy(chars); }
            finally { NativeOwnership.Release(ref chars); }
        }
        /// <summary>Converts a borrowed character buffer into value text under the native ownership contract.</summary>
        static string Copy([NativeNoEscape] char[] chars) { return new string(chars, 0, chars.Length); }
        /// <summary>Converts an already validated hexadecimal digit.</summary>
        static int Nibble(char value) { return value <= '9' ? value - '0' : value - 'a' + 10; }
    }
}
