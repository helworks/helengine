namespace helengine {
    /// <summary>Selects where CPU preparation runs. The scene owner decides when to advance and activate the result.</summary>
    public interface IScenePreloader {
        /// <summary>Prepares one owned payload. Each advance callback runs on the caller's thread and returns true after the final upload.</summary>
        ScenePreload<T> Begin<T>(Func<CancellationToken, T> prepare, Func<T, bool> advance) where T : class, IDisposable;
    }
}
