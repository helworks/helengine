namespace helengine {
    /// <summary>Chooses the existing Windows CPU worker while retaining scene and graphics ownership on the caller.</summary>
    public sealed class WindowsScenePreloader : IScenePreloader {
        /// <summary>Schedules preparation immediately and exposes the same transfer contract as inline loading.</summary>
        public ScenePreload<T> Begin<T>(Func<CancellationToken, T> prepare, Func<T, bool> advance) where T : class, IDisposable {
            return new WindowsScenePreload<T>(prepare, advance);
        }
    }
}
