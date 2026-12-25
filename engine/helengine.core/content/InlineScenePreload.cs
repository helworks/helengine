#nullable disable
namespace helengine {
    /// <summary>Performs one complete CPU preparation synchronously, then shares the usual incremental upload and transfer rules.</summary>
    sealed class InlineScenePreload<T> : ScenePreload<T> where T : class, IDisposable {
        /// <summary>Pending work held only until its first observation or cancellation.</summary>
        Func<CancellationToken, T> Prepare;
        /// <summary>Remains true after a successful CPU step even if ownership has been transferred.</summary>
        volatile bool Ready;

        /// <summary>Validates both delegates without invoking them or allocating a worker.</summary>
        public InlineScenePreload(Func<CancellationToken, T> prepare, Func<T, bool> advance) : base(advance) {
            Prepare = prepare ?? throw new ArgumentNullException(nameof(prepare));
        }

        /// <summary>Reports successful CPU preparation independently of any optional uploads.</summary>
        public override bool CpuReady => Ready;

        /// <summary>Runs at the first explicit request. The owner cannot concurrently cancel its own synchronous call.</summary>
        protected override T AcquireCpu() {
            Func<CancellationToken, T> prepare = Prepare;
            Prepare = null;
            T value = RequirePayload(prepare(CancellationToken.None));
            Ready = true;
            return value;
        }

        /// <summary>Releases captured inputs on early disposal without running abandoned work.</summary>
        protected override void EndPreparation(bool observed) {
            Prepare = null;
        }
    }
}
