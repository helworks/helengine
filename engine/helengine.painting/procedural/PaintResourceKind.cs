namespace helengine.painting {
    /// <summary>Domain tags for immutable content; changing a tag changes the resource identity.</summary>
    public enum PaintResourceKind {
        /// <summary>Exact raster bytes together with their authored image metadata.</summary>
        AuthoredRaster = 1,
        /// <summary>Original input channels in a versioned coordinate space.</summary>
        SampleBlock = 2,
        /// <summary>Versioned brush behavior and its declared algorithm contract.</summary>
        BrushDefinition = 3,
        /// <summary>Brush texture, mask or other immutable input.</summary>
        BrushResource = 4,
        /// <summary>Immutable geometry and clipping specification.</summary>
        Geometry = 5,
        /// <summary>Versioned mapping from authored space to a surface.</summary>
        Transform = 6,
        /// <summary>Immutable revision of a conceptual painting operation.</summary>
        OperationRevision = 7,
        /// <summary>Ordered persistent composition node sharing child resources.</summary>
        SequenceNode = 8,
        /// <summary>Persistent UUID-ordered page of surface roots or child map pages.</summary>
        SurfaceMapPage = 9,
        /// <summary>One authored base and its ordered painting sequence.</summary>
        SurfaceRoot = 10
    }
}
