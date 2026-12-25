namespace helengine {
    /// <summary>Prevents NAudio from posting device failures onto a blocked caller context while preserving the caller's context.</summary>
    public static class WindowsAudioCallbackContext {
        /// <summary>Runs synchronous output construction without capturing a UI context and restores it on success or failure.</summary>
        public static T CreateWithoutContext<T>(Func<T> factory) {
            ArgumentNullException.ThrowIfNull(factory);
            SynchronizationContext context = SynchronizationContext.Current;
            try {
                SynchronizationContext.SetSynchronizationContext(null);
                return factory();
            } finally {
                SynchronizationContext.SetSynchronizationContext(context);
            }
        }
    }
}
