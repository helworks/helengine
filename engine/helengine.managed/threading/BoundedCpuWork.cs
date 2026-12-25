namespace helengine.threading {
    /// <summary>Runs independent CPU jobs through the managed scheduler and joins them before returning.</summary>
    sealed class BoundedCpuWork : ICpuWorkExecutor {
        /// <summary>Uses the default scheduler so the owner does not capture a UI synchronization context.</summary>
        readonly ParallelOptions Options;

        /// <summary>Retains the host-selected parallelism limit for all batches in this profile.</summary>
        internal BoundedCpuWork(int degree) {
            Options = new ParallelOptions { MaxDegreeOfParallelism = degree, TaskScheduler = TaskScheduler.Default };
        }

        /// <summary>Maximum number of concurrent job bodies, including participation by the caller.</summary>
        public int Degree => Options.MaxDegreeOfParallelism;

        /// <summary>Runs singleton work directly, avoiding the scheduler and keeping its original failure semantics.</summary>
        public void For(int count, Action<int> body) {
            if (count < 0) { throw new ArgumentOutOfRangeException(nameof(count)); }
            if (body == null) { throw new ArgumentNullException(nameof(body)); }
            if (count == 0) { return; }
            if (count == 1) { body(0); return; }
            Parallel.For(0, count, Options, body);
        }
    }
}
