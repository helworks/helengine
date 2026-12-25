#nullable disable
using System.Runtime.ExceptionServices;

namespace helengine {
    /// <summary>Owns a CPU scene payload through incremental uploads until transfer or cancellation on the creating thread.</summary>
    /// <typeparam name="T">Payload whose remaining uploads can be completed by the receiving scene.</typeparam>
    public abstract class ScenePreload<T> : IRuntimeSceneContentLoadOperation where T : class, IDisposable {
        /// <summary>Thread allowed to advance, transfer and release scene resources.</summary>
        readonly int OwnerThreadId = Environment.CurrentManagedThreadId;
        /// <summary>Performs at most one optional upload per owner step.</summary>
        readonly Func<T, bool> AdvancePrepared;
        /// <summary>Retains a successfully acquired payload until exactly one transfer or disposal.</summary>
        T Prepared;
        /// <summary>Remembers a failed preparation or upload so later requests cannot repeat it.</summary>
        ExceptionDispatchInfo Failure;
        /// <summary>Marks completion of the last optional upload independently of CPU readiness.</summary>
        volatile bool Completed;
        /// <summary>Records that acquisition has already been attempted, including a failed attempt.</summary>
        bool Observed;
        /// <summary>Rejects access after the caller has taken ownership.</summary>
        bool Transferred;
        /// <summary>Prevents callbacks from reentering a transition with the same payload.</summary>
        bool InCallback;
        /// <summary>Suppresses duplicate cleanup even when the first cleanup reported an error.</summary>
        bool Disposed;

        /// <summary>Captures the owner before either scheduling policy can run preparation.</summary>
        protected ScenePreload(Func<T, bool> advance) {
            AdvancePrepared = advance ?? throw new ArgumentNullException(nameof(advance));
        }

        /// <summary>Indicates that CPU work succeeded, independently of upload completion or transfer.</summary>
        public abstract bool CpuReady { get; }

        /// <summary>Reports completion only when the upload callback has explicitly returned true.</summary>
        public bool IsCompleted => Completed;

        /// <summary>Allows workers to defer a poll while CPU work is pending. Inline preparation runs on the first step.</summary>
        protected virtual bool CanAdvance => true;

        /// <summary>Acquires CPU data on demand and advances at most one upload. A pending worker never blocks this call.</summary>
        public void Advance() {
            CheckUsable();
            if (Completed || !CanAdvance) { return; }
            T value = ObserveCpu();
            InCallback = true;
            try {
                Completed = AdvancePrepared(value);
            } catch (Exception error) {
                Failure = ExceptionDispatchInfo.Capture(error);
                throw;
            } finally {
                InCallback = false;
            }
        }

        /// <summary>Obtains CPU data if needed and transfers it once, without forcing optional uploads or activating the scene.</summary>
        public T TakePrepared() {
            CheckUsable();
            T value = ObserveCpu();
            Prepared = null;
            Transferred = true;
            return value;
        }

        /// <summary>Ends pending CPU work, then releases only a still-owned payload. Independent cleanup failures remain observable.</summary>
        public void Dispose() {
            CheckOwner();
            if (Disposed) { return; }
            Disposed = true;
            T value = Prepared;
            Prepared = null;
            Exception cleanup = null;
            try {
                EndPreparation(Observed);
            } catch (Exception error) {
                cleanup = error;
            }
            try {
                value?.Dispose();
            } catch (Exception error) when (cleanup != null) {
                throw new AggregateException("Scene preparation and payload cleanup failed.", cleanup, error);
            }
            if (cleanup != null) { ExceptionDispatchInfo.Capture(cleanup).Throw(); }
        }

        /// <summary>Provides the payload once on the owner, waiting only when TakePrepared needs a pending result.</summary>
        protected abstract T AcquireCpu();

        /// <summary>Releases scheduling resources. Only an unobserved producer may still own a payload to discard.</summary>
        protected abstract void EndPreparation(bool observed);

        /// <summary>Rejects a missing result before a scheduling policy can signal CPU readiness.</summary>
        protected static T RequirePayload(T value) {
            return value ?? throw new InvalidOperationException("CPU scene preparation must return a complete nonnull payload.");
        }

        /// <summary>Records either the first acquired value or its exception without retrying callbacks.</summary>
        T ObserveCpu() {
            if (Observed) { return Prepared; }
            Observed = true;
            InCallback = true;
            try {
                Prepared = RequirePayload(AcquireCpu());
                return Prepared;
            } catch (Exception error) {
                Failure = ExceptionDispatchInfo.Capture(error);
                throw;
            } finally {
                InCallback = false;
            }
        }

        /// <summary>Checks both thread identity and active callback ownership before mutating state.</summary>
        void CheckOwner() {
            if (Environment.CurrentManagedThreadId != OwnerThreadId) {
                throw new InvalidOperationException("Scene preload ownership belongs to its creating thread.");
            }
            if (InCallback) { throw new InvalidOperationException("Scene preload callbacks cannot reenter the operation."); }
        }

        /// <summary>Rejects terminal operations and preserves the original exception after a failed load.</summary>
        void CheckUsable() {
            CheckOwner();
            if (Disposed) { throw new ObjectDisposedException(GetType().Name); }
            if (Transferred) { throw new InvalidOperationException("Prepared scene ownership has already transferred."); }
            Failure?.Throw();
        }
    }
}
