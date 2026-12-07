namespace helengine.painting.tests {
    /// <summary>Exercises the bounded request/staging protocol with real content-addressed pages.</summary>
    public sealed class PaintSurfaceMapTests {
        /// <summary>Caller-owned durable stand-in; each operation can only request a single explicit page at a time.</summary>
        readonly Dictionary<string,byte[]> Store = new();
        /// <summary>Counts page fetches of the last traversal.</summary>
        int Reads;
        /// <summary>Counts candidate pages of the last upsert.</summary>
        int Writes;
        /// <summary>Uses small pages so splits occur across several levels.</summary>
        const int Capacity=4;
        /// <summary>Fits the bounded test pages with room for their resource prefix.</summary>
        const int Bytes=512;
        /// <summary>Retains one encoded immutable resource for future independent traversals.</summary>
        string Save(PaintResourceBlock b) { Store[b.Id]=b.Encode(Bytes); return b.Id; }
        /// <summary>Resolves requests from bytes and acknowledges outputs by their exact hash.</summary>
        string Run(string root,int key,string value,out string previous) {
            using var op=new PaintSurfaceMapOperation(root,key.ToString("x32"),value,Capacity,16,Bytes);
            Reads=Writes=0;
            while(!op.IsComplete) {
                Assert.InRange(Reads+Writes,0,64);
                if(op.RequestedResourceId!=null) {
                    Reads++;
                    using var page=PaintResourceBlock.Decode(Store[op.RequestedResourceId],Bytes); op.Supply(page);
                } else { Writes++; op.AcknowledgeStaged(Save(op.GetPendingResource())); }
            }
            previous=op.PreviousSurfaceRoot;return op.ResultRoot;
        }
        /// <summary>Unsorted inserts and root splits keep a balanced searchable map; an old leaf update shares all off-path pages.</summary>
        [Fact] public void InsertSplitLookupAndHistoricalReplacement() {
            using var empty=PaintSurfaceMapPage.Empty(Bytes);string root=Save(empty);
            for(int i=0;i<64;i++) {
                int key=(i*37)%64+1;
                root=Run(root,key,key.ToString("x64"),out var old);Assert.Null(old);
            }
            string before=root;
            int levels=0;
            for(int k=1;k<=64;k++) {
                Assert.Equal(root,Run(root,k,null,out var value)); Assert.Equal(k.ToString("x64"),value);
                if(k==1)levels=Reads;
                Assert.Equal(levels,Reads);Assert.Equal(0,Writes);
            }
            Assert.InRange(levels,2,6);
            root=Run(before,23,999.ToString("x64"),out var replaced);
            Assert.Equal(23.ToString("x64"),replaced);Assert.Equal(levels,Writes);Assert.NotEqual(root,before);
            for(int k=1;k<=64;k++) {
                Run(before,k,null,out var old);Run(root,k,null,out var current);
                Assert.Equal(k.ToString("x64"),old);Assert.Equal((k==23?999:k).ToString("x64"),current);
            }
            Assert.Equal(root,Run(root,23,999.ToString("x64"),out _));Assert.Equal(0,Writes);
            Run(root,999,null,out var missing);Assert.Null(missing);
        }
        /// <summary>Unmatched acknowledgements and refused input cannot publish a candidate root.</summary>
        [Fact] public void WrongInputAndAckLeavePendingRequestIntact() {
            using var empty=PaintSurfaceMapPage.Empty(Bytes);
            using var op=new PaintSurfaceMapOperation(empty.Id,1.ToString("x32"),7.ToString("x64"),Capacity,1,Bytes);
            using var other=new PaintResourceBlock(PaintResourceKind.BrushResource,1,new byte[]{1},Bytes);
            Assert.Throws<ArgumentException>(()=>op.Supply(other));Assert.Equal(empty.Id,op.RequestedResourceId);
            op.Supply(empty);Assert.Throws<ArgumentException>(()=>op.AcknowledgeStaged(empty.Id));Assert.Null(op.ResultRoot);
            op.AcknowledgeStaged(op.GetPendingResource().Id);Assert.True(op.IsComplete);
        }
        /// <summary>A rejected split leaves the source root valid and exposes no partial output.</summary>
        [Fact] public void DepthLimitRejectsRootGrowthBeforeStaging() {
            using var empty=PaintSurfaceMapPage.Empty(Bytes);
            string root=Save(empty);
            for(int i=1;i<=Capacity;i++) root=Run(root,i,i.ToString("x64"),out _);
            using var full=PaintResourceBlock.Decode(Store[root],Bytes);
            using var op=new PaintSurfaceMapOperation(root,9.ToString("x32"),9.ToString("x64"),Capacity,1,Bytes);
            Assert.Throws<InvalidOperationException>(()=>op.Supply(full));
            Assert.Throws<InvalidOperationException>(()=>op.GetPendingResource());
            Assert.Equal(root,op.RequestedResourceId);
            Assert.Null(op.ResultRoot);
        }
        /// <summary>Checks height, key uniqueness and subtree fence identity in structurally valid hashed resources.</summary>
        [Fact] public void RejectsCorruptOrderingAndChildFence() {
            using var empty=PaintSurfaceMapPage.Empty(Bytes);var root=Save(empty);
            for(int i=1;i<=6;i++)root=Run(root,i,i.ToString("x64"),out _);
            using var valid=PaintResourceBlock.Decode(Store[root],Bytes);
            byte[] payload=valid.CopyPayload();
            PaintStoreBinary.WriteId(payload,8,3.ToString("x32"));
            using var bad=new PaintResourceBlock(PaintResourceKind.SurfaceMapPage,1,payload,Bytes);
            using var lookup=new PaintSurfaceMapOperation(bad.Id,1.ToString("x32"),null,Capacity,4,Bytes);
            lookup.Supply(bad);
            using var child=PaintResourceBlock.Decode(Store[lookup.RequestedResourceId],Bytes);
            Assert.Throws<FormatException>(()=>lookup.Supply(child)); Assert.Null(lookup.ResultRoot);
            PaintStoreBinary.WriteId(payload,8,6.ToString("x32"));
            using var duplicate=new PaintResourceBlock(PaintResourceKind.SurfaceMapPage,1,payload,Bytes);
            Assert.Throws<FormatException>(()=>new PaintSurfaceMapPage(duplicate,Capacity));
        }
    }
}
