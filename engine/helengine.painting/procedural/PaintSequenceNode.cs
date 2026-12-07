namespace helengine.painting {
    /// <summary>Bounded immutable ordered page referencing operations at height zero or lower sequence pages otherwise.</summary>
    public sealed class PaintSequenceNode : IDisposable {
        /// <summary>Owned references in composition order, never identity-sorted.</summary>
        [NativeOwnedMember] string[] References;
        /// <summary>Owned exact operation counts for navigation into each referenced subtree.</summary>
        [NativeOwnedMember] long[] Counts;
        /// <summary>Copies one bounded page; leaves have unit counts and internal pages have strictly positive subtrees.</summary>
        public PaintSequenceNode(int height, [NativeNoEscape] string[] references, [NativeNoEscape] long[] counts, int maximumEntries) {
            if (height < 0 || maximumEntries < 1 || references == null || counts == null || references.Length != counts.Length || references.Length > maximumEntries || (height > 0 && references.Length == 0)) throw new ArgumentException("Invalid sequence page dimensions.");
            long total = 0;
            for (int i = 0; i < references.Length; i++) {
                if (!PaintStoreHashBytes.IsHash(references[i]) || references[i] == PaintStoreHashBytes.ZeroHash || counts[i] < 1 || (height == 0 && counts[i] != 1) || total > long.MaxValue - counts[i]) throw new ArgumentException("Invalid sequence reference or count.");
                total += counts[i];
            }
            Height = height; OperationCount = total;
            try { References = new string[references.Length]; Array.Copy(references, References, references.Length); Counts = new long[counts.Length]; Array.Copy(counts, Counts, counts.Length); }
            catch { Dispose(); throw; }
        }
        /// <summary>Zero for operation references; children of internal pages must have exactly one lower height.</summary>
        public int Height { get; }
        /// <summary>Total operation count across all children, validated without signed overflow.</summary>
        public long OperationCount { get; }
        /// <summary>Resident page entries, independent of full history size.</summary>
        public int Count { get { CheckAlive(); return References.Length; } }
        /// <summary>Content identity at an explicit composition position.</summary>
        public string GetReference(int index) { CheckAlive(); return References[index]; }
        /// <summary>Number of operations under an explicit composition position.</summary>
        public long GetOperationCount(int index) { CheckAlive(); return Counts[index]; }
        /// <summary>Copies only this bounded path page, preserving every untouched child reference.</summary>
        [NativeOwnedReturn] public PaintSequenceNode Replace(int index, string reference, long count, int maximumEntries) {
            CheckAlive();
            if (index < 0 || index >= References.Length || maximumEntries < References.Length) throw new ArgumentException("Invalid sequence replacement position or policy.");
            string[] references = new string[References.Length]; long[] counts = new long[Counts.Length];
            try {
                Array.Copy(References, references, References.Length); Array.Copy(Counts, counts, Counts.Length); references[index] = reference; counts[index] = count;
                return new PaintSequenceNode(Height, references, counts, maximumEntries);
            } finally { NativeOwnership.Release(ref references); NativeOwnership.Release(ref counts); }
        }
        /// <summary>Encodes height, count, total and ordered hash/count pairs in schema one.</summary>
        [NativeOwnedReturn] public PaintResourceBlock ToResource(int maximumBytes) {
            CheckAlive();
            if (maximumBytes < 72 || References.Length > (maximumBytes - 72) / 40) throw new ArgumentException("Sequence exceeds resource policy.");
            byte[] bytes = new byte[16 + References.Length * 40];
            try {
                PaintStoreBinary.Write32(bytes, 0, (uint)Height); PaintStoreBinary.Write32(bytes, 4, (uint)References.Length); PaintStoreBinary.WriteSequence(bytes, 8, OperationCount);
                for (int i = 0; i < References.Length; i++) { PaintStoreHashBytes.Write(bytes, 16 + i * 40, References[i]); PaintStoreBinary.WriteSequence(bytes, 48 + i * 40, Counts[i]); }
                return new PaintResourceBlock(PaintResourceKind.SequenceNode, 1, bytes, maximumBytes);
            } finally { NativeOwnership.Release(ref bytes); }
        }
        /// <summary>Decodes only one page under caller capacity, without recursively loading children.</summary>
        [NativeOwnedReturn] public static PaintSequenceNode FromResource([NativeNoEscape] PaintResourceBlock resource, int maximumEntries) {
            if (resource == null || resource.Kind != PaintResourceKind.SequenceNode || resource.Schema != 1 || resource.PayloadLength < 16 || maximumEntries < 1 || (resource.PayloadLength - 16) / 40 > maximumEntries) throw new FormatException("Unsupported or oversized sequence page.");
            byte[] bytes = resource.CopyPayload(); string[] references = null; long[] counts = null;
            try {
                uint height = PaintStoreBinary.Read32(bytes, 0), count = PaintStoreBinary.Read32(bytes, 4);
                long total = PaintStoreBinary.ReadSequence(bytes, 8);
                if (height > int.MaxValue || count > maximumEntries || bytes.Length - 16 != (long)count * 40 || (height > 0 && count == 0)) throw new FormatException("Invalid sequence dimensions.");
                references = new string[(int)count]; counts = new long[(int)count]; long actual = 0;
                for (int i = 0; i < (int)count; i++) {
                    references[i] = PaintStoreHashBytes.Read(bytes, 16 + i * 40); counts[i] = PaintStoreBinary.ReadSequence(bytes, 48 + i * 40);
                    if (references[i] == PaintStoreHashBytes.ZeroHash || counts[i] < 1 || (height == 0 && counts[i] != 1) || actual > long.MaxValue - counts[i]) throw new FormatException("Invalid sequence child metadata.");
                    actual += counts[i];
                }
                if (actual != total) throw new FormatException("Sequence total disagrees with children.");
                return new PaintSequenceNode((int)height, references, counts, maximumEntries);
            } finally { NativeOwnership.Release(ref bytes); NativeOwnership.Release(ref references); NativeOwnership.Release(ref counts); }
        }
        /// <summary>Checks a lazily resolved child against this edge before descending; strictly decreasing heights reject cycles.</summary>
        public void ValidateChild(int index, [NativeNoEscape] PaintResourceBlock resource, int maximumEntries) {
            CheckAlive();
            if (Height == 0 || index < 0 || index >= References.Length || resource == null || resource.Id != References[index] || resource.Kind != PaintResourceKind.SequenceNode || resource.Schema != 1 || resource.PayloadLength < 16) throw new FormatException("Sequence child identity or kind mismatch.");
            PaintSequenceNode child = FromResource(resource, maximumEntries);
            try { if (child.Height != Height - 1 || child.OperationCount != Counts[index]) throw new FormatException("Sequence child height or count mismatch."); }
            finally { NativeOwnership.DisposeAndRelease(ref child); }
        }
        /// <summary>Releases this resident page without deleting any shared graph node.</summary>
        public void Dispose() { NativeOwnership.Release(ref References); NativeOwnership.Release(ref Counts); }
        /// <summary>Rejects use after resident buffers have been freed.</summary>
        void CheckAlive() { if (References == null) throw new ObjectDisposedException(nameof(PaintSequenceNode)); }
    }
}

