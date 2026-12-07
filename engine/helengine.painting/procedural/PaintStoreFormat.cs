namespace helengine.painting {
    /// <summary>Version-one envelopes with explicit bounds, CRC32C and no authoritative mutable offsets.</summary>
    public static class PaintStoreFormat {
        /// <summary>Fixed file header length including its CRC.</summary>
        public const int FileHeaderBytes = 64;
        /// <summary>Fixed record header bytes including the CRC but excluding dependencies.</summary>
        public const int MinimumHeaderBytes = 80;
        /// <summary>CRC plus eight-byte closing delimiter.</summary>
        public const int TrailerBytes = 12;
        /// <summary>ASCII header marker.</summary>
        const string FileMagic = "HPAINT01";
        /// <summary>ASCII record marker.</summary>
        const string RecordMagic = "HPREC001";
        /// <summary>ASCII trailer marker, never interpreted without validated record length.</summary>
        const string EndMagic = "HPRDONE1";

        /// <summary>Creates an immutable v1 file header with no optional features enabled.</summary>
        [NativeOwnedReturn] public static byte[] EncodeHeader(string fileId) {
            if (!PaintStoreBinary.IsId(fileId)) throw new ArgumentException("Invalid paint file identity.");
            byte[] bytes = new byte[FileHeaderBytes];
            WriteMagic(bytes, 0, FileMagic); bytes[8] = 1;
            PaintStoreBinary.Write32(bytes, 12, FileHeaderBytes); PaintStoreBinary.WriteId(bytes, 16, fileId);
            PaintStoreBinary.Write32(bytes, 60, PaintStoreCrc32C.Compute(bytes, 0, 60)); return bytes;
        }
        /// <summary>Validates a header before exposing its identity; available may include later records.</summary>
        [NativeOwnedReturn] public static PaintStoreReadResult DecodeHeader([NativeNoEscape] byte[] bytes, int offset, int available) {
            CheckSlice(bytes, offset, available);
            if (available < FileHeaderBytes) return Outcome(PaintStoreReadStatus.Incomplete);
            if (!Matches(bytes, offset, FileMagic) || PaintStoreBinary.Read32(bytes, offset + 60) != PaintStoreCrc32C.Compute(bytes, offset, 60)) return Outcome(PaintStoreReadStatus.Invalid);
            if (bytes[offset + 8] != 1 || bytes[offset + 9] != 0 || bytes[offset + 10] != 0 || bytes[offset + 11] != 0 || PaintStoreBinary.Read32(bytes, offset + 12) != FileHeaderBytes) return Outcome(PaintStoreReadStatus.Unsupported);
            for (int i = 32; i < 60; i++) if (bytes[offset + i] != 0) return Outcome(PaintStoreReadStatus.Unsupported);
            string id = PaintStoreBinary.ReadId(bytes, offset + 16);
            if (!PaintStoreBinary.IsId(id)) return Outcome(PaintStoreReadStatus.Invalid);
            return new PaintStoreReadResult(PaintStoreReadStatus.Complete, FileHeaderBytes, id, null);
        }
        /// <summary>Encodes one mandatory frame under a caller-chosen maximum encoded record size.</summary>
        [NativeOwnedReturn] public static byte[] EncodeRecord([NativeNoEscape] PaintStoreRecord record, int maximumRecordBytes) {
            CheckLimit(maximumRecordBytes);
            if (record == null) throw new ArgumentNullException(nameof(record));
            long headerLength = MinimumHeaderBytes + (long)record.DependencyCount * 16;
            long total = headerLength + record.PayloadLength + TrailerBytes;
            if (total > maximumRecordBytes) throw new ArgumentOutOfRangeException(nameof(maximumRecordBytes));
            int header = (int)headerLength; byte[] bytes = new byte[(int)total];
            WriteMagic(bytes, 0, RecordMagic); bytes[8] = 1; bytes[10] = (byte)record.Kind;
            PaintStoreBinary.Write32(bytes, 12, record.Kind == PaintStoreRecordKind.Index || record.Kind == PaintStoreRecordKind.IndexAnchor ? 0u : 1u); PaintStoreBinary.Write32(bytes, 16, (uint)header);
            PaintStoreBinary.Write32(bytes, 20, (uint)record.PayloadLength); PaintStoreBinary.WriteSequence(bytes, 24, record.LogicalSequence);
            PaintStoreBinary.WriteId(bytes, 32, record.RecordId); PaintStoreBinary.WriteId(bytes, 48, record.TransactionId);
            PaintStoreBinary.Write32(bytes, 64, (uint)record.DependencyCount);
            for (int i = 0; i < record.DependencyCount; i++) PaintStoreBinary.WriteId(bytes, 76 + i * 16, record.GetDependency(i));
            PaintStoreBinary.Write32(bytes, header - 4, PaintStoreCrc32C.Compute(bytes, 0, header - 4));
            record.CopyPayloadTo(bytes, header);
            int end = header + record.PayloadLength;
            PaintStoreBinary.Write32(bytes, end, PaintStoreCrc32C.Compute(bytes, 0, end)); WriteMagic(bytes, end + 4, EndMagic);
            return bytes;
        }
        /// <summary>Validates untrusted frame lengths before allocating; never consumes bytes on failure.</summary>
        [NativeOwnedReturn] public static PaintStoreReadResult DecodeRecord([NativeNoEscape] byte[] bytes, int offset, int available, int maximumRecordBytes) {
            CheckSlice(bytes, offset, available); CheckLimit(maximumRecordBytes);
            if (available < MinimumHeaderBytes) return Outcome(PaintStoreReadStatus.Incomplete);
            if (!Matches(bytes, offset, RecordMagic)) return Outcome(PaintStoreReadStatus.Invalid);
            long header = PaintStoreBinary.Read32(bytes, offset + 16), payload = PaintStoreBinary.Read32(bytes, offset + 20);
            long dependencies = PaintStoreBinary.Read32(bytes, offset + 64);
            long total = header + payload + TrailerBytes;
            if (header != MinimumHeaderBytes + dependencies * 16 || total > maximumRecordBytes) return Outcome(PaintStoreReadStatus.Invalid);
            if (available < header) return Outcome(PaintStoreReadStatus.Incomplete);
            int h = (int)header;
            if (PaintStoreBinary.Read32(bytes, offset + h - 4) != PaintStoreCrc32C.Compute(bytes, offset, h - 4)) return Outcome(PaintStoreReadStatus.Invalid);

            if (bytes[offset + 8] != 1 || bytes[offset + 9] != 0) return Outcome(PaintStoreReadStatus.Unsupported);
            uint flags = PaintStoreBinary.Read32(bytes, offset + 12);
            if ((flags & ~1u) != 0) return Outcome(PaintStoreReadStatus.Unsupported);
            for (int i = 68; i < 76; i++) if (bytes[offset + i] != 0) return Outcome(PaintStoreReadStatus.Unsupported);
            int kind = bytes[offset + 10] | (bytes[offset + 11] << 8);
            if (available < total) return Outcome(PaintStoreReadStatus.Incomplete);
            int end = offset + h + (int)payload;
            if (!Matches(bytes, end + 4, EndMagic)) return Outcome(PaintStoreReadStatus.Invalid);
            if (PaintStoreBinary.Read32(bytes, end) != PaintStoreCrc32C.Compute(bytes, offset, h + (int)payload)) {
                if (flags == 0 && (kind == (int)PaintStoreRecordKind.Index || kind == (int)PaintStoreRecordKind.IndexAnchor)) return new PaintStoreReadResult(PaintStoreReadStatus.DiscardedCache, (int)total, null, null);
                return Outcome(PaintStoreReadStatus.Invalid);
            }
            if (kind < 1 || kind > 13) return (flags & 1) != 0 ? Outcome(PaintStoreReadStatus.Unsupported) : new PaintStoreReadResult(PaintStoreReadStatus.Skipped, (int)total, null, null);
            if ((bytes[offset + 31] & 128) != 0) return Outcome(PaintStoreReadStatus.Invalid);
            long sequence = PaintStoreBinary.ReadSequence(bytes, offset + 24);
            string recordId = PaintStoreBinary.ReadId(bytes, offset + 32), transactionId = PaintStoreBinary.ReadId(bytes, offset + 48);
            if (sequence < 1 || !PaintStoreBinary.IsId(recordId) || !PaintStoreBinary.IsId(transactionId)) return Outcome(PaintStoreReadStatus.Invalid);
            string[] ids = new string[(int)dependencies]; byte[] content = null;
            try {
                for (int i = 0; i < ids.Length; i++) {
                    ids[i] = PaintStoreBinary.ReadId(bytes, offset + 76 + i * 16);
                    if (!PaintStoreBinary.IsId(ids[i]) || ids[i] == recordId) return Outcome(PaintStoreReadStatus.Invalid);
                    if (i > 0 && PaintStoreBinary.CompareIds(ids[i - 1], ids[i]) >= 0) return Outcome(PaintStoreReadStatus.Invalid);
                }
                content = new byte[(int)payload]; Array.Copy(bytes, offset + h, content, 0, content.Length);
                return new PaintStoreReadResult(PaintStoreReadStatus.Complete, (int)total, null, new PaintStoreRecord((PaintStoreRecordKind)kind, recordId, transactionId, sequence, ids, content));
            } finally { NativeOwnership.Release(ref ids); NativeOwnership.Release(ref content); }
        }
        /// <summary>Creates an unsuccessful outcome with no consumable offset or record.</summary>
        [NativeOwnedReturn] static PaintStoreReadResult Outcome(PaintStoreReadStatus status) { return new PaintStoreReadResult(status, 0, null, null); }
        /// <summary>Rejects impossible caller limits independently of the encoded payload.</summary>
        static void CheckLimit(int limit) { if (limit < MinimumHeaderBytes + TrailerBytes) throw new ArgumentOutOfRangeException(nameof(limit)); }
        /// <summary>Validates a slice without overflow in offset plus available.</summary>
        static void CheckSlice([NativeNoEscape] byte[] bytes, int offset, int available) {
            if (bytes == null || offset < 0 || available < 0 || offset > bytes.Length || available > bytes.Length - offset) throw new ArgumentOutOfRangeException(nameof(available));
        }
        /// <summary>Checks an eight-byte marker within an already validated slice.</summary>
        static bool Matches([NativeNoEscape] byte[] bytes, int offset, string magic) {
            for (int i = 0; i < 8; i++) if (bytes[offset + i] != magic[i]) return false;
            return true;
        }
        /// <summary>Writes an eight-byte ASCII marker within an allocated envelope.</summary>
        static void WriteMagic([NativeNoEscape] byte[] bytes, int offset, string magic) { for (int i = 0; i < 8; i++) bytes[offset + i] = (byte)magic[i]; }
    }
}
