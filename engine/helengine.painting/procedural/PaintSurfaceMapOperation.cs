namespace helengine.painting {
    /// <summary>Demand-driven lookup or copy-on-write upsert. Callers supply one page or stage one immutable output per step.</summary>
    public sealed class PaintSurfaceMapOperation : IDisposable {
        /// <summary>Original construction root retained for lookup and unchanged updates.</summary>
        readonly string SourceRoot;
        /// <summary>Canonical surface UUID sought by the operation.</summary>
        readonly string Surface;
        /// <summary>New construction root; null selects read-only lookup.</summary>
        readonly string Replacement;
        /// <summary>Maximum entries for incoming and emitted pages.</summary>
        readonly int Capacity;
        /// <summary>Upper bound for each encoded resource including its envelope prefix.</summary>
        readonly int ByteLimit;
        /// <summary>Retained path, bounded in pages by caller policy.</summary>
        [NativeOwnedMember] PaintSurfaceMapPage[] Pages;
        /// <summary>Selected child slot at each level of the current path.</summary>
        [NativeOwnedMember] int[] Slots;
        /// <summary>Scratch high keys for one rewritten page including one overflow entry.</summary>
        [NativeOwnedMember] string[] Keys;
        /// <summary>Scratch content identities aligned with Keys.</summary>
        [NativeOwnedMember] string[] Refs;
        /// <summary>One immutable staged output, borrowed by the caller until acknowledgement.</summary>
        [NativeOwnedMember] PaintResourceBlock Pending;
        /// <summary>Number of resident ancestors during descent or ascent.</summary>
        int Depth;
        /// <summary>Inherited exclusive lower bound of the requested child.</summary>
        string Lower;
        /// <summary>Number of entries in the pending page before splitting.</summary>
        int Used;
        /// <summary>Height of the page being emitted.</summary>
        int Level;
        /// <summary>Length of the first output slice when the page splits.</summary>
        int FirstCount;
        /// <summary>Accepted first half of a split while the second half is staged.</summary>
        string LeftId;
        /// <summary>Resource the caller must resolve next; null during staging or after completion.</summary>
        public string RequestedResourceId { get; private set; }
        /// <summary>True after a lookup or all required page staging has completed.</summary>
        public bool IsComplete { get; private set; }
        /// <summary>Previously mapped surface root, null for absence.</summary>
        public string PreviousSurfaceRoot { get; private set; }
        /// <summary>Result map identity, available only after completion; staging does not publish a version.</summary>
        public string ResultRoot { get; private set; }

        /// <summary>Bounds the path and page sizes independently of document history. Pass null replacement to look up a surface.</summary>
        public PaintSurfaceMapOperation(string root,string surface,string replacement,int maxEntries,int maxLevels,int maxResourceBytes) {
            if (!PaintStoreHashBytes.IsHash(root) || root==PaintStoreHashBytes.ZeroHash || !PaintStoreBinary.IsId(surface) ||
                (replacement!=null && (!PaintStoreHashBytes.IsHash(replacement) || replacement==PaintStoreHashBytes.ZeroHash)) ||
                maxLevels<1 || maxEntries<2 || maxResourceBytes<64 || maxEntries>(maxResourceBytes-64)/48)
                throw new ArgumentException("Invalid surface map request or policy.");
            SourceRoot=root; RequestedResourceId=root; Surface=surface; Replacement=replacement; Capacity=maxEntries; ByteLimit=maxResourceBytes;
            try {
                Pages=new PaintSurfaceMapPage[maxLevels]; Slots=new int[maxLevels];
                if (replacement!=null) { Keys=new string[maxEntries+1]; Refs=new string[maxEntries+1]; }
            } catch { Dispose(); throw; }
        }
        /// <summary>Checks content identity, level and subtree bounds before following any child or modifying the path.</summary>
        public void Supply([NativeNoEscape] PaintResourceBlock block) {
            if (Pages==null || RequestedResourceId==null || block==null || block.Id!=RequestedResourceId)
                throw new ArgumentException("Unexpected surface map resource.");
            int current=Depth;
            Pages[Depth]=new PaintSurfaceMapPage(block,Capacity);
            try {
                PaintSurfaceMapPage page=Pages[Depth];
                if (page.Height>=Pages.Length-Depth) throw new FormatException("Surface map exceeds depth policy.");
                if (Depth>0) {
                    PaintSurfaceMapPage parent=Pages[Depth-1];
                    if (page.Height!=parent.Height-1 || page.Count==0 || page.Key(page.Count-1)!=parent.Key(Slots[Depth-1]) ||
                        (Lower!=null && PaintStoreBinary.CompareIds(page.Key(0),Lower)<=0)) throw new FormatException("Invalid surface map child range.");
                }
                int slot=page.LowerBound(Surface);
                if (page.Height>0 && (slot<page.Count || Replacement!=null)) {
                    if (slot==page.Count) slot--;
                    Slots[Depth]=slot; RequestedResourceId=page.Reference(slot);
                    if (slot>0) Lower=page.Key(slot-1);
                    Depth++; return;
                }
                bool found=slot<page.Count && page.Key(slot)==Surface;
                PreviousSurfaceRoot=found?page.Reference(slot):null;
                if (Replacement==null || PreviousSurfaceRoot==Replacement) { Complete(SourceRoot); return; }
                if (!found && page.Count==Capacity && Depth+1==Pages.Length) {
                    bool grows=true;
                    for (int i=0;i<Depth;i++) if (Pages[i].Count<Capacity) grows=false;
                    if (grows) throw new InvalidOperationException("New map root exceeds depth policy.");
                }
                Rewrite(page,slot,found,Surface,Replacement,null,null);
                RequestedResourceId=null;
            } finally {
                // A descended page remains an ancestor. The leaf (or rejected child) is evicted.
                if (Depth==current) { NativeOwnership.DisposeAndDelete(Pages[current]); Pages[current]=null; }
            }
        }
        /// <summary>Copies a page into bounded scratch, replacing one child or inserting a new leaf entry.</summary>
        void Rewrite([NativeNoEscape] PaintSurfaceMapPage page,int slot,bool replace,string key,string reference,string secondKey,string secondRef) {
            int dest=0;
            for (int i=0;i<=page.Count;i++) {
                if (i==slot) {
                    Keys[dest]=key; Refs[dest++]=reference;
                    if (secondRef!=null) { Keys[dest]=secondKey; Refs[dest++]=secondRef; }
                    if (replace) continue;
                }
                if (i<page.Count) { Keys[dest]=page.Key(i); Refs[dest++]=page.Reference(i); }
            }
            StartOutput(page.Height,dest);
        }
        /// <summary>Emits one full page or the left half of an overflowing page.</summary>
        void StartOutput(int height,int count) {
            Used=count; Level=height; LeftId=null;
            FirstCount=count>Capacity?count/2:count;
            NativeOwnership.DisposeAndRelease(ref Pending);
            Pending=PaintSurfaceMapPage.Encode(height,Keys,Refs,0,FirstCount,ByteLimit);
        }
        /// <summary>Returns the pending page until it is accepted; the client may retry staging the same bytes.</summary>
        [NativeBorrowedReturn] public PaintResourceBlock GetPendingResource() {
            if (Pending==null) throw new InvalidOperationException("No pending map page.");
            return Pending;
        }
        /// <summary>After both halves are accepted, path-copies the parent; a split root grows by one level.</summary>
        public void AcknowledgeStaged(string id) {
            if (Pending==null || id!=Pending.Id) throw new ArgumentException("Incorrect surface page acknowledgement.");
            NativeOwnership.DisposeAndRelease(ref Pending);
            if (FirstCount<Used && LeftId==null) {
                LeftId=id; Pending=PaintSurfaceMapPage.Encode(Level,Keys,Refs,FirstCount,Used-FirstCount,ByteLimit); return;
            }
            string firstKey=Keys[FirstCount-1], firstRef=LeftId??id;
            string secondKey=LeftId==null?null:Keys[Used-1], secondRef=LeftId==null?null:id;
            if (Depth>0) {
                Depth--;
                try { Rewrite(Pages[Depth],Slots[Depth],true,firstKey,firstRef,secondKey,secondRef); }
                finally { NativeOwnership.DisposeAndDelete(Pages[Depth]); Pages[Depth]=null; }
            } else if (secondRef!=null) {
                if (Level+1>=Pages.Length) throw new InvalidOperationException("New map root exceeds depth policy.");
                Keys[0]=firstKey; Refs[0]=firstRef; Keys[1]=secondKey; Refs[1]=secondRef;
                StartOutput(Level+1,2);
            } else Complete(id);
        }
        /// <summary>Exposes the constructed root only after all output has been accepted.</summary>
        void Complete(string root) { ResultRoot=root; RequestedResourceId=null; IsComplete=true; }
        /// <summary>Releases bounded resident pages and scratch without altering any persisted version.</summary>
        public void Dispose() {
            NativeOwnership.DisposeAndRelease(ref Pending); NativeOwnership.DisposeItemsAndRelease(ref Pages);
            NativeOwnership.Release(ref Slots); NativeOwnership.Release(ref Keys); NativeOwnership.Release(ref Refs);
        }
    }
}
