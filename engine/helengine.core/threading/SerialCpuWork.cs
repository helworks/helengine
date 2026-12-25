namespace helengine.threading {
    /// <summary>Runs in source order on the calling thread, with no scheduler, device or environment dependencies.</summary>
    public sealed class SerialCpuWork : ICpuWorkExecutor {
        /// <summary>Only the caller performs work.</summary>
        public int Degree => 1;

        /// <summary>Stops immediately if an indexed operation fails.</summary>
        public void For(int count, Action<int> body) {
            if (count < 0) { throw new ArgumentOutOfRangeException(nameof(count)); }
            if (body == null) { throw new ArgumentNullException(nameof(body)); }
            for (int index = 0; index < count; index++) {
                body(index);
            }
        }
    }
}
