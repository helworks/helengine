namespace helengine.painting.tests {
    /// <summary>Exercises bounded framing recovery over arbitrarily fragmented reads.</summary>
    public sealed class PaintStoreScannerTests {
        /// <summary>Canonical file and record identity for this fixture.</summary>
        const string Id = "00112233445566778899aabbccddeeff";
        /// <summary>Feeds one byte at a time, catching assumptions about read alignment.</summary>
        [Fact] public void FragmentedReadsProduceTheSameFramesWithinOneBuffer() {
            using var record = new PaintStoreRecord(PaintStoreRecordKind.Edit, Id, Id, 3, Array.Empty<string>(), new byte[] {1,2,3});
            byte[] bytes = PaintStoreFormat.EncodeHeader(Id).Concat(PaintStoreFormat.EncodeRecord(record, 1024)).ToArray();
            using var scanner = new PaintStoreScanner(1024); int frames = 0;
            for (int i = 0; i < bytes.Length; i++) {
                Assert.Equal(1, scanner.Feed(bytes, i, 1));
                if (scanner.HasFrame) {
                    var frame = scanner.GetFrame(); frames++;
                    Assert.Equal(PaintStoreReadStatus.Complete, frame.Status); scanner.ReleaseFrame();
                }
                Assert.InRange(scanner.BufferedBytes, 0, 1024);
            }
            scanner.EndInput(); Assert.Equal(2, frames);
            Assert.False(scanner.HasIncompleteTail); Assert.Equal(bytes.Length, scanner.LastCompleteOffset);
        }
        /// <summary>A complete prefix survives an interrupted final frame; scanner does not call it corruption.</summary>
        [Fact] public void IncompleteTailDoesNotMoveLastCompleteOffset() {
            using var scanner = new PaintStoreScanner(1024);
            byte[] header = PaintStoreFormat.EncodeHeader(Id);
            scanner.Feed(header, 0, header.Length); scanner.ReleaseFrame();
            scanner.Feed(new byte[] {72,80,82}, 0, 3); scanner.EndInput();
            Assert.True(scanner.HasIncompleteTail); Assert.Equal(64, scanner.LastCompleteOffset);
            Assert.False(scanner.HasFailure);
        }
        /// <summary>Corruption cannot be skipped or interpreted as permission to truncate historical data.</summary>
        [Fact] public void CorruptionStopsWithoutResynchronizing() {
            using var scanner = new PaintStoreScanner(1024);
            byte[] header = PaintStoreFormat.EncodeHeader(Id); header[17] ^= 1;
            scanner.Feed(header, 0, header.Length);
            Assert.True(scanner.HasFailure); Assert.Equal(0, scanner.LastCompleteOffset);
            Assert.Throws<InvalidOperationException>(() => scanner.Feed(header, 0, header.Length));
        }
        /// <summary>A corrupt extended header must fail before a missing payload could disguise it as a torn tail.</summary>
        [Fact] public void ExtendedHeaderIsValidatedBeforeWaitingForPayload() {
            using var record = new PaintStoreRecord(PaintStoreRecordKind.Edit, Id, Id, 1,
                new string[] {"11111111111111111111111111111111"}, new byte[100]);
            byte[] bytes = PaintStoreFormat.EncodeRecord(record, 1024); bytes[76] ^= 1;
            using var scanner = new PaintStoreScanner(1024);
            byte[] header = PaintStoreFormat.EncodeHeader(Id); scanner.Feed(header, 0, header.Length);
            scanner.ReleaseFrame();
            Assert.Equal(96, scanner.Feed(bytes, 0, 96)); scanner.EndInput();
            Assert.True(scanner.HasFailure); Assert.False(scanner.HasIncompleteTail);
            Assert.Equal(PaintStoreReadStatus.Invalid, scanner.FailureStatus); Assert.Equal(64, scanner.LastCompleteOffset);
        }

        /// <summary>Damaged optional index payload is reported for rebuilding while later authoritative frames stay readable.</summary>
        [Fact] public void DamagedDerivedIndexDoesNotHideLaterRecords() {
            using var cache = new PaintStoreRecord(PaintStoreRecordKind.Index, Id, Id, 1, Array.Empty<string>(), new byte[] {1});
            byte[] bytes = PaintStoreFormat.EncodeRecord(cache, 1024); bytes[80] ^= 1;
            using var scanner = new PaintStoreScanner(1024);
            byte[] header = PaintStoreFormat.EncodeHeader(Id); scanner.Feed(header, 0, header.Length); scanner.ReleaseFrame();
            scanner.Feed(bytes, 0, bytes.Length); var discarded = scanner.GetFrame();
            Assert.Equal(PaintStoreReadStatus.DiscardedCache, discarded.Status); Assert.False(scanner.HasFailure); scanner.ReleaseFrame();
            using var authored = new PaintStoreRecord(PaintStoreRecordKind.Edit, Id, Id, 2, Array.Empty<string>(), new byte[] {2});
            byte[] next = PaintStoreFormat.EncodeRecord(authored, 1024); scanner.Feed(next, 0, next.Length);
            var frame = scanner.GetFrame(); var decoded = frame.GetRecord(); Assert.Equal(2, decoded.LogicalSequence); scanner.ReleaseFrame();
        }
        /// <summary>Streaming leaves subsequent data with the caller until the current frame is taken.</summary>
        [Fact] public void ConsumerMustReleaseAFrameBeforeFeedingAnother() {
            using var scanner = new PaintStoreScanner(1024);
            byte[] header = PaintStoreFormat.EncodeHeader(Id);
            Assert.Equal(64, scanner.Feed(header.Concat(header).ToArray(), 0, 128));
            Assert.Throws<InvalidOperationException>(() => scanner.Feed(header, 0, header.Length));
            var borrowed = scanner.GetFrame(); Assert.Same(borrowed, scanner.GetFrame());
            Assert.Equal(PaintStoreReadStatus.Complete, borrowed.Status);
            scanner.ReleaseFrame(); Assert.False(scanner.HasFrame); Assert.Equal(0, scanner.BufferedBytes);
            Assert.Throws<InvalidOperationException>(() => scanner.GetFrame());
            Assert.Throws<InvalidOperationException>(() => scanner.ReleaseFrame());
        }
    }
}
