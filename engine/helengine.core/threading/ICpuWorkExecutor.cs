namespace helengine.threading {
    /// <summary>Completes a group of independent CPU jobs before returning ownership to the caller.</summary>
    public interface ICpuWorkExecutor {
        /// <summary>Upper bound on simultaneous jobs, including any work done by the caller.</summary>
        int Degree { get; }
        /// <summary>Invokes the body once for each zero-based index or throws before the caller can consume a failed batch.</summary>
        void For(int count, Action<int> body);
    }
}
