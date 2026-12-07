namespace helengine.vfx.tests {
    /// <summary>Verifies authored pass execution, fixed GPU constants and instance-owned resource lifetime at the renderer boundary.</summary>
    public class VfxEffectInstanceTests {
        /// <summary>Pipeline uploads use the shared fullscreen vertex entry and each pass's authored pixel entry and target format.</summary>
        [Fact]
        public void Construct_UploadsAuthoredProgramsAndTargetFormats() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            ShaderAsset[] shaders = Shaders();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, shaders);

            Assert.Equal(shaders, renderer.UploadedShaders);
            Assert.Equal(new[] { "FullscreenVS", "FullscreenVS", "FullscreenVS" }, renderer.VertexPrograms);
            Assert.Equal(new[] { "BlurPS", "ShrinkPS", "BlendPS" }, renderer.PixelPrograms);
            Assert.Equal(new[] { true, false, false }, renderer.HighDynamicRanges);
            Assert.Empty(renderer.RenderedPasses);
        }
        /// <summary>Every pass follows authored bindings and DX rounding while using the canonical 112-byte constant layout.</summary>
        [Fact]
        public void Render_BindsNamedTexturesAndBuildsScaledPassConstants() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, Shaders());
            instance.SetParameters(new Dictionary<string, string> { ["Amount"] = "0.75", ["Offset"] = "0.125,0.25" });

            long output = instance.Render(new long[] { 11, 22 }, 7, 5, 0.5f);

            Assert.Equal(renderer.UploadedPasses, renderer.RenderedPasses);
            Assert.Equal(new long[] { 22, 11 }, renderer.Inputs[0]);
            Assert.Equal(new long[] { 1000, 11 }, renderer.Inputs[1]);
            Assert.Equal(new long[] { 1001, 1000, 22 }, renderer.Inputs[2]);
            Assert.Equal(new[] { 4, 2, 7 }, renderer.Widths);
            Assert.Equal(new[] { 2, 1, 5 }, renderer.Heights);
            Assert.Equal(1002, output);
            Assert.Equal(new long[] { 1000, 1001 }, renderer.ReleasedTextures);
            for (int index = 0; index < renderer.Constants.Count; index++) {
                float[] constants = renderer.Constants[index];
                Assert.Equal(112, constants.Length * sizeof(float));
                Assert.Equal(0.5f, constants[0]);
                Assert.Equal(renderer.Widths[index], constants[1]);
                Assert.Equal(renderer.Heights[index], constants[2]);
                Assert.Equal(0.75f, constants[4]);
                Assert.Equal(0.125f, constants[6]);
                Assert.Equal(0.25f, constants[7]);
                Assert.Equal(effect.Passes[index].PassConstants.X.ToSingle(), constants[20]);
                Assert.Equal(effect.Passes[index].PassConstants.Y.ToSingle(), constants[21]);
                Assert.Equal(1f / renderer.Widths[index], constants[24]);
                Assert.Equal(1f / renderer.Heights[index], constants[25]);
                Assert.Equal(1f / 7, constants[26]);
                Assert.Equal(1f / 5, constants[27]);
            }
        }
        /// <summary>The final texture survives until another render or disposal; external inputs never become owned resources.</summary>
        [Fact]
        public void RenderAgainAndDispose_ReleaseEveryOwnedResourceExactlyOnce() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, Shaders());
            long first = instance.Render(new long[] { 11, 22 }, 7, 5, 0);
            Assert.DoesNotContain(first, renderer.ReleasedTextures);

            long second = instance.Render(new long[] { 33, 44 }, 1, 1, 1);
            Assert.Contains(first, renderer.ReleasedTextures);
            Assert.DoesNotContain(second, renderer.ReleasedTextures);
            Assert.Equal(new[] { 4, 2, 7, 1, 1, 1 }, renderer.Widths);
            instance.Dispose();
            instance.Dispose();

            Assert.Equal(renderer.CreatedTextures.OrderBy(value => value), renderer.ReleasedTextures.OrderBy(value => value));
            Assert.Equal(renderer.UploadedPasses.OrderBy(value => value), renderer.ReleasedPasses.OrderBy(value => value));
            Assert.Throws<ObjectDisposedException>(() => instance.Render(new long[] { 11, 22 }, 1, 1, 0));
            Assert.Throws<ObjectDisposedException>(() => instance.SetParameters(new Dictionary<string, string>()));
            Assert.NotNull(effect.Passes);
        }
        /// <summary>Rewriting a named target updates later bindings while every earlier output remains owned until consumption completes.</summary>
        [Fact]
        public void Render_RewrittenTarget_UsesMostRecentTextureAndReleasesOlderVersion() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            effect.Passes = new[] {
                effect.Passes[0], effect.Passes[1],
                new EffectPassAsset { ShaderPath = "rewrite.hshader", PixelEntryPoint = "RewritePS", Reads = new[] { "Small" }, Writes = "Half" },
                effect.Passes[2]
            };
            ShaderAsset[] shaders = Shaders();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, new[] { shaders[0], shaders[1], shaders[1], shaders[2] });

            long final = instance.Render(new long[] { 11, 22 }, 7, 5, 0.5f);

            Assert.Equal(1003, final);
            Assert.Equal(new long[] { 1001 }, renderer.Inputs[2]);
            Assert.Equal(new long[] { 1001, 1002, 22 }, renderer.Inputs[3]);
            Assert.Equal(new long[] { 1000, 1001, 1002 }, renderer.ReleasedTextures);
        }
        /// <summary>A failed replacement render invalidates the old result and releases both old and newly created output textures.</summary>
        [Fact]
        public void Render_FailureAfterSuccessfulFrame_ReleasesOldFinalAndPartialReplacement() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, Shaders());
            long final = instance.Render(new long[] { 11, 22 }, 7, 5, 0);
            renderer.FailRenderAt = renderer.RenderedPasses.Count + 1;

            Assert.Same(renderer.Failure, Assert.Throws<InvalidOperationException>(() => instance.Render(new long[] { 11, 22 }, 7, 5, 0)));

            Assert.Contains(final, renderer.ReleasedTextures);
            Assert.Equal(renderer.CreatedTextures.OrderBy(value => value), renderer.ReleasedTextures.OrderBy(value => value));
            Assert.Empty(renderer.ReleasedPasses);
        }
        /// <summary>The current borrowed output cannot be fed back as an external input because a new render invalidates it.</summary>
        [Fact]
        public void Render_PreviousOutputAsInput_RejectsBeforeReleasingOrDrawing() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, Shaders());
            long final = instance.Render(new long[] { 11, 22 }, 7, 5, 0);
            int drawCount = renderer.RenderedPasses.Count;
            int releaseCount = renderer.ReleasedTextures.Count;

            Assert.Throws<ArgumentException>(() => instance.Render(new long[] { final, 22 }, 7, 5, 0));

            Assert.Equal(drawCount, renderer.RenderedPasses.Count);
            Assert.Equal(releaseCount, renderer.ReleasedTextures.Count);
            Assert.DoesNotContain(final, renderer.ReleasedTextures);
            instance.Dispose();
            Assert.Equal(1, renderer.ReleasedTextures.Count(texture => texture == final));
        }
        /// <summary>Backend aliases are rejected without releasing external inputs or double-releasing an earlier owned output.</summary>
        [Theory]
        [InlineData(0, 22)]
        [InlineData(1, 1000)]
        [InlineData(2, 11)]
        public void Render_ReturnedTextureAliasesExistingResource_RejectsAndRollsBack(int passIndex, long alias) {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager { AliasRenderAt = passIndex, AliasTexture = alias };
            using EffectAsset effect = Sample();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, Shaders());

            Assert.Throws<InvalidOperationException>(() => instance.Render(new long[] { 11, 22 }, 7, 5, 0));

            Assert.Equal(renderer.CreatedTextures.OrderBy(value => value), renderer.ReleasedTextures.OrderBy(value => value));
            Assert.DoesNotContain(11, renderer.ReleasedTextures);
            Assert.DoesNotContain(22, renderer.ReleasedTextures);
            Assert.Empty(renderer.ReleasedPasses);
        }
        /// <summary>Upload failures release exactly the already-created pipelines and preserve the adapter's exception.</summary>
        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        public void Construct_UploadFailure_RollsBackCreatedPasses(int failureIndex, bool zeroHandle) {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            if (zeroHandle) { renderer.ZeroUploadAt = failureIndex; } else { renderer.FailUploadAt = failureIndex; }
            using EffectAsset effect = Sample();

            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => new VfxEffectInstance(renderer, effect, Shaders()));

            if (!zeroHandle) { Assert.Same(renderer.Failure, failure); }
            Assert.Equal(renderer.UploadedPasses.OrderBy(value => value), renderer.ReleasedPasses.OrderBy(value => value));
            Assert.Empty(renderer.CreatedTextures);
        }
        /// <summary>A failed draw releases every newly created texture and leaves pipelines usable for a later render.</summary>
        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        public void Render_DrawFailure_RollsBackTexturesAndPreservesCause(int failureIndex, bool zeroHandle) {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            if (zeroHandle) { renderer.ZeroRenderAt = failureIndex; } else { renderer.FailRenderAt = failureIndex; }
            using EffectAsset effect = Sample();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, Shaders());

            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => instance.Render(new long[] { 11, 22 }, 7, 5, 0.5f));

            if (!zeroHandle) { Assert.Same(renderer.Failure, failure); }
            Assert.Equal(renderer.CreatedTextures.OrderBy(value => value), renderer.ReleasedTextures.OrderBy(value => value));
            Assert.Empty(renderer.ReleasedPasses);
            renderer.FailRenderAt = -1;
            renderer.ZeroRenderAt = -1;
            Assert.NotEqual(0, instance.Render(new long[] { 11, 22 }, 3, 3, 0));
        }
        /// <summary>Invalid parameter updates do not replace the last resolved values or trigger GPU work.</summary>
        [Fact]
        public void SetParameters_InvalidValue_PreservesPreviousParameters() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, Shaders());
            instance.SetParameters(new Dictionary<string, string> { ["Amount"] = "0.875" });
            Assert.Throws<ArgumentException>(() => instance.SetParameters(new Dictionary<string, string> { ["Amount"] = "2" }));
            Assert.Throws<ArgumentException>(() => instance.SetParameters(new Dictionary<string, string> { ["Missing"] = "0" }));
            Assert.Throws<ArgumentNullException>(() => instance.SetParameters(null));

            instance.Render(new long[] { 11, 22 }, 4, 4, 0);

            Assert.All(renderer.Constants, values => Assert.Equal(0.875f, values[4]));
            Assert.All(renderer.Constants, values => Assert.Equal(-0.25f, values[6]));
        }
        /// <summary>Missing shaders, missing dependencies and inconsistent effect definitions fail before any upload.</summary>
        [Fact]
        public void Construct_InvalidDependencies_FailsBeforeGpuWork() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            Assert.Throws<ArgumentNullException>(() => new VfxEffectInstance(null, effect, Shaders()));
            Assert.Throws<ArgumentNullException>(() => new VfxEffectInstance(renderer, null, Shaders()));
            Assert.Throws<ArgumentNullException>(() => new VfxEffectInstance(renderer, effect, null));
            Assert.Throws<ArgumentException>(() => new VfxEffectInstance(renderer, effect, Array.Empty<ShaderAsset>()));
            ShaderAsset[] shaders = Shaders();
            shaders[1] = null;
            Assert.Throws<ArgumentException>(() => new VfxEffectInstance(renderer, effect, shaders));
            effect.Passes[0].Reads = new[] { "Half" };
            Assert.Throws<InvalidDataException>(() => new VfxEffectInstance(renderer, effect, Shaders()));
            Assert.Empty(renderer.UploadedShaders);
        }
        /// <summary>Invalid input counts, zero texture handles, dimensions and non-finite progress fail before any render.</summary>
        [Fact]
        public void Render_InvalidInputs_FailsBeforeGpuWork() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            using VfxEffectInstance instance = new VfxEffectInstance(renderer, effect, Shaders());
            Assert.Throws<ArgumentNullException>(() => instance.Render(null, 1, 1, 0));
            Assert.Throws<ArgumentException>(() => instance.Render(new long[] { 11 }, 1, 1, 0));
            Assert.Throws<ArgumentException>(() => instance.Render(new long[] { 11, 0 }, 1, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => instance.Render(new long[] { 11, 22 }, 0, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => instance.Render(new long[] { 11, 22 }, 1, -1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => instance.Render(new long[] { 11, 22 }, 1, 1, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => instance.Render(new long[] { 11, 22 }, 1, 1, float.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => instance.Render(new long[] { 11, 22 }, 1, 1, -0.1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => instance.Render(new long[] { 11, 22 }, 1, 1, 1.1f));
            Assert.Empty(renderer.RenderedPasses);
        }
        /// <summary>A non-finite authored default cannot cross the fixed32 GPU boundary even when structural validation allows it.</summary>
        [Fact]
        public void Construct_NonfiniteDefault_RejectsBeforeUploading() {
            RecordingVfxRenderManager renderer = new RecordingVfxRenderManager();
            using EffectAsset effect = Sample();
            effect.Parameters[0].DefaultValue = new float4(double.NaN, 0, 0, 0);

            Assert.Throws<InvalidDataException>(() => new VfxEffectInstance(renderer, effect, Shaders()));

            Assert.Empty(renderer.UploadedShaders);
        }
        /// <summary>Builds a real multi-pass definition with mixed target formats, reordered inputs and two parameter shapes.</summary>
        /// <returns>Valid effect definition borrowed by each instance.</returns>
        static EffectAsset Sample() {
            return new EffectAsset {
                EffectId = "runtime-instance",
                Inputs = new[] { new EffectInputAsset("Source", true), new EffectInputAsset("Mask", false) },
                Targets = new[] { new EffectTargetAsset("Half", 0.5f, EffectTargetFormat.Rgba16Float), new EffectTargetAsset("Small", 0.25f, EffectTargetFormat.Rgba8) },
                Passes = new[] {
                    new EffectPassAsset { ShaderPath = "blur.hshader", PixelEntryPoint = "BlurPS", Reads = new[] { "Mask", "Source" }, Writes = "Half", PassConstants = new float4(1, 0.25, 0, 0) },
                    new EffectPassAsset { ShaderPath = "shrink.hshader", PixelEntryPoint = "ShrinkPS", Reads = new[] { "Half", "Source" }, Writes = "Small", PassConstants = new float4(2, 0.5, 0, 0) },
                    new EffectPassAsset { ShaderPath = "blend.hshader", PixelEntryPoint = "BlendPS", Reads = new[] { "Small", "Half", "Mask" }, Writes = EffectAsset.OutputTargetName, PassConstants = new float4(3, 0.75, 0, 0) }
                },
                Parameters = new[] {
                    new EffectParameterAsset { Name = "Amount", Type = EffectParameterType.Float, DefaultValue = new float4(0.25, 0, 0, 0), Minimum = 0, Maximum = 1, Slot = 0 },
                    new EffectParameterAsset { Name = "Offset", Type = EffectParameterType.Float2, DefaultValue = new float4(-0.25, 0.5, 0, 0), Minimum = -1, Maximum = 1, Slot = 2 }
                }
            };
        }
        /// <summary>Builds the explicit per-pass shader assets borrowed only during pipeline upload.</summary>
        /// <returns>Shader definitions in the same order as the authored passes.</returns>
        static ShaderAsset[] Shaders() {
            return new[] { new ShaderAsset { Name = "blur" }, new ShaderAsset { Name = "shrink" }, new ShaderAsset { Name = "blend" } };
        }
    }
}
