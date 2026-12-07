namespace helengine.vfx.tests {
    /// <summary>Unit-test GPU adapter that records copied submissions and exact resource releases without providing a runtime fallback.</summary>
    public sealed class RecordingVfxRenderManager : IVfxRenderManager {
        /// <summary>Shader definitions borrowed during each upload.</summary>
        public List<ShaderAsset> UploadedShaders { get; } = new List<ShaderAsset>();
        /// <summary>Fullscreen vertex program requested for each pass.</summary>
        public List<string> VertexPrograms { get; } = new List<string>();
        /// <summary>Authored pixel program requested for each pass.</summary>
        public List<string> PixelPrograms { get; } = new List<string>();
        /// <summary>Requested output precision for each uploaded pipeline.</summary>
        public List<bool> HighDynamicRanges { get; } = new List<bool>();
        /// <summary>Successfully created pipeline handles.</summary>
        public List<long> UploadedPasses { get; } = new List<long>();
        /// <summary>Pipeline handles submitted in draw order.</summary>
        public List<long> RenderedPasses { get; } = new List<long>();
        /// <summary>Copies of each submitted fixed32 constant buffer.</summary>
        public List<float[]> Constants { get; } = new List<float[]>();
        /// <summary>Copies of each submitted texture-register sequence.</summary>
        public List<long[]> Inputs { get; } = new List<long[]>();
        /// <summary>Target widths for successful draws.</summary>
        public List<int> Widths { get; } = new List<int>();
        /// <summary>Target heights for successful draws.</summary>
        public List<int> Heights { get; } = new List<int>();
        /// <summary>New textures returned by successful draws.</summary>
        public List<long> CreatedTextures { get; } = new List<long>();
        /// <summary>Released pipeline handles in release order.</summary>
        public List<long> ReleasedPasses { get; } = new List<long>();
        /// <summary>Released texture handles in release order.</summary>
        public List<long> ReleasedTextures { get; } = new List<long>();
        /// <summary>Upload invocation index that throws the configured adapter failure.</summary>
        public int FailUploadAt { get; set; } = -1;
        /// <summary>Draw invocation index that throws the configured adapter failure.</summary>
        public int FailRenderAt { get; set; } = -1;
        /// <summary>Upload invocation index that returns the invalid zero handle.</summary>
        public int ZeroUploadAt { get; set; } = -1;
        /// <summary>Draw invocation index that returns the invalid zero texture.</summary>
        public int ZeroRenderAt { get; set; } = -1;
        /// <summary>Draw invocation index that returns an existing handle without creating a new texture.</summary>
        public int AliasRenderAt { get; set; } = -1;
        /// <summary>Existing external or live intermediate handle returned by the aliasing draw.</summary>
        public long AliasTexture { get; set; }
        /// <summary>The exact exception propagated by a failing GPU operation.</summary>
        public InvalidOperationException Failure { get; } = new InvalidOperationException("Unit GPU adapter failure.");
        /// <summary>Records the borrowed shader and either creates a unique pipeline or exercises an upload failure.</summary>
        /// <param name="shader">Shader borrowed for this call.</param>
        /// <param name="vertexProgram">Fullscreen vertex program name.</param>
        /// <param name="pixelProgram">Authored pixel program name.</param>
        /// <param name="highDynamicRange">Whether the pass writes an HDR texture.</param>
        /// <returns>A unique nonzero pipeline handle or the requested invalid zero handle.</returns>
        public long UploadEffectPass(ShaderAsset shader, string vertexProgram, string pixelProgram, bool highDynamicRange) {
            int index = UploadedShaders.Count;
            UploadedShaders.Add(shader);
            VertexPrograms.Add(vertexProgram);
            PixelPrograms.Add(pixelProgram);
            HighDynamicRanges.Add(highDynamicRange);
            if (index == FailUploadAt) { throw Failure; }
            if (index == ZeroUploadAt) { return 0; }
            long handle = 100 + index;
            UploadedPasses.Add(handle);
            return handle;
        }
        /// <summary>Copies one draw submission before returning an owned texture or exercising a draw failure.</summary>
        /// <param name="pass">Uploaded pipeline handle.</param>
        /// <param name="constants">Borrowed constant buffer.</param>
        /// <param name="inputTextures">Borrowed texture-register sequence.</param>
        /// <param name="width">Output width.</param>
        /// <param name="height">Output height.</param>
        /// <returns>A unique texture handle or the requested invalid zero handle.</returns>
        public long RenderEffectPass(long pass, float[] constants, long[] inputTextures, int width, int height) {
            Assert.Contains(pass, UploadedPasses);
            Assert.DoesNotContain(pass, ReleasedPasses);
            Assert.All(inputTextures, texture => Assert.DoesNotContain(texture, ReleasedTextures));
            int index = RenderedPasses.Count;
            RenderedPasses.Add(pass);
            Constants.Add((float[])constants.Clone());
            Inputs.Add((long[])inputTextures.Clone());
            if (index == FailRenderAt) { throw Failure; }
            if (index == ZeroRenderAt) { return 0; }
            if (index == AliasRenderAt) { return AliasTexture; }
            Widths.Add(width);
            Heights.Add(height);
            long texture = 1000 + index;
            CreatedTextures.Add(texture);
            return texture;
        }
        /// <summary>Records exact pipeline cleanup, rejecting duplicate or fabricated releases.</summary>
        /// <param name="pass">Previously uploaded pipeline handle.</param>
        public void ReleaseEffectPass(long pass) {
            Assert.Contains(pass, UploadedPasses);
            Assert.DoesNotContain(pass, ReleasedPasses);
            ReleasedPasses.Add(pass);
        }
        /// <summary>Records exact texture cleanup, rejecting input, duplicate or fabricated releases.</summary>
        /// <param name="texture">Previously created output texture.</param>
        public void ReleaseEffectTexture(long texture) {
            Assert.Contains(texture, CreatedTextures);
            Assert.DoesNotContain(texture, ReleasedTextures);
            ReleasedTextures.Add(texture);
        }
    }
}
