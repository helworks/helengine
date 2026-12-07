using helengine;
namespace helengine.core.tests.components {
    /// <summary>Retained passes are explicit opt-in and preserve their invalidation contract when settings are copied.</summary>
    public sealed class CameraColorCacheTests {
        /// <summary>Ordinary shared-depth cameras remain uncached unless their owner requests isolation.</summary>
        [Fact] public void Default_is_uncached() { Assert.False(new CameraRenderSettings().CacheIsolatedColorLayer); }
        /// <summary>Frame cache state must not change the persisted camera schema of existing scenes.</summary>
        [Fact] public void Cache_state_is_runtime_only() {
            Assert.True(Attribute.IsDefined(typeof(CameraRenderSettings).GetProperty(nameof(CameraRenderSettings.CacheIsolatedColorLayer)),typeof(ScenePersistenceIgnoreAttribute)));
            Assert.True(Attribute.IsDefined(typeof(CameraRenderSettings).GetProperty(nameof(CameraRenderSettings.ColorLayerRevision)),typeof(ScenePersistenceIgnoreAttribute)));
        }
        /// <summary>Copying camera intent must not lose its retained image generation.</summary>
        [Fact] public void Copy_preserves_color_generation() {
            var source=new CameraRenderSettings{CacheIsolatedColorLayer=true,ColorLayerRevision=43};
            var copy=new CameraRenderSettings(source);
            Assert.True(copy.CacheIsolatedColorLayer);Assert.Equal(43,copy.ColorLayerRevision);
            source.ColorLayerRevision++;Assert.Equal(43,copy.ColorLayerRevision);
        }
    }
}
