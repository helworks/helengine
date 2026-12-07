namespace helengine.painting {
    /// <summary>Separates torn input, corruption and unsupported semantics at the binary boundary.</summary>
    public enum PaintStoreReadStatus {
        /// <summary>The available bytes end before a complete frame.</summary>
        Incomplete,
        /// <summary>A supported frame passed all envelope integrity checks.</summary>
        Complete,
        /// <summary>The frame violates bounds or integrity and cannot be published.</summary>
        Invalid,
        /// <summary>An otherwise intact frame requires an unsupported version or feature.</summary>
        Unsupported,
        /// <summary>An intact unknown optional frame was skipped by its validated length.</summary>
        Skipped,
        /// <summary>An optional derived index has an intact header/trailer but damaged payload integrity and must be rebuilt.</summary>
        DiscardedCache
    }
}
