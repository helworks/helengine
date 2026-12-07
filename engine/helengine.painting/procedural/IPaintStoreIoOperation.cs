namespace helengine.painting {
    /// <summary>Owned asynchronous native request. Advance polls and never performs blocking filesystem work.</summary>
    public interface IPaintStoreIoOperation : IDisposable {
        /// <summary>Last observed completion state.</summary>
        PaintStoreIoStatus Status { get; }
        /// <summary>Actual starting offset for a completed read or append.</summary>
        long Offset { get; }
        /// <summary>Actual bytes transferred, including short reads/writes.</summary>
        int Count { get; }
        /// <summary>Terminal diagnostic, without a silent success fallback.</summary>
        string Error { get; }
        /// <summary>Borrows the completed read buffer until the operation is disposed.</summary>
        [NativeBorrowedReturn] byte[] GetBytes();
        /// <summary>Polls already scheduled native work.</summary>
        void Advance();
    }
}
