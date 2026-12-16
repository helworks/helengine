namespace helengine {
    /// <summary>Optional platform diagnostic for measuring the physical disc while a scene remains interactive.</summary>
    public interface IDiscBenchmark {
        /// <summary>Starts at the first test and repeats each workload three times without input.</summary>
        void RunAll();
        /// <summary>Restarts the selected workload, wrapping the selection by the signed offset.</summary>
        void Repeat(int offset, int consumerKiB);
        /// <summary>Requests cancellation. Keep servicing the backend until the drive becomes idle.</summary>
        void Cancel();
        /// <summary>Pumps pending controller work and verifies ready data on the game thread.</summary>
        void Step();
        /// <summary>True when the scene may safely leave or release the diagnostic.</summary>
        bool Idle { get; }
        /// <summary>Drive activity or error message for the independent status field.</summary>
        string Status { get; }
        /// <summary>Selected access pattern and speed, independent of test progress.</summary>
        string Mode { get; }
        /// <summary>Eight lines for test, current and average KiB/s, sectors/s, target, block, capacity and used KiB.</summary>
        string Throughput { get; }
        /// <summary>Eight lines for pass, FPS, first sector and gap in ms, waits, misses, retries and bad sectors.</summary>
        string Timing { get; }
        /// <summary>Current ring fullness as a percentage of usable storage.</summary>
        int FillPercent { get; }
        /// <summary>Currently selected demand in KiB/s, with zero requesting unlimited consumption.</summary>
        int ConsumerKiB { get; }
    }
}
