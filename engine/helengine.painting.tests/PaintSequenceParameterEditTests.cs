namespace helengine.painting.tests {
    /// <summary>Exercises real path copying with a test resource repository and explicit staging backpressure.</summary>
    public sealed class PaintSequenceParameterEditTests {
        /// <summary>Original immutable resource reference.</summary>
        const string A="1111111111111111111111111111111111111111111111111111111111111111";
        /// <summary>New parameter reference.</summary>
        const string B="2222222222222222222222222222222222222222222222222222222222222222";
        /// <summary>Conceptual stroke being edited.</summary>
        const string Stroke="11111111111111111111111111111111";
        /// <summary>Another conceptual stroke, to exercise stale selection rejection.</summary>
        const string Other="22222222222222222222222222222222";
        /// <summary>Changing an old parameter creates only its operation and path, preserving sibling pages and original order.</summary>
        [Fact] public void OldOperationEditSharesSamplesAndUnchangedSubtrees() {
            using var operation=new PaintOperationRevision(Stroke,PaintOperationKind.Eraser,A,A,A,A,A,42);
            using var old=operation.ToResource(1024);
            using var left=new PaintSequenceNode(0,new[]{old.Id,old.Id},new long[]{1,1},8);using var leftBytes=left.ToResource(1024);
            using var right=new PaintSequenceNode(0,new[]{old.Id},new long[]{1},8);using var rightBytes=right.ToResource(1024);
            using var root=new PaintSequenceNode(1,new[]{leftBytes.Id,rightBytes.Id},new long[]{2,1},8);using var rootBytes=root.ToResource(1024);
            using var edit=new PaintSequenceParameterEdit(rootBytes.Id,1,Stroke,B,4,8,1024,65536);
            Assert.Equal(rootBytes.Id,edit.RequestedResourceId); edit.Supply(rootBytes);
            Assert.Equal(leftBytes.Id,edit.RequestedResourceId); edit.Supply(leftBytes);
            Assert.Equal(old.Id,edit.RequestedResourceId); edit.Supply(old);
            Assert.Equal(2,edit.ResidentPageCount);Assert.True(edit.HasPendingResource);
            using var replacement=PaintOperationRevision.FromResource(edit.GetPendingResource());
            Assert.Equal(old.Id, left.GetReference(1));Assert.Equal(A,replacement.Samples);Assert.Equal(B,replacement.Parameters);Assert.Equal(PaintOperationKind.Eraser,replacement.Kind);Assert.Equal(42UL,replacement.Seed);
            string changedOperation=edit.GetPendingResource().Id;edit.AcknowledgeStaged(changedOperation);
            using var changedLeaf=PaintSequenceNode.FromResource(edit.GetPendingResource(),8);
            Assert.Equal(old.Id,changedLeaf.GetReference(0));Assert.Equal(changedOperation,changedLeaf.GetReference(1));
            string changedLeafId=edit.GetPendingResource().Id;edit.AcknowledgeStaged(changedLeafId);
            using var changedRoot=PaintSequenceNode.FromResource(edit.GetPendingResource(),8);
            Assert.Equal(changedLeafId,changedRoot.GetReference(0));Assert.Equal(rightBytes.Id,changedRoot.GetReference(1));Assert.Equal(3,changedRoot.OperationCount);
            string changedRootId=edit.GetPendingResource().Id;Assert.False(edit.IsComplete);edit.AcknowledgeStaged(changedRootId);
            Assert.True(edit.IsComplete);Assert.Equal(changedRootId,edit.ResultRoot);Assert.Equal(0,edit.ResidentPageCount);Assert.NotEqual(rootBytes.Id,edit.ResultRoot);
            Assert.Equal(leftBytes.Id,root.GetReference(0));Assert.Equal(A,operation.Parameters);
        }
        /// <summary>A stale ordinal cannot edit an unrelated stroke, and failure exposes no staged replacement.</summary>
        [Fact] public void WrongStrokeAndWrongResourceNeverStageChanges() {
            using var operation=new PaintOperationRevision(Other,PaintOperationKind.Brush,A,A,A,A,A,0);using var resource=operation.ToResource(1024);
            using var leaf=new PaintSequenceNode(0,new[]{resource.Id},new long[]{1},8);using var bytes=leaf.ToResource(1024);
            using var edit=new PaintSequenceParameterEdit(bytes.Id,0,Stroke,B,4,8,1024,65536);
            Assert.Throws<FormatException>(()=>edit.Supply(resource));Assert.Equal(bytes.Id,edit.RequestedResourceId);
            edit.Supply(bytes);Assert.Throws<FormatException>(()=>edit.Supply(resource));Assert.False(edit.HasPendingResource);Assert.False(edit.IsComplete);
        }
        /// <summary>Unacknowledged resources remain available for retry and cannot be replaced by unrelated input.</summary>
        [Fact] public void StagingBackpressureRetainsExactOutput() {
            using var operation=new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,A,0);using var resource=operation.ToResource(1024);
            using var leaf=new PaintSequenceNode(0,new[]{resource.Id},new long[]{1},8);using var bytes=leaf.ToResource(1024);
            using var edit=new PaintSequenceParameterEdit(bytes.Id,0,Stroke,B,4,8,1024,65536);edit.Supply(bytes);edit.Supply(resource);
            string pending=edit.GetPendingResource().Id;
            Assert.Throws<InvalidOperationException>(()=>edit.Supply(bytes));Assert.Throws<ArgumentException>(()=>edit.AcknowledgeStaged(A));
            Assert.Equal(pending,edit.GetPendingResource().Id);Assert.Throws<InvalidOperationException>(()=>edit.ResultRoot);
            edit.AcknowledgeStaged(pending);edit.AcknowledgeStaged(edit.GetPendingResource().Id);Assert.True(edit.IsComplete);
        }
        /// <summary>More than the old hundred-action boundary still requires only the selected ancestor path.</summary>
        [Fact] public void EditsBeyondHundredActionsWithoutLoadingWholeHistory() {
            using var operation=new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,A,0);using var original=operation.ToResource(1024);
            using var leaf=new PaintSequenceNode(0,Enumerable.Repeat(original.Id,8).ToArray(),Enumerable.Repeat(1L,8).ToArray(),8);using var leafResource=leaf.ToResource(1024);
            using var middle=new PaintSequenceNode(1,Enumerable.Repeat(leafResource.Id,8).ToArray(),Enumerable.Repeat(8L,8).ToArray(),8);using var middleResource=middle.ToResource(1024);
            using var root=new PaintSequenceNode(2,Enumerable.Repeat(middleResource.Id,8).ToArray(),Enumerable.Repeat(64L,8).ToArray(),8);using var rootResource=root.ToResource(1024);
            byte[] oldBytes=rootResource.Encode(1024);
            using var edit=new PaintSequenceParameterEdit(rootResource.Id,257,Stroke,B,3,8,1024,65536);
            edit.Supply(rootResource);edit.Supply(middleResource);edit.Supply(leafResource);edit.Supply(original);
            Assert.Equal(3,edit.ResidentPageCount);
            string changedOperation=edit.GetPendingResource().Id;edit.AcknowledgeStaged(changedOperation);
            using var changedLeaf=PaintSequenceNode.FromResource(edit.GetPendingResource(),8);
            for(int i=0;i<8;i++) Assert.Equal(i==1?changedOperation:original.Id,changedLeaf.GetReference(i));
            string changedLeafId=edit.GetPendingResource().Id;edit.AcknowledgeStaged(changedLeafId);
            using var changedMiddle=PaintSequenceNode.FromResource(edit.GetPendingResource(),8);
            for(int i=0;i<8;i++) Assert.Equal(i==0?changedLeafId:leafResource.Id,changedMiddle.GetReference(i));
            string changedMiddleId=edit.GetPendingResource().Id;edit.AcknowledgeStaged(changedMiddleId);
            using var changedRoot=PaintSequenceNode.FromResource(edit.GetPendingResource(),8);
            for(int i=0;i<8;i++) Assert.Equal(i==4?changedMiddleId:middleResource.Id,changedRoot.GetReference(i));
            Assert.Equal(512,changedRoot.OperationCount);edit.AcknowledgeStaged(edit.GetPendingResource().Id);
            Assert.Equal(oldBytes,rootResource.Encode(1024));Assert.True(edit.IsComplete);
        }
        /// <summary>Malformed child claims and invalid positions fail before resident state advances.</summary>
        [Fact] public void InvalidChildCountsAndPositionsCannotPublishAResult() {
            using var operation=new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,A,0);using var original=operation.ToResource(1024);
            using var leaf=new PaintSequenceNode(0,new[]{original.Id},new long[]{1},8);using var leafResource=leaf.ToResource(1024);
            using var invalid=new PaintSequenceNode(1,new[]{leafResource.Id},new long[]{2},8);using var invalidResource=invalid.ToResource(1024);
            using var edit=new PaintSequenceParameterEdit(invalidResource.Id,0,Stroke,B,3,8,1024,65536);edit.Supply(invalidResource);
            Assert.Throws<FormatException>(()=>edit.Supply(leafResource));Assert.Equal(1,edit.ResidentPageCount);Assert.False(edit.HasPendingResource);Assert.False(edit.IsComplete);
            using var outside=new PaintSequenceParameterEdit(leafResource.Id,1,Stroke,B,3,8,1024,65536);
            Assert.Throws<FormatException>(()=>outside.Supply(leafResource));Assert.Equal(0,outside.ResidentPageCount);Assert.False(outside.IsComplete);
        }
        /// <summary>Policy refuses excessive depth/bytes before accumulating paths; unchanged parameters do not emit resources.</summary>
        [Fact] public void EnforcesBudgetsAndNoOpSharesOriginalRoot() {
            Assert.Throws<ArgumentException>(()=>new PaintSequenceParameterEdit(A,0,Stroke,B,4,8,1024,1));
            using var operation=new PaintOperationRevision(Stroke,PaintOperationKind.Brush,A,A,A,A,A,0);using var resource=operation.ToResource(1024);
            using var leaf=new PaintSequenceNode(0,new[]{resource.Id},new long[]{1},8);using var bytes=leaf.ToResource(1024);
            using var deep=new PaintSequenceNode(3,new[]{bytes.Id},new long[]{1},8);using var deepBytes=deep.ToResource(1024);
            using var limited=new PaintSequenceParameterEdit(deepBytes.Id,0,Stroke,B,2,8,1024,65536);Assert.Throws<FormatException>(()=>limited.Supply(deepBytes));Assert.Equal(0,limited.ResidentPageCount);
            using var edit=new PaintSequenceParameterEdit(bytes.Id,0,Stroke,A,4,8,1024,65536);edit.Supply(bytes);edit.Supply(resource);
            Assert.True(edit.IsComplete);Assert.False(edit.HasPendingResource);Assert.Equal(bytes.Id,edit.ResultRoot);Assert.Equal(0,edit.ResidentPageCount);
        }
    }
}

