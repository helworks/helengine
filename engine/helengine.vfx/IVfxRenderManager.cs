namespace helengine.vfx {
    /// <summary>
    /// Supplies synchronous fullscreen effect draws while keeping backend pipeline and texture ownership explicit.
    /// The renderer must outlive every instance that borrows it; release calls for live owned handles must not throw.
    /// </summary>
    public interface IVfxRenderManager {
        /// <summary>Copies the required shader metadata and creates one pipeline for the default shader variant.</summary>
        /// <param name="shader">Shader borrowed only during this call; the backend must not retain the asset.</param>
        /// <param name="vertexProgram">Fullscreen vertex program name.</param>
        /// <param name="pixelProgram">Authored pixel program name.</param>
        /// <param name="highDynamicRange">Whether the output format is RGBA16Float instead of RGBA8.</param>
        /// <returns>A nonzero pipeline handle whose release responsibility transfers to the caller.</returns>
        long UploadEffectPass([NativeNoEscape] ShaderAsset shader, string vertexProgram, string pixelProgram, bool highDynamicRange);

        /// <summary>
        /// Renders one fullscreen pass and completes all GPU reads of its borrowed inputs before returning.
        /// </summary>
        /// <param name="pass">Live pipeline handle owned by the caller.</param>
        /// <param name="constants">Borrowed canonical 28-float, 112-byte buffer built by VfxFrameConstants.</param>
        /// <param name="inputTextures">Borrowed nonzero input handles bound consecutively from texture register t0.</param>
        /// <param name="width">Positive output texture width.</param>
        /// <param name="height">Positive output texture height.</param>
        /// <returns>A new nonzero output texture handle owned by the caller; it must not alias any input or live output.</returns>
        long RenderEffectPass(long pass, [NativeNoEscape] float[] constants, [NativeNoEscape] long[] inputTextures, int width, int height);

        /// <summary>Releases one live pipeline previously returned by UploadEffectPass, without retaining its handle.</summary>
        /// <param name="pass">Pipeline handle whose ownership transfers back to the renderer for release.</param>
        void ReleaseEffectPass(long pass);

        /// <summary>Releases one live output texture previously returned by RenderEffectPass after all GPU reads completed.</summary>
        /// <param name="texture">Texture handle whose ownership transfers back to the renderer for release.</param>
        void ReleaseEffectTexture(long texture);
    }
}
