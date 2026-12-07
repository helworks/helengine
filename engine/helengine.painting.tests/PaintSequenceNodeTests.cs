namespace helengine.painting.tests {
    /// <summary>Ordered immutable pages must share untouched content without sorting composition.</summary>
    public sealed class PaintSequenceNodeTests {
        /// <summary>First operation content address.</summary>
        const string A="1111111111111111111111111111111111111111111111111111111111111111";
        /// <summary>Second operation content address.</summary>
        const string B="2222222222222222222222222222222222222222222222222222222222222222";
        /// <summary>Paint followed by erase remains distinct from erase followed by paint.</summary>
        [Fact] public void CompositionOrderIsExplicitAndRoundTrips() {
            using var forward=new PaintSequenceNode(0,new[]{A,B},new long[]{1,1},8);
            using var reverse=new PaintSequenceNode(0,new[]{B,A},new long[]{1,1},8);
            using var a=forward.ToResource(1024);using var b=reverse.ToResource(1024);
            Assert.NotEqual(a.Id,b.Id);using var decoded=PaintSequenceNode.FromResource(a,8);
            Assert.Equal(A,decoded.GetReference(0));Assert.Equal(B,decoded.GetReference(1));Assert.Equal(2,decoded.OperationCount);
        }
        /// <summary>A replacement changes one path reference while preserving the old immutable page.</summary>
        [Fact] public void ReplacementSharesUntouchedReferencesAndOwnsArrays() {
            string[] refs={A,B};long[] sizes={2,3};using var root=new PaintSequenceNode(1,refs,sizes,8);refs[0]=B;sizes[0]=99;
            using var edited=root.Replace(1,A,4,8);
            Assert.Equal(A,root.GetReference(0));Assert.Equal(B,root.GetReference(1));Assert.Equal(A,edited.GetReference(0));Assert.Equal(5,root.OperationCount);Assert.Equal(6,edited.OperationCount);
            using var before=root.ToResource(1024);using var after=edited.ToResource(1024);Assert.NotEqual(before.Id,after.Id);
        }
        /// <summary>Page capacity, subtree counts and leaf constraints reject corrupt graph metadata.</summary>
        [Fact] public void RejectsInvalidCountsAndUnsupportedPages() {
            Assert.Throws<ArgumentException>(()=>new PaintSequenceNode(0,new[]{A},new long[]{2},8));
            Assert.Throws<ArgumentException>(()=>new PaintSequenceNode(1,new[]{A,B},new[]{long.MaxValue,1L},8));
            Assert.Throws<ArgumentException>(()=>new PaintSequenceNode(1,new[]{A,B},new long[]{1,1},1));
            using var node=new PaintSequenceNode(0,new[]{A,B},new long[]{1,1},8);using var resource=node.ToResource(1024);
            Assert.Throws<FormatException>(()=>PaintSequenceNode.FromResource(resource,1));
            byte[] bytes=resource.CopyPayload();bytes[8]=3;using var bad=new PaintResourceBlock(PaintResourceKind.SequenceNode,1,bytes,1024);
            Assert.Throws<FormatException>(()=>PaintSequenceNode.FromResource(bad,8));
        }
        /// <summary>Loading a child verifies height and count so a cycle cannot descend indefinitely.</summary>
        [Fact] public void ParentChecksResolvedChildHeightCountAndIdentity() {
            using var leaf=new PaintSequenceNode(0,new[]{A},new long[]{1},8);using var resource=leaf.ToResource(1024);
            using var parent=new PaintSequenceNode(1,new[]{resource.Id},new long[]{1},8);
            parent.ValidateChild(0,resource,8); Assert.Throws<FormatException>(()=>parent.ValidateChild(0,resource,0));
            using var wrong=new PaintSequenceNode(0,new[]{B},new long[]{1},8);using var different=wrong.ToResource(1024);
            Assert.Throws<FormatException>(()=>parent.ValidateChild(0,different,8));
            using var invalidHeight=new PaintSequenceNode(2,new[]{resource.Id},new long[]{1},8);
            Assert.Throws<FormatException>(()=>invalidHeight.ValidateChild(0,resource,8));
        }
    }
}

