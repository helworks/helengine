namespace helengine.painting {
    /// <summary>Schema-one immutable B+ tree page mapping surface UUIDs to content roots.</summary>
    public sealed class PaintSurfaceMapPage : IDisposable {
        /// <summary>Two little-endian UInt32 values: height and entry count.</summary>
        public const int HeaderBytes = 8;
        /// <summary>One canonical UUID followed by one content SHA-256.</summary>
        public const int EntryBytes = 48;
        /// <summary>Owned validated wire bytes allow individual entries to be read on demand.</summary>
        [NativeOwnedMember] byte[] Payload;
        /// <summary>Leaf pages have height zero. Children are exactly one level lower.</summary>
        public int Height { get; }
        /// <summary>Number of sorted entries on this page.</summary>
        public int Count { get; }

        /// <summary>Decodes one bounded resource; validates strict key order and every content reference.</summary>
        public PaintSurfaceMapPage([NativeNoEscape] PaintResourceBlock block, int maxEntries) {
            if (block == null || block.Kind != PaintResourceKind.SurfaceMapPage || block.Schema != 1 ||
                block.PayloadLength < HeaderBytes || (block.PayloadLength-HeaderBytes)%EntryBytes != 0)
                throw new FormatException("Invalid surface map resource.");
            Count = (block.PayloadLength-HeaderBytes)/EntryBytes;
            if (maxEntries < 2 || Count > maxEntries) throw new FormatException("Surface page exceeds capacity.");
            Payload = block.CopyPayload();
            try {
                uint height = PaintStoreBinary.Read32(Payload,0);
                if (height > int.MaxValue || (height > 0 && Count == 0) || PaintStoreBinary.Read32(Payload,4) != (uint)Count)
                    throw new FormatException("Invalid surface page header.");
                Height = (int)height;
                string previous = null;
                for (int i=0;i<Count;i++) {
                    string key=Key(i);
                    if (!PaintStoreBinary.IsId(key) || (previous != null && PaintStoreBinary.CompareIds(previous,key)>=0) ||
                        Reference(i)==PaintStoreHashBytes.ZeroHash) throw new FormatException("Invalid surface page entry.");
                    previous=key;
                }
            } catch { Dispose(); throw; }
        }
        /// <summary>Returns the surface key or inclusive high key of a child.</summary>
        public string Key(int index) { return PaintStoreBinary.ReadId(Payload,Offset(index)); }
        /// <summary>Returns the surface construction root or child page hash at the given slot.</summary>
        public string Reference(int index) { return PaintStoreHashBytes.Read(Payload,Offset(index)+16); }
        /// <summary>Checks index and lifetime before accessing an encoded entry.</summary>
        int Offset(int index) {
            if (Payload==null) throw new ObjectDisposedException(nameof(PaintSurfaceMapPage));
            if (index<0 || index>=Count) throw new ArgumentOutOfRangeException(nameof(index));
            return HeaderBytes+index*EntryBytes;
        }
        /// <summary>Finds the first key at least as large as the requested UUID; Count means beyond this page.</summary>
        public int LowerBound(string surface) {
            if (!PaintStoreBinary.IsId(surface)) throw new ArgumentException("Invalid surface UUID.");
            int low=0, high=Count;
            while (low<high) {
                int mid=low+(high-low)/2;
                if (PaintStoreBinary.CompareIds(Key(mid),surface)<0) low=mid+1; else high=mid;
            }
            return low;
        }
        /// <summary>Creates the empty document map; only a root leaf can be empty.</summary>
        [NativeOwnedReturn] public static PaintResourceBlock Empty(int maxBytes) {
            byte[] bytes=new byte[HeaderBytes];
            try { return new PaintResourceBlock(PaintResourceKind.SurfaceMapPage,1,bytes,maxBytes); }
            finally { NativeOwnership.Release(ref bytes); }
        }
        /// <summary>Encodes a sorted slice produced by the editor; independently bound the complete resource size.</summary>
        [NativeOwnedReturn] internal static PaintResourceBlock Encode(int height,[NativeNoEscape] string[] keys,[NativeNoEscape] string[] refs,int start,int count,int maxBytes) {
            if (maxBytes < PaintResourceBlock.PrefixLength+HeaderBytes || count>(maxBytes-PaintResourceBlock.PrefixLength-HeaderBytes)/EntryBytes)
                throw new ArgumentException("Surface map exceeds resource byte budget.");
            byte[] bytes=new byte[HeaderBytes+EntryBytes*count];
            try {
                PaintStoreBinary.Write32(bytes,0,(uint)height); PaintStoreBinary.Write32(bytes,4,(uint)count);
                for (int i=0;i<count;i++) {
                    int offset=HeaderBytes+i*EntryBytes;
                    PaintStoreBinary.WriteId(bytes,offset,keys[start+i]); PaintStoreHashBytes.Write(bytes,offset+16,refs[start+i]);
                }
                return new PaintResourceBlock(PaintResourceKind.SurfaceMapPage,1,bytes,maxBytes);
            } finally { NativeOwnership.Release(ref bytes); }
        }
        /// <summary>Evicts only this in-memory page.</summary>
        public void Dispose() { NativeOwnership.Release(ref Payload); }
    }
}
