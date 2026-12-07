namespace helengine.painting {
    /// <summary>Completion of a native byte operation; successful append does not mean durable commit.</summary>
    public enum PaintStoreIoStatus {
        /// <summary>Work remains on the backend worker.</summary>
        Pending,
        /// <summary>The requested byte operation completed successfully.</summary>
        Succeeded,
        /// <summary>The operation failed; append/flush failure may have an uncertain physical outcome.</summary>
        Failed
    }
}
