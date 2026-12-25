namespace helengine.core.windows.tests.content {
    /// <summary>Tracks owner-thread disposal and optional synthetic cleanup failure without native resources.</summary>
    sealed class PreloadTestPayload : IDisposable {
        /// <summary>Number of cleanup calls; ownership tests require exactly one.</summary>
        public int DisposeCount;
        /// <summary>Thread that received cleanup.</summary>
        public int DisposeThread;
        /// <summary>Optional explicit failure supplied by a cleanup test.</summary>
        public Exception DisposeError;
        /// <summary>Records cleanup before throwing the requested synthetic failure.</summary>
        public void Dispose() {
            DisposeCount++; DisposeThread = Environment.CurrentManagedThreadId;
            if (DisposeError != null) { throw DisposeError; }
        }
    }
}
