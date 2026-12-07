namespace helengine.painting {
    /// <summary>Owns an immutable copy of committed painting data for serialization or transfer.</summary>
    public sealed class PaintSnapshot : IDisposable {
        /// <summary>Owned immutable records in original drawing order.</summary>
        [NativeOwnedMember] List<PaintStrokeRecord> Records;
        /// <summary>Owned lease of the immutable paint-only raster preceding these strokes.</summary>
        [NativeOwnedMember] PaintRasterBase Raster;
        /// <summary>Whether this snapshot contains a raster even when all retained strokes are undone.</summary>
        public bool HasRaster{get{return Raster!=null;}}
        /// <summary>Returns an independent lease, never mutable pixel storage.</summary>
        [NativeOwnedReturn] public PaintRasterBase GetRaster(){return Raster==null?null:Raster.Retain();}
        /// <summary>Content identity inside the producing painting session.</summary>
        public long Revision { get; }
        /// <summary>Number of committed records in this snapshot.</summary>
        public int StrokeCount { get { return Records.Count; } }
        /// <summary>Copies the applied history without borrowing its lifetime.</summary>
        public PaintSnapshot([NativeNoEscape] PaintHistory history) {
            if(history==null) throw new ArgumentException("Missing snapshot history");
            Records=new List<PaintStrokeRecord>(history.StrokeCount);
            for(int i=0;i<history.StrokeCount;i++) Records.Add(history.GetStroke(i));
            Revision=history.Revision;Raster=history.GetRaster();
        }
        /// <summary>Returns an independently owned record for callers that outlive this snapshot.</summary>
        [NativeOwnedReturn]
        public PaintStrokeRecord GetStroke(int index) { return Records[index].Copy(); }
        /// <summary>Releases records before deleting their native owning container.</summary>
        public void Dispose() {
            if(Records!=null) for(int i=0;i<Records.Count;i++) Records[i].Dispose();
            NativeOwnership.Release(ref Records);NativeOwnership.DisposeAndRelease(ref Raster);
        }
    }
}
