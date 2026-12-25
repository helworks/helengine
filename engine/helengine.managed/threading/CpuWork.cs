namespace helengine.threading {
    /// <summary>Chooses an executor for managed hosts. Native profiles without worker support can use SerialCpuWork directly.</summary>
    public static class CpuWork {
        /// <summary>Immutable host choice shared by preparation jobs, independent of the scene preload policy.</summary>
        static readonly ICpuWorkExecutor Host = Create(Environment.ProcessorCount,
            Environment.GetEnvironmentVariable("HELENGINE_WORKERS") ?? string.Empty);

        /// <summary>Actual host limit for allocating per-worker scratch buffers.</summary>
        public static int Degree => Host.Degree;

        /// <summary>Creates a serial or bounded profile from explicit inputs without modifying process settings.</summary>
        public static ICpuWorkExecutor Create(int processors, string setting) {
            int degree = SelectDegree(processors, setting);
            return degree == 1 ? new SerialCpuWork() : new BoundedCpuWork(degree);
        }

        /// <summary>Uses half the processors up to four lanes. Small machines and invalid explicit values retain serial behavior.</summary>
        public static int SelectDegree(int processors, string setting) {
            if (processors < 4) { return 1; }
            int limit = Math.Min(4, processors / 2);
            if (string.IsNullOrWhiteSpace(setting) || string.Equals(setting, "auto", StringComparison.OrdinalIgnoreCase)) {
                return limit;
            }
            return int.TryParse(setting, out int requested) ? Math.Clamp(requested, 1, limit) : 1;
        }

        /// <summary>Processes an independent batch using the host profile, returning after all active jobs have stopped.</summary>
        public static void For(int count, Action<int> body) {
            Host.For(count, body);
        }
    }
}
