#nullable disable
using System.Runtime.ExceptionServices;

namespace helengine {
    /// <summary>Prepares a CPU payload on the default scheduler. The shared preload owns advance, transfer and fault handling.</summary>
    public sealed class WindowsScenePreload<T> : ScenePreload<T> where T : class, IDisposable {
        /// <summary>Signals cooperative shutdown before waiting for the worker.</summary>
        readonly CancellationTokenSource Cancellation;
        /// <summary>Completes with the full validated CPU result or the original preparation failure.</summary>
        readonly Task<T> Preparation;

        /// <summary>Starts one worker without capturing the UI scheduler. The CPU delegate must avoid scene and GPU mutation.</summary>
        public WindowsScenePreload(Func<CancellationToken, T> prepare, Func<T, bool> advance) : base(advance) {
            ArgumentNullException.ThrowIfNull(prepare);
            Cancellation = new CancellationTokenSource();
            CancellationToken token = Cancellation.Token;
            try {
                Preparation = Task.Run(() => RequirePayload(prepare(token)));
            } catch {
                Cancellation.Dispose();
                throw;
            }
        }

        /// <summary>Reports readiness only for a successful, nonnull worker result.</summary>
        public override bool CpuReady => Preparation.IsCompletedSuccessfully;

        /// <summary>Allows the owner to observe any completed task, including its exception, without blocking a poll.</summary>
        protected override bool CanAdvance => Preparation.IsCompleted;

        /// <summary>Receives the worker's result or original failure without wrapping it in a task aggregate.</summary>
        protected override T AcquireCpu() {
            return Preparation.GetAwaiter().GetResult();
        }

        /// <summary>Cancels and joins abandoned work. An unobserved result is released here on the owning thread.</summary>
        protected override void EndPreparation(bool observed) {
            CancellationToken token = Cancellation.Token;
            List<Exception> errors = new List<Exception>();
            try {
                Cancellation.Cancel();
            } catch (Exception error) {
                errors.Add(error);
            }
            if (!observed) {
                T abandoned = null;
                try {
                    abandoned = AcquireCpu();
                } catch (OperationCanceledException error) when (error.CancellationToken == token && token.IsCancellationRequested) {
                    // Only cancellation of this worker is expected. Other cancellations remain visible.
                } catch (Exception error) {
                    errors.Add(error);
                }
                try {
                    abandoned?.Dispose();
                } catch (Exception error) {
                    errors.Add(error);
                }
            }
            Cancellation.Dispose();
            if (errors.Count == 1) { ExceptionDispatchInfo.Capture(errors[0]).Throw(); }
            if (errors.Count > 1) { throw new AggregateException("Scene preload cancellation or cleanup failed.", errors); }
        }
    }
}
