namespace helengine.vfx {
    /// <summary>
    /// Owns uploaded fullscreen passes and rendered output textures for one immutable borrowed effect definition.
    /// The borrowed renderer and effect must remain alive until this instance is disposed.
    /// </summary>
    public sealed class VfxEffectInstance : IDisposable {
        /// <summary>Backend borrowed for pipeline creation, synchronous draws and owned-resource release.</summary>
        readonly IVfxRenderManager Renderer;

        /// <summary>Immutable definition borrowed from the caller for this instance's complete lifetime.</summary>
        readonly EffectAsset Effect;

        /// <summary>Pipeline handles owned by this instance in authored pass order; zero denotes an uncreated slot.</summary>
        [NativeOwnedMember]
        long[] PassHandles;

        /// <summary>Owned fixed32 parameter slots replaced only after a complete successful parameter resolution.</summary>
        [NativeOwnedMember]
        float[] ParameterSlots;

        /// <summary>Final output texture owned until the next valid render begins or this instance is disposed.</summary>
        long OutputTexture;

        /// <summary>Whether owned resources have already been released.</summary>
        bool Disposed;

        /// <summary>Creates all pipelines for an immutable borrowed definition and borrows shaders only during upload.</summary>
        /// <param name="renderer">Renderer that must outlive this instance.</param>
        /// <param name="effect">Definition that must remain alive and unchanged until disposal.</param>
        /// <param name="passShaders">Shader assets in authored pass order, borrowed only for construction.</param>
        public VfxEffectInstance([NativeRetainsBorrow] IVfxRenderManager renderer, [NativeRetainsBorrow] EffectAsset effect, [NativeNoEscape] ShaderAsset[] passShaders) {
            if (renderer == null) {
                throw new ArgumentNullException(nameof(renderer));
            }
            if (effect == null) {
                throw new ArgumentNullException(nameof(effect));
            }
            if (passShaders == null) {
                throw new ArgumentNullException(nameof(passShaders));
            }
            VfxEffectValidator.Validate(effect);
            if (effect.Targets == null || effect.Parameters == null) {
                throw new InvalidDataException("Effect target and parameter declaration arrays must be present.");
            }
            if (passShaders.Length != effect.Passes.Length) {
                throw new ArgumentException("One shader asset is required for each authored effect pass.", nameof(passShaders));
            }
            for (int index = 0; index < passShaders.Length; index++) {
                if (passShaders[index] == null) {
                    throw new ArgumentException($"Effect pass {index} requires a shader asset.", nameof(passShaders));
                }
                if (effect.Passes[index].Reads == null) {
                    throw new InvalidDataException($"Effect pass {index} requires a read-name array.");
                }
            }

            Renderer = renderer;
            Effect = effect;
            PassHandles = new long[effect.Passes.Length];
            try {
                Dictionary<string, string> defaults = new Dictionary<string, string>(StringComparer.Ordinal);
                try {
                    ParameterSlots = ResolveParameters(defaults);
                } finally {
                    NativeOwnership.Delete(defaults);
                }
                for (int index = 0; index < effect.Passes.Length; index++) {
                    EffectPassAsset pass = effect.Passes[index];
                    bool highDynamicRange = pass.Writes != EffectAsset.OutputTargetName
                        && FindTarget(pass.Writes).Format == EffectTargetFormat.Rgba16Float;
                    long handle = Renderer.UploadEffectPass(passShaders[index], "FullscreenVS", pass.PixelEntryPoint, highDynamicRange);
                    if (handle == 0) {
                        throw new InvalidOperationException($"Renderer returned no pipeline for effect pass {index}.");
                    }
                    PassHandles[index] = handle;
                }
            } catch {
                Dispose();
                throw;
            }
        }

        /// <summary>Replaces resolved shader parameters using the effect's declared types, ranges and omitted-value defaults.</summary>
        /// <param name="values">Borrowed textual parameter overrides.</param>
        public void SetParameters([NativeNoEscape] IReadOnlyDictionary<string, string> values) {
            ThrowIfDisposed();
            float[] resolved = ResolveParameters(values);
            NativeOwnership.Release(ref ParameterSlots);
            ParameterSlots = resolved;
        }

        /// <summary>
        /// Executes authored passes, releases every intermediate after synchronous consumption, and retains the RGBA8 final output.
        /// Invalid arguments are rejected before releasing the previous output or submitting GPU work.
        /// </summary>
        /// <param name="externalInputs">Borrowed nonzero input textures in declared input order; the instance never releases them.</param>
        /// <param name="width">Positive main input and final output width.</param>
        /// <param name="height">Positive main input and final output height.</param>
        /// <param name="normalizedTime">Finite progress in the inclusive range zero to one.</param>
        /// <returns>A borrowed final texture handle, invalidated by the next valid render or disposal.</returns>
        public long Render([NativeNoEscape] long[] externalInputs, int width, int height, float normalizedTime) {
            ThrowIfDisposed();
            ValidateRenderArguments(externalInputs, width, height, normalizedTime);
            ReleaseOutput();
            long[] textures = new long[PassHandles.Length];
            Dictionary<string, long> readable = null;
            try {
                readable = new Dictionary<string, long>(StringComparer.Ordinal);
                for (int index = 0; index < externalInputs.Length; index++) {
                    readable.Add(Effect.Inputs[index].Name, externalInputs[index]);
                }
                for (int index = 0; index < Effect.Passes.Length; index++) {
                    EffectPassAsset pass = Effect.Passes[index];
                    long texture = RenderPass(index, pass, readable, width, height, normalizedTime);
                    if (texture == 0) {
                        throw new InvalidOperationException($"Renderer returned no texture for effect pass {index}.");
                    }
                    if (ContainsTexture(externalInputs, texture) || ContainsTexture(textures, texture)) {
                        throw new InvalidOperationException($"Renderer did not return a new owned texture for effect pass {index}.");
                    }
                    textures[index] = texture;
                    readable[pass.Writes] = texture;
                }
                OutputTexture = textures[textures.Length - 1];
                ReleaseTextures(textures, OutputTexture);
                return OutputTexture;
            } catch {
                ReleaseTextures(textures, 0);
                throw;
            } finally {
                NativeOwnership.Delete(readable);
                NativeOwnership.Delete(textures);
            }
        }

        /// <summary>Releases all instance-owned GPU resources and arrays without disposing either borrowed dependency.</summary>
        public void Dispose() {
            if (!Disposed) {
                Disposed = true;
                ReleaseOutput();
                if (PassHandles != null) {
                    for (int index = PassHandles.Length - 1; index >= 0; index--) {
                        long handle = PassHandles[index];
                        PassHandles[index] = 0;
                        if (handle != 0) {
                            Renderer.ReleaseEffectPass(handle);
                        }
                    }
                }
            }
            NativeOwnership.Release(ref PassHandles);
            NativeOwnership.Release(ref ParameterSlots);
        }

        /// <summary>Resolves and validates a complete owned fixed32 slot buffer before replacing the current parameters.</summary>
        /// <param name="values">Borrowed overrides interpreted by the existing effect parameter resolver.</param>
        /// <returns>An owned array of exactly sixteen finite shader values.</returns>
        [NativeOwnedReturn]
        float[] ResolveParameters([NativeNoEscape] IReadOnlyDictionary<string, string> values) {
            float[] slots = VfxParameterSlotResolver.Resolve(Effect, values);
            try {
                ValidateFiniteValues(slots);
                return slots;
            } catch {
                NativeOwnership.Delete(slots);
                throw;
            }
        }

        /// <summary>Finds the declared format and scale for a non-final authored pass target.</summary>
        /// <param name="name">Target name written by an intermediate pass.</param>
        /// <returns>A borrowed declaration owned by the effect definition.</returns>
        [NativeBorrowedReturn]
        EffectTargetAsset FindTarget(string name) {
            foreach (EffectTargetAsset target in Effect.Targets) {
                if (target.Name == name) {
                    return target;
                }
            }
            throw new InvalidDataException($"Effect '{Effect.EffectId}' writes undeclared target '{name}'.");
        }

        /// <summary>Builds one ordered texture-register sequence and canonical buffer, then returns the backend's owned output handle.</summary>
        /// <param name="index">Authored pass and pipeline index.</param>
        /// <param name="pass">Borrowed pass declaration.</param>
        /// <param name="readable">Current input and previously written target textures.</param>
        /// <param name="width">Main input width.</param>
        /// <param name="height">Main input height.</param>
        /// <param name="normalizedTime">Validated normalized clip progress.</param>
        /// <returns>The newly created output texture handle owned by the caller.</returns>
        long RenderPass(int index, EffectPassAsset pass, Dictionary<string, long> readable, int width, int height, float normalizedTime) {
            int targetWidth = width;
            int targetHeight = height;
            if (pass.Writes != EffectAsset.OutputTargetName) {
                EffectTargetAsset target = FindTarget(pass.Writes);
                targetWidth = Math.Max(1, (int)Math.Round(width * (double)target.Scale));
                targetHeight = Math.Max(1, (int)Math.Round(height * (double)target.Scale));
            }
            long[] inputs = new long[pass.Reads.Length];
            float[] constants = null;
            try {
                for (int slot = 0; slot < pass.Reads.Length; slot++) {
                    if (!readable.TryGetValue(pass.Reads[slot], out long texture) || texture == 0) {
                        throw new InvalidDataException($"Effect '{Effect.EffectId}' pass {index} has no texture named '{pass.Reads[slot]}'.");
                    }
                    inputs[slot] = texture;
                }
                constants = VfxFrameConstants.Build(normalizedTime, targetWidth, targetHeight, ParameterSlots, pass.PassConstants, width, height);
                ValidateFiniteValues(constants);
                return Renderer.RenderEffectPass(PassHandles[index], constants, inputs, targetWidth, targetHeight);
            } finally {
                NativeOwnership.Delete(constants);
                NativeOwnership.Delete(inputs);
            }
        }

        /// <summary>Rejects render arguments that cannot identify real textures, dimensions or normalized finite progress.</summary>
        /// <param name="externalInputs">Borrowed external texture handles.</param>
        /// <param name="width">Requested main input width.</param>
        /// <param name="height">Requested main input height.</param>
        /// <param name="normalizedTime">Requested clip progress.</param>
        void ValidateRenderArguments(long[] externalInputs, int width, int height, float normalizedTime) {
            if (externalInputs == null) {
                throw new ArgumentNullException(nameof(externalInputs));
            }
            if (externalInputs.Length != Effect.Inputs.Length) {
                throw new ArgumentException($"Effect '{Effect.EffectId}' needs {Effect.Inputs.Length} input textures.", nameof(externalInputs));
            }
            foreach (long input in externalInputs) {
                if (input == 0) {
                    throw new ArgumentException("Effect input textures must have nonzero handles.", nameof(externalInputs));
                }
                if (OutputTexture != 0 && input == OutputTexture) {
                    throw new ArgumentException("The current effect output cannot be reused as an external input because rendering replaces it.", nameof(externalInputs));
                }
            }
            if (width <= 0) {
                throw new ArgumentOutOfRangeException(nameof(width), "Effect width must be positive.");
            }
            if (height <= 0) {
                throw new ArgumentOutOfRangeException(nameof(height), "Effect height must be positive.");
            }
            if (!float.IsFinite(normalizedTime) || normalizedTime < 0 || normalizedTime > 1) {
                throw new ArgumentOutOfRangeException(nameof(normalizedTime), "Effect progress must be finite and between zero and one.");
            }
        }

        /// <summary>Checks a borrowed handle array without transferring its storage or retaining it across a GPU call.</summary>
        /// <param name="textures">Borrowed input or current-frame output handles.</param>
        /// <param name="texture">Handle whose ownership would overlap an existing resource.</param>
        /// <returns>True when the handle is already present in the supplied array.</returns>
        static bool ContainsTexture([NativeNoEscape] long[] textures, long texture) {
            foreach (long existing in textures) {
                if (existing == texture) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Rejects non-finite resolved parameters or pass constants before they cross the fixed32 GPU boundary.</summary>
        /// <param name="values">Borrowed values about to be submitted to the renderer.</param>
        static void ValidateFiniteValues([NativeNoEscape] float[] values) {
            foreach (float value in values) {
                if (!float.IsFinite(value)) {
                    throw new InvalidDataException("Effect shader values must be finite.");
                }
            }
        }

        /// <summary>Releases one frame's owned outputs except the final result explicitly retained by this instance.</summary>
        /// <param name="textures">Owned texture handles created during one render attempt.</param>
        /// <param name="retainedTexture">Final output to retain, or zero when rolling back every newly created texture.</param>
        void ReleaseTextures([NativeNoEscape] long[] textures, long retainedTexture) {
            for (int index = 0; index < textures.Length; index++) {
                long texture = textures[index];
                textures[index] = 0;
                if (texture != 0 && texture != retainedTexture) {
                    Renderer.ReleaseEffectTexture(texture);
                }
            }
        }

        /// <summary>Clears the retained final texture before returning its ownership to the renderer.</summary>
        void ReleaseOutput() {
            long texture = OutputTexture;
            OutputTexture = 0;
            if (texture != 0) {
                Renderer.ReleaseEffectTexture(texture);
            }
        }

        /// <summary>Prevents uploads or draws after resource ownership has ended.</summary>
        void ThrowIfDisposed() {
            if (Disposed) {
                throw new ObjectDisposedException(nameof(VfxEffectInstance));
            }
        }
    }
}
