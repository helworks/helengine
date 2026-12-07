namespace helengine.painting {
    /// <summary>Stable v1 wire kinds; values must never be renumbered when new kinds are added.</summary>
    public enum PaintStoreRecordKind {
        /// <summary>A bounded piece of immutable resource bytes.</summary>
        ResourceChunk = 1,
        /// <summary>Typed content hash and ordered resource chunk references.</summary>
        ResourceManifest = 2,
        /// <summary>An immutable sequence or surface-map node.</summary>
        Construction = 3,
        /// <summary>An immutable image version referencing construction roots.</summary>
        Version = 4,
        /// <summary>An authored edit with before/after version identities.</summary>
        Edit = 5,
        /// <summary>A selected undo/redo path without construction mutation.</summary>
        Navigation = 6,
        /// <summary>Branch creation or explicit head movement.</summary>
        TreeUpdate = 7,
        /// <summary>An explicitly requested tree tombstone.</summary>
        TreeDeletion = 8,
        /// <summary>A derived raster cache with its exact compatibility key.</summary>
        Checkpoint = 9,
        /// <summary>Exact membership and hashes of one transaction.</summary>
        TransactionManifest = 10,
        /// <summary>Ordered transaction confirmation after the data durability barrier.</summary>
        Commit = 11,
        /// <summary>A recoverable, non-authoritative index page.</summary>
        Index = 12,
        /// <summary>A recoverable index-root locator.</summary>
        IndexAnchor = 13
    }
}
