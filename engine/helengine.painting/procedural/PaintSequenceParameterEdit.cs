namespace helengine.painting {
    /// <summary>Incremental path-copying parameter edit; callers resolve one resource and stage one output at a time.</summary>
    public sealed class PaintSequenceParameterEdit : IDisposable {
        /// <summary>Owned bounded ancestor pages; unchanged sibling subtrees are never loaded.</summary>
        [NativeOwnedMember] PaintSequenceNode[] Pages;
        /// <summary>Owned selected child indices for the retained path.</summary>
        [NativeOwnedMember] int[] Indices;
        /// <summary>Owned next immutable resource, retained until explicitly accepted by staging.</summary>
        [NativeOwnedMember] PaintResourceBlock Pending;
        /// <summary>Source sequence identity remains available when the edit is a no-op.</summary>
        readonly string SourceRoot;
        /// <summary>Expected conceptual stroke prevents stale positional selections editing another operation.</summary>
        readonly string StrokeId;
        /// <summary>Replacement parameter content identity; sample and behavior references remain shared.</summary>
        readonly string Parameters;
        /// <summary>Maximum entries in every resident sequence page.</summary>
        readonly int MaximumEntries;
        /// <summary>Maximum complete resource wire bytes, independent of event admission limits.</summary>
        readonly int MaximumResourceBytes;
        /// <summary>Currently retained path length, reduced as parent resources are staged.</summary>
        int Depth;
        /// <summary>Operation position relative to the currently requested subtree.</summary>
        long Position;
        /// <summary>Whether the requested resource is the original operation rather than a sequence page.</summary>
        bool AwaitingOperation;
        /// <summary>New root identity after all outputs have been accepted into staging.</summary>
        string CompletedRoot;
        /// <summary>Creates a bounded edit plan without I/O or mutation; the working budget covers conservative resident payload/path storage.</summary>
        public PaintSequenceParameterEdit(string sourceRoot, long operationIndex, string strokeId, string parameters, int maximumDepth, int maximumEntries, int maximumResourceBytes, long maximumWorkingBytes) {
            if (!ValidReference(sourceRoot) || !ValidReference(parameters) || !PaintStoreBinary.IsId(strokeId) || operationIndex < 0 || maximumDepth < 1 || maximumEntries < 1 || maximumResourceBytes < 248 || maximumEntries > (maximumResourceBytes - 72) / 40) throw new ArgumentException("Invalid sequence edit identity or capacity.");
            long perLevel = 256L * maximumEntries + 256;
            if (maximumDepth > (long.MaxValue - 8L * maximumResourceBytes) / perLevel || maximumWorkingBytes < perLevel * maximumDepth + 8L * maximumResourceBytes) throw new ArgumentException("Sequence edit exceeds its resident working policy.");
            SourceRoot = sourceRoot; StrokeId = strokeId; Parameters = parameters; Position = operationIndex; MaximumEntries = maximumEntries; MaximumResourceBytes = maximumResourceBytes;
            try { Pages = new PaintSequenceNode[maximumDepth]; Indices = new int[maximumDepth]; }
            catch { Dispose(); throw; }
            RequestedResourceId = sourceRoot;
        }
        /// <summary>Next exact resource to resolve asynchronously; null while output is waiting or the edit is complete.</summary>
        public string RequestedResourceId { get; private set; }
        /// <summary>True when immutable output must be accepted before further progress.</summary>
        public bool HasPendingResource { get { CheckAlive(); return Pending != null; } }
        /// <summary>Staging completion only; publication still requires a dependency-closed durable transaction.</summary>
        public bool IsComplete { get; private set; }
        /// <summary>Current bounded path occupancy, unrelated to full document history size.</summary>
        public int ResidentPageCount { get { CheckAlive(); return Depth; } }
        /// <summary>Result construction identity after all output staging; never a durability acknowledgement.</summary>
        public string ResultRoot { get { CheckAlive(); if (!IsComplete) throw new InvalidOperationException("Sequence edit is not staged."); return CompletedRoot; } }
        /// <summary>Borrows the pending output until successful staging acknowledgement or disposal.</summary>
        [NativeBorrowedReturn] public PaintResourceBlock GetPendingResource() { CheckAlive(); if (Pending == null) throw new InvalidOperationException("No sequence edit output."); return Pending; }
        /// <summary>Consumes a resolved immutable resource; incorrect input leaves the current request and source untouched.</summary>
        public void Supply([NativeNoEscape] PaintResourceBlock resource) {
            CheckAlive();
            if (IsComplete || Pending != null || RequestedResourceId == null) throw new InvalidOperationException("Sequence edit is not requesting input.");
            if (resource == null || resource.Id != RequestedResourceId || resource.PayloadLength > MaximumResourceBytes - PaintResourceBlock.PrefixLength) throw new FormatException("Sequence edit resource identity or size mismatch.");
            if (AwaitingOperation) { SupplyOperation(resource); return; }
            PaintSequenceNode node = PaintSequenceNode.FromResource(resource, MaximumEntries);
            try {
                if (Depth >= Pages.Length || node.Height >= Pages.Length - Depth || Position >= node.OperationCount) throw new FormatException("Sequence edit path exceeds depth or operation bounds.");
                if (Depth > 0 && (node.Height != Pages[Depth - 1].Height - 1 || node.OperationCount != Pages[Depth - 1].GetOperationCount(Indices[Depth - 1]))) throw new FormatException("Sequence edit child count or height mismatch.");
                int selected = 0; long relative = Position;
                while (selected < node.Count && relative >= node.GetOperationCount(selected)) { relative -= node.GetOperationCount(selected); selected++; }
                if (selected == node.Count) throw new FormatException("Sequence position is outside its subtree.");
                // Decode into the owning array only after validation; the temporary is never moved through a borrowed native array element.
                Pages[Depth] = PaintSequenceNode.FromResource(resource, MaximumEntries); Indices[Depth] = selected; Depth++;
                Position = relative; AwaitingOperation = node.Height == 0; RequestedResourceId = node.GetReference(selected);
            } finally { NativeOwnership.DisposeAndRelease(ref node); }
        }
        /// <summary>Replaces only parameter identity after verifying the selected conceptual stroke.</summary>
        void SupplyOperation([NativeNoEscape] PaintResourceBlock resource) {
            PaintOperationRevision original = PaintOperationRevision.FromResource(resource); PaintOperationRevision replacement = null;
            try {
                if (original.StrokeId != StrokeId) throw new FormatException("Sequence selection refers to a different stroke.");
                if (original.Parameters == Parameters) { ReleasePath(); CompletedRoot = SourceRoot; RequestedResourceId = null; IsComplete = true; return; }
                replacement = original.WithParameters(Parameters);
                NativeOwnership.DisposeAndRelease(ref Pending); Pending = replacement.ToResource(MaximumResourceBytes); RequestedResourceId = null;
            } finally { NativeOwnership.DisposeAndRelease(ref original); NativeOwnership.DisposeAndRelease(ref replacement); }
        }
        /// <summary>Acknowledges accepted staging, then prepares one copied ancestor; failure keeps the previous output available for retry.</summary>
        public void AcknowledgeStaged(string resourceId) {
            CheckAlive();
            if (Pending == null || Pending.Id != resourceId) throw new ArgumentException("Staging acknowledgement does not match pending resource.");
            if (Depth == 0) { CompletedRoot = Pending.Id; NativeOwnership.DisposeAndRelease(ref Pending); IsComplete = true; return; }
            PaintSequenceNode parent = Pages[Depth - 1];
            PaintSequenceNode changed = parent.Replace(Indices[Depth - 1], Pending.Id, parent.GetOperationCount(Indices[Depth - 1]), MaximumEntries);
            PaintResourceBlock next = null;
            try {
                next = changed.ToResource(MaximumResourceBytes);
                NativeOwnership.DisposeAndRelease(ref Pending); Pending = next; next = null;
                NativeOwnership.DisposeAndDelete(Pages[Depth - 1]); Pages[Depth - 1] = null; Depth--;
            } finally { NativeOwnership.DisposeAndRelease(ref changed); NativeOwnership.DisposeAndRelease(ref next); }
        }
        /// <summary>Releases only resident path objects; every historical resource remains owned by its repository.</summary>
        void ReleasePath() { while (Depth > 0) { Depth--; NativeOwnership.DisposeAndDelete(Pages[Depth]); Pages[Depth] = null; } }
        /// <summary>Requires an explicitly present canonical content address.</summary>
        static bool ValidReference(string value) { return PaintStoreHashBytes.IsHash(value) && value != PaintStoreHashBytes.ZeroHash; }
        /// <summary>Discards this uncommitted edit plan without mutating the source construction.</summary>
        public void Dispose() { ReleasePath(); NativeOwnership.Release(ref Pages); NativeOwnership.Release(ref Indices); NativeOwnership.DisposeAndRelease(ref Pending); }
        /// <summary>Rejects native use after retained path storage has ended its lifetime.</summary>
        void CheckAlive() { if (Pages == null) throw new ObjectDisposedException(nameof(PaintSequenceParameterEdit)); }
    }
}
