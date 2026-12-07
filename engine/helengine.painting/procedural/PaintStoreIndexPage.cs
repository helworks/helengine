namespace helengine.painting {
    /// <summary>One fixed-capacity sorted index page; callers persist/page it rather than retaining the entire history.</summary>
    public sealed class PaintStoreIndexPage : IDisposable {
        /// <summary>Owned sorted canonical record identities.</summary>
        [NativeOwnedMember] string[] Ids;
        /// <summary>Owned file offsets corresponding to each identity.</summary>
        [NativeOwnedMember] long[] Offsets;
        /// <summary>Owned validated encoded frame lengths.</summary>
        [NativeOwnedMember] int[] Lengths;
        /// <summary>Owned logical event sequences independent of offsets.</summary>
        [NativeOwnedMember] long[] Sequences;
        /// <summary>Constructs a page with a caller-specified positive entry budget.</summary>
        public PaintStoreIndexPage(int capacity) {
            if (capacity < 1 || capacity > (int.MaxValue - 20) / 40) throw new ArgumentOutOfRangeException(nameof(capacity));
            try { Ids = new string[capacity]; Offsets = new long[capacity]; Lengths = new int[capacity]; Sequences = new long[capacity]; }
            catch { Dispose(); throw; }
        }
        /// <summary>Number of resident entries, never greater than capacity.</summary>
        public int Count { get; private set; }
        /// <summary>Maximum number of entries this page can own.</summary>
        public int Capacity { get { CheckAlive(); return Ids.Length; } }
        /// <summary>Finds an identity within this page only; a miss is not proof of absence from the store.</summary>
        public int Find(string id) {
            CheckAlive(); if (!PaintStoreBinary.IsId(id)) throw new ArgumentException("Invalid paint index identity.");
            int low = 0, high = Count - 1;
            while (low <= high) { int mid = low + (high - low) / 2, compare = Compare(Ids[mid], id); if (compare == 0) return mid; if (compare < 0) low = mid + 1; else high = mid - 1; }
            return -1;
        }
        /// <summary>Adds without eviction, or returns false for a full page. Conflicting duplicate identities fail.</summary>
        public bool TryAdd(string id, long offset, int length, long sequence) {
            CheckAlive();
            if (!PaintStoreBinary.IsId(id) || offset < PaintStoreFormat.FileHeaderBytes || length < PaintStoreFormat.MinimumHeaderBytes + PaintStoreFormat.TrailerBytes || sequence < 1 || offset > long.MaxValue - length) throw new ArgumentException("Invalid paint index entry.");
            int found = Find(id);
            if (found >= 0) {
                if (Offsets[found] != offset || Lengths[found] != length || Sequences[found] != sequence) throw new InvalidOperationException("Conflicting paint index identity.");
                return true;
            }
            if (Count == Ids.Length) return false;
            int at = Count;
            while (at > 0 && Compare(Ids[at - 1], id) > 0) { Ids[at] = Ids[at - 1]; Offsets[at] = Offsets[at - 1]; Lengths[at] = Lengths[at - 1]; Sequences[at] = Sequences[at - 1]; at--; }
            Ids[at] = id; Offsets[at] = offset; Lengths[at] = length; Sequences[at] = sequence; Count++; return true;
        }
        /// <summary>Gets the hinted offset; readers must revalidate record identity and integrity at that offset.</summary>
        public long GetOffset(int index) { CheckIndex(index); return Offsets[index]; }
        /// <summary>Gets the encoded frame length used to bound a subsequent range read.</summary>
        public int GetLength(int index) { CheckIndex(index); return Lengths[index]; }
        /// <summary>Gets the event's logical order independently of physical location.</summary>
        public long GetSequence(int index) { CheckIndex(index); return Sequences[index]; }
        /// <summary>Gets the immutable record identity at an entry.</summary>
        public string GetId(int index) { CheckIndex(index); return Ids[index]; }
        /// <summary>Encodes a bounded page payload; the outer store frame supplies its transaction identity.</summary>
        [NativeOwnedReturn] public byte[] Encode() {
            CheckAlive(); byte[] bytes = new byte[20 + Count * 40];
            string magic = "HPIX0001"; for (int i = 0; i < 8; i++) bytes[i] = (byte)magic[i];
            PaintStoreBinary.Write32(bytes, 8, (uint)Count); PaintStoreBinary.Write32(bytes, 12, 1);
            for (int i = 0; i < Count; i++) {
                int at = 16 + i * 40; PaintStoreBinary.WriteId(bytes, at, Ids[i]); PaintStoreBinary.WriteSequence(bytes, at + 16, Offsets[i]);
                PaintStoreBinary.Write32(bytes, at + 24, (uint)Lengths[i]); PaintStoreBinary.WriteSequence(bytes, at + 28, Sequences[i]);
            }
            PaintStoreBinary.Write32(bytes, bytes.Length - 4, PaintStoreCrc32C.Compute(bytes, 0, bytes.Length - 4)); return bytes;
        }
        /// <summary>Rejects corrupt or oversized pages before allocating entry arrays; no resident store-wide map is built.</summary>
        [NativeOwnedReturn] public static PaintStoreIndexPage Decode([NativeNoEscape] byte[] bytes, int maximumEntries) {
            if (bytes == null || bytes.Length < 20 || maximumEntries < 1) throw new FormatException("Invalid paint index page.");
            string magic = "HPIX0001"; for (int i = 0; i < 8; i++) if (bytes[i] != magic[i]) throw new FormatException("Invalid paint index marker.");
            long count = PaintStoreBinary.Read32(bytes, 8);
            if (count > maximumEntries || 20 + count * 40 != bytes.Length || PaintStoreBinary.Read32(bytes, 12) != 1 || PaintStoreBinary.Read32(bytes, bytes.Length - 4) != PaintStoreCrc32C.Compute(bytes, 0, bytes.Length - 4)) throw new FormatException("Invalid paint index size or checksum.");
            PaintStoreIndexPage page = new PaintStoreIndexPage(Math.Max(1, (int)count));
            try {
                for (int i = 0; i < (int)count; i++) {
                    int at = 16 + i * 40; string id = PaintStoreBinary.ReadId(bytes, at);
                    long offset = PaintStoreBinary.ReadSequence(bytes, at + 16), sequence = PaintStoreBinary.ReadSequence(bytes, at + 28), length = PaintStoreBinary.Read32(bytes, at + 24);
                    if (!PaintStoreBinary.IsId(id) || offset < PaintStoreFormat.FileHeaderBytes || length < 92 || length > int.MaxValue || offset > long.MaxValue - length || sequence < 1 || PaintStoreBinary.Read32(bytes, at + 36) != 0 || i > 0 && Compare(page.Ids[i - 1], id) >= 0) throw new FormatException("Invalid paint index entry.");
                    page.Ids[i] = id; page.Offsets[i] = offset; page.Lengths[i] = (int)length; page.Sequences[i] = sequence; page.Count++;
                }
                return page;
            } catch { NativeOwnership.DisposeAndRelease(ref page); throw; }
        }
        /// <summary>Releases resident metadata without deleting persisted pages or records.</summary>
        public void Dispose() { NativeOwnership.Release(ref Ids); NativeOwnership.Release(ref Offsets); NativeOwnership.Release(ref Lengths); NativeOwnership.Release(ref Sequences); }
        /// <summary>Compares canonical ASCII identities without culture-sensitive ordering.</summary>
        static int Compare(string left, string right) { for (int i = 0; i < 32; i++) { int difference = left[i] - right[i]; if (difference != 0) return difference; } return 0; }
        /// <summary>Rejects disposed pages.</summary>
        void CheckAlive() { if (Ids == null) throw new ObjectDisposedException(nameof(PaintStoreIndexPage)); }
        /// <summary>Rejects entries beyond the populated portion of the page.</summary>
        void CheckIndex(int index) { CheckAlive(); if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index)); }
    }
}
