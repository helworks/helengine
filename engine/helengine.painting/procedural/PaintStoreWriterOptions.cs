namespace helengine.painting {
    /// <summary>Writer-local resource policy; none of these values changes the on-disk format.</summary>
    public sealed class PaintStoreWriterOptions {
        /// <summary>Requires independent event, byte, encoded-record and publication-reserve limits.</summary>
        public PaintStoreWriterOptions(int maximumUnconfirmedEvents, long maximumPendingBytes, int maximumRecordBytes, long controlReserveBytes) {
            if (maximumUnconfirmedEvents < 1 || maximumRecordBytes < PaintStoreFormat.MinimumHeaderBytes + PaintStoreFormat.TrailerBytes || controlReserveBytes < 2L * maximumRecordBytes || maximumPendingBytes <= controlReserveBytes) throw new ArgumentOutOfRangeException(nameof(maximumPendingBytes));
            MaximumUnconfirmedEvents = maximumUnconfirmedEvents; MaximumPendingBytes = maximumPendingBytes;
            MaximumRecordBytes = maximumRecordBytes; ControlReserveBytes = controlReserveBytes;
        }
        /// <summary>Maximum admitted logical distance from the earliest unconfirmed event; not a worker count.</summary>
        public int MaximumUnconfirmedEvents { get; }
        /// <summary>Maximum reserved byte-buffer working set including the publication reserve.</summary>
        public long MaximumPendingBytes { get; }
        /// <summary>Maximum single encoded record allocation and native append buffer.</summary>
        public int MaximumRecordBytes { get; }
        /// <summary>Capacity unavailable to input, reserved for bounded manifests, commit framing and backend copies.</summary>
        public long ControlReserveBytes { get; }
    }
}
