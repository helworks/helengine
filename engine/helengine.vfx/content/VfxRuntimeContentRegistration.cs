namespace helengine.vfx {
    /// <summary>Explicitly installs VFX-owned content loading into a generic content manager.</summary>
    public static class VfxRuntimeContentRegistration {
        /// <summary>Stable identifier for the runtime effect definition reader.</summary>
        public const string EffectAssetProcessorId = "runtime.effect-asset";
        /// <summary>File extension used by cooked HELE asset packages.</summary>
        public const string EffectPackageExtension = ".hasset";

        /// <summary>Registers effect loading on one explicitly supplied content manager, preserving an existing processor id.</summary>
        /// <param name="contentManager">Manager that owns processor registrations.</param>
        public static void Register(ContentManager contentManager) {
            if (contentManager == null) {
                throw new ArgumentNullException(nameof(contentManager));
            }
            if (!contentManager.IsProcessorRegistered(EffectAssetProcessorId)) {
                contentManager.RegisterProcessor(
                    EffectAssetProcessorId,
                    new EffectAssetContentProcessor(),
                    new[] { EffectAsset.FileExtension, EffectPackageExtension });
            }
        }
    }
}
