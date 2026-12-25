namespace helengine {
    /// <summary>Offers deferred scene preparation to hosts that must keep all loading on the calling thread.</summary>
    public sealed class InlineScenePreloader : IScenePreloader {
        /// <summary>Defers the CPU call until the first Advance or TakePrepared. Starting a request performs no loading.</summary>
        public ScenePreload<T> Begin<T>(Func<CancellationToken, T> prepare, Func<T, bool> advance) where T : class, IDisposable {
            return new InlineScenePreload<T>(prepare, advance);
        }
    }
}
