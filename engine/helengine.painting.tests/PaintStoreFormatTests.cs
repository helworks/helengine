namespace helengine.painting.tests {
    /// <summary>Tests the untrusted binary boundary without filesystem or graphics dependencies.</summary>
    public sealed class PaintStoreFormatTests {
        /// <summary>Canonical file identity; UUID bytes follow text order rather than Guid memory layout.</summary>
        const string FileId = "00112233445566778899aabbccddeeff";
        /// <summary>Independent transaction identity for framed-record fixtures.</summary>
        const string TransactionId = "ffeeddccbbaa99887766554433221100";

        /// <summary>Detects a wrong polynomial, missing complement or wrong CRC initialization.</summary>
        [Fact] public void CrcMatchesPublishedCastagnoliVector() {
            Assert.Equal(0xe3069283u, PaintStoreCrc32C.Compute(new byte[] {49,50,51,52,53,54,55,56,57}, 0, 9));
            Assert.Equal(0u, PaintStoreCrc32C.Compute(Array.Empty<byte>(), 0, 0));
        }

        /// <summary>The header fixes version, endian order and UUID byte order for future readers.</summary>
        [Fact] public void FileHeaderHasCanonicalBytesAndRejectsCorruption() {
            byte[] bytes = PaintStoreFormat.EncodeHeader(FileId);
            Assert.Equal(64, bytes.Length);
            Assert.Equal(new byte[] {72,80,65,73,78,84,48,49,1,0,0,0,64,0,0,0}, bytes.Take(16).ToArray());
            Assert.Equal(Convert.FromHexString(FileId), bytes.Skip(16).Take(16).ToArray());
            using var valid = PaintStoreFormat.DecodeHeader(bytes, 0, bytes.Length);
            Assert.Equal(PaintStoreReadStatus.Complete, valid.Status);
            Assert.Equal(FileId, valid.FileId);
            for (int i = 0; i < bytes.Length; i++) {
                byte[] corrupt = (byte[])bytes.Clone(); corrupt[i] ^= 1;
                using var result = PaintStoreFormat.DecodeHeader(corrupt, 0, corrupt.Length);
                Assert.NotEqual(PaintStoreReadStatus.Complete, result.Status);
            }
        }

        /// <summary>Every incomplete header stays incomplete rather than publishing default identity.</summary>
        [Fact] public void EveryHeaderTruncationIsIncomplete() {
            byte[] bytes = PaintStoreFormat.EncodeHeader(FileId);
            for (int length = 0; length < bytes.Length; length++) {
                using var result = PaintStoreFormat.DecodeHeader(bytes, 0, length);
                Assert.Equal(PaintStoreReadStatus.Incomplete, result.Status);
            }
        }

        /// <summary>Caller mutation cannot change accepted payload or dependencies, including after encoding.</summary>
        [Fact] public void RecordRetainsOrderDependenciesAndImmutablePayload() {
            byte[] payload = {1,2,3}; string[] dependencies = {TransactionId};
            using var record = new PaintStoreRecord(PaintStoreRecordKind.Edit, FileId, TransactionId, 0x0102030405060708L, dependencies, payload);
            payload[0] = 99; dependencies[0] = FileId;
            byte[] bytes = PaintStoreFormat.EncodeRecord(record, 1024);
            Assert.Equal(new byte[] {8,7,6,5,4,3,2,1}, bytes.Skip(24).Take(8).ToArray());
            Assert.Equal(111, bytes.Length);
            using var result = PaintStoreFormat.DecodeRecord(bytes, 0, bytes.Length, 1024);
            Assert.Equal(PaintStoreReadStatus.Complete, result.Status);
            Assert.Equal(bytes.Length, result.ConsumedBytes);
            var decoded = result.GetRecord();
            Assert.Equal(0x0102030405060708L, decoded.LogicalSequence);
            Assert.Equal(TransactionId, decoded.GetDependency(0));
            Assert.Equal(new byte[] {1,2,3}, decoded.CopyPayload());
            Assert.Equal(bytes, PaintStoreFormat.EncodeRecord(decoded, 1024));
        }

        /// <summary>A torn envelope, payload or trailer cannot be exposed as a complete record.</summary>
        [Fact] public void EveryRecordTruncationIsIncomplete() {
            using var record = Record(7);
            byte[] bytes = PaintStoreFormat.EncodeRecord(record, 1024);
            for (int length = 0; length < bytes.Length; length++) {
                using var result = PaintStoreFormat.DecodeRecord(bytes, 0, length, 1024);
                Assert.Equal(PaintStoreReadStatus.Incomplete, result.Status);
                Assert.Equal(0, result.ConsumedBytes);
            }
        }

        /// <summary>Corruption at every envelope/payload/trailer byte must fail integrity validation.</summary>
        [Fact] public void CorruptionNeverPublishesARecord() {
            using var record = Record(7);
            byte[] bytes = PaintStoreFormat.EncodeRecord(record, 1024);
            for (int i = 0; i < bytes.Length; i++) {
                byte[] corrupt = (byte[])bytes.Clone(); corrupt[i] ^= 1;
                using var result = PaintStoreFormat.DecodeRecord(corrupt, 0, corrupt.Length, 1024);
                Assert.NotEqual(PaintStoreReadStatus.Complete, result.Status);
            }
        }

        /// <summary>The caller controls admission; oversized or malicious lengths never cause allocations.</summary>
        [Fact] public void BoundsAreCheckedBeforePayloadAllocation() {
            using var record = Record(7);
            byte[] bytes = PaintStoreFormat.EncodeRecord(record, 1024);
            Assert.Throws<ArgumentOutOfRangeException>(() => PaintStoreFormat.EncodeRecord(record, 91));
            using var limited = PaintStoreFormat.DecodeRecord(bytes, 0, bytes.Length, 92);
            Assert.Equal(PaintStoreReadStatus.Invalid, limited.Status);
            bytes[20] = 255; bytes[21] = 255; bytes[22] = 255; bytes[23] = 255;
            using var invalid = PaintStoreFormat.DecodeRecord(bytes, 0, bytes.Length, 1024);
            Assert.Equal(PaintStoreReadStatus.Invalid, invalid.Status);
            Assert.Throws<ArgumentOutOfRangeException>(() => PaintStoreFormat.DecodeRecord(bytes, int.MaxValue, 1, 1024));
        }

        /// <summary>Physical concatenation does not rewrite logical event order or eat the next record.</summary>
        [Fact] public void PhysicalOrderIsIndependentOfLogicalOrder() {
            using var third = Record(3); using var first = Record(1); using var second = Record(2);
            byte[] a = PaintStoreFormat.EncodeRecord(third, 1024), b = PaintStoreFormat.EncodeRecord(first, 1024), c = PaintStoreFormat.EncodeRecord(second, 1024);
            byte[] stream = a.Concat(b).Concat(c).ToArray(); int offset = 0;
            foreach (long expected in new long[] {3,1,2}) {
                using var decoded = PaintStoreFormat.DecodeRecord(stream, offset, stream.Length-offset, 1024);
                var item = decoded.GetRecord();
                Assert.Equal(expected, item.LogicalSequence); offset += decoded.ConsumedBytes;
            }
            Assert.Equal(stream.Length, offset);
        }

        /// <summary>Full golden fixtures were independently encoded with Python struct and a reference CRC.</summary>
        [Fact] public void GoldenFramesAreStableAcrossReadersAndWriters() {
            byte[] header = Convert.FromHexString("485041494e543031010000004000000000112233445566778899aabbccddeeff000000000000000000000000000000000000000000000000000000004dab7daa");
            Assert.Equal(header, PaintStoreFormat.EncodeHeader(FileId));
            byte[] bytes = Convert.FromHexString("485052454330303101000500010000005000000001000000070000000000000000112233445566778899aabbccddeeffffeeddccbbaa99887766554433221100000000000000000000000000be5ff7e52ad3d02d0e485052444f4e4531");
            using var record = Record(7); Assert.Equal(bytes, PaintStoreFormat.EncodeRecord(record, 1024));
            using var result = PaintStoreFormat.DecodeRecord(bytes, 0, bytes.Length, 1024);
            var decoded = result.GetRecord(); Assert.Equal(7, decoded.LogicalSequence);
        }

        /// <summary>Unknown required semantics cannot be mistaken for a supported empty operation.</summary>
        [Fact] public void UnknownRequiredKindFailsAndOptionalKindIsSkippable() {
            using var record = Record(7); byte[] bytes = PaintStoreFormat.EncodeRecord(record, 1024);
            bytes[10] = 250; RepairFixtureChecksums(bytes);
            using var required = PaintStoreFormat.DecodeRecord(bytes, 0, bytes.Length, 1024);
            Assert.Equal(PaintStoreReadStatus.Unsupported, required.Status);
            bytes[12] = 0; RepairFixtureChecksums(bytes);
            using var optional = PaintStoreFormat.DecodeRecord(bytes, 0, bytes.Length, 1024);
            Assert.Equal(PaintStoreReadStatus.Skipped, optional.Status); Assert.Equal(bytes.Length, optional.ConsumedBytes);
        }

        /// <summary>Only derived optional index payload damage may be discarded, never authoritative history or uncertain framing.</summary>
        [Theory]
        [InlineData(PaintStoreRecordKind.Index, PaintStoreReadStatus.DiscardedCache)]
        [InlineData(PaintStoreRecordKind.IndexAnchor, PaintStoreReadStatus.DiscardedCache)]
        [InlineData(PaintStoreRecordKind.Version, PaintStoreReadStatus.Invalid)]
        [InlineData(PaintStoreRecordKind.Commit, PaintStoreReadStatus.Invalid)]
        public void CorruptPayloadIsDiscardableOnlyForOptionalIndex(PaintStoreRecordKind kind, PaintStoreReadStatus expected) {
            using var record = new PaintStoreRecord(kind, FileId, TransactionId, 1, Array.Empty<string>(), new byte[] {42});
            byte[] original = PaintStoreFormat.EncodeRecord(record, 1024);
            byte[] payload = (byte[])original.Clone(); payload[80] ^= 1;
            using var result = PaintStoreFormat.DecodeRecord(payload, 0, payload.Length, 1024); Assert.Equal(expected, result.Status);
            byte[] header = (byte[])original.Clone(); header[32] ^= 1;
            using var badHeader = PaintStoreFormat.DecodeRecord(header, 0, header.Length, 1024); Assert.Equal(PaintStoreReadStatus.Invalid, badHeader.Status);
            byte[] trailer = (byte[])original.Clone(); trailer[92] ^= 1;
            using var badTrailer = PaintStoreFormat.DecodeRecord(trailer, 0, trailer.Length, 1024); Assert.Equal(PaintStoreReadStatus.Invalid, badTrailer.Status);
        }
        /// <summary>Sorted dependency sets keep duplicate validation linear in untrusted record size.</summary>
        [Fact] public void DependenciesMustBeCanonicalWithoutChangingCompositionOrder() {
            Assert.Throws<ArgumentException>(() => new PaintStoreRecord(PaintStoreRecordKind.Edit, FileId, TransactionId, 1,
                new string[] {TransactionId, "11111111111111111111111111111111"}, Array.Empty<byte>()));
            Assert.Throws<ArgumentException>(() => new PaintStoreRecord(PaintStoreRecordKind.Edit, FileId, TransactionId, 1,
                new string[] {TransactionId, TransactionId}, Array.Empty<byte>()));
        }

        /// <summary>Recomputes integrity after a deliberate semantic fixture mutation, not expected decode behavior.</summary>
        static void RepairFixtureChecksums(byte[] bytes) {
            uint header = PaintStoreCrc32C.Compute(bytes, 0, 76);
            for (int i = 0; i < 4; i++) bytes[76 + i] = (byte)(header >> (i * 8));
            uint whole = PaintStoreCrc32C.Compute(bytes, 0, 81);
            for (int i = 0; i < 4; i++) bytes[81 + i] = (byte)(whole >> (i * 8));
        }
        /// <summary>Constructs a bounded record with one byte; no expected framing is derived by this helper.</summary>
        static PaintStoreRecord Record(long sequence) {
            return new PaintStoreRecord(PaintStoreRecordKind.Edit, FileId, TransactionId, sequence, Array.Empty<string>(), new byte[] {42});
        }
    }
}
