namespace helengine.painting.tests {
    /// <summary>Checks bounded index-page building without requiring a whole-history dictionary.</summary>
    public sealed class PaintStoreIndexTests {
        /// <summary>Out-of-order additions remain searchable and a full page cannot silently evict entries.</summary>
        [Fact] public void PageSaturatesAndRejectsConflictingIdentity() {
            using var page = new PaintStoreIndexPage(2);
            Assert.True(page.TryAdd("00000000000000000000000000000003", 64, 100, 3));
            Assert.True(page.TryAdd("00000000000000000000000000000001", 164, 101, 1));
            Assert.False(page.TryAdd("00000000000000000000000000000002", 265, 102, 2));
            Assert.Equal(164, page.GetOffset(page.Find("00000000000000000000000000000001")));
            Assert.Equal(-1, page.Find("00000000000000000000000000000002"));
            Assert.Throws<InvalidOperationException>(() => page.TryAdd("00000000000000000000000000000001", 165, 101, 1));
            Assert.Equal(2, page.Count);
        }
        /// <summary>Serialization does not change locations; corruption is rejected before returning an index.</summary>
        [Fact] public void EncodedPageRoundTripsAndCorruptionFails() {
            using var page = new PaintStoreIndexPage(2);
            page.TryAdd("00000000000000000000000000000001", 64, 93, 1);
            byte[] bytes = page.Encode();
            using var decoded = PaintStoreIndexPage.Decode(bytes, 2);
            Assert.Equal(64, decoded.GetOffset(0)); Assert.Equal(93, decoded.GetLength(0));
            Assert.Throws<FormatException>(() => PaintStoreIndexPage.Decode(bytes, 0));
            bytes[24] ^= 1;
            Assert.Throws<FormatException>(() => PaintStoreIndexPage.Decode(bytes, 2));
        }
        /// <summary>A cached offset is a hint; a referenced record still needs identity/integrity validation.</summary>
        [Fact] public void PageRejectsOffsetsBeforeTheFileHeaderAndOverflow() {
            using var page = new PaintStoreIndexPage(2);
            Assert.Throws<ArgumentException>(() => page.TryAdd("00000000000000000000000000000001", 63, 93, 1));
            Assert.Throws<ArgumentException>(() => page.TryAdd("00000000000000000000000000000001", long.MaxValue, 93, 1));
        }
    }
}
