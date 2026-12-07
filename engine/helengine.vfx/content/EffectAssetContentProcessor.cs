namespace helengine.vfx {
    /// <summary>Adapts the effect runtime reader to the generic content manager.</summary>
    public sealed class EffectAssetContentProcessor : IContentProcessor<EffectAsset> {
        /// <summary>Gets the concrete effect type produced by this processor.</summary>
        public Type OutputType => typeof(EffectAsset);
        /// <summary>Reads an owned effect from a borrowed content stream.</summary>
        /// <param name="stream">Borrowed HELE content stream.</param>
        /// <returns>Owned executable definition.</returns>
        [NativeOwnedReturn]
        public EffectAsset Read([NativeNoEscape] Stream stream) {
            return EffectAssetBinarySerializer.Deserialize(stream);
        }
        /// <summary>Returns the typed runtime result through the generic processor contract.</summary>
        /// <param name="stream">Borrowed HELE content stream.</param>
        /// <returns>Owned executable definition boxed as an object.</returns>
        [NativeOwnedReturn]
        object IContentProcessor.ReadObject([NativeNoEscape] Stream stream) {
            return Read(stream);
        }
    }
}
