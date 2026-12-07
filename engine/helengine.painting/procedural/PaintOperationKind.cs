namespace helengine.painting {
    /// <summary>Version-one composition semantics; list position defines application order.</summary>
    public enum PaintOperationKind {
        /// <summary>Apply brush coverage and color under the referenced replay contract.</summary>
        Brush = 1,
        /// <summary>Remove coverage under the referenced eraser and alpha contract.</summary>
        Eraser = 2,
        /// <summary>Fill the referenced geometry without inferring it from current app state.</summary>
        Fill = 3
    }
}
