namespace helengine.vfx {
    /// <summary>
    /// Rejects effect definitions with inconsistent inputs, ordered passes, intermediate targets or packed parameters
    /// before any GPU resource is created, using the same rules in managed tools and the native runtime.
    /// </summary>
    public static class VfxEffectValidator {
        /// <summary>Validates the complete executable definition before shaders or targets are created.</summary>
        /// <param name="effect">Borrowed effect whose names, pass dependencies and parameter slots must be consistent.</param>
        /// <exception cref="InvalidDataException">The definition is inconsistent; the message identifies the failed rule.</exception>
        public static void Validate([NativeNoEscape] EffectAsset effect) {
            if (effect == null) {
                throw new ArgumentNullException(nameof(effect));
            }
            string id = effect.EffectId;
            if (string.IsNullOrWhiteSpace(id)) {
                throw new InvalidDataException("Effect requires an effect id.");
            }
            if (effect.EffectVersion < 1) {
                throw new InvalidDataException($"Effect '{id}' version must be at least 1.");
            }
            if (effect.Inputs == null || effect.Inputs.Length == 0) {
                throw new InvalidDataException($"Effect '{id}' must declare at least one input; the first is its main input.");
            }
            if (effect.Category != EffectCategory.Layer && effect.Category != EffectCategory.Transition) {
                throw new InvalidDataException($"Effect '{id}' has an unknown category.");
            }
            if (effect.Category == EffectCategory.Transition && effect.Inputs.Length != 2) {
                throw new InvalidDataException($"Transition '{id}' must declare exactly two inputs: the outgoing scene, then the incoming scene.");
            }
            if (effect.Passes == null || effect.Passes.Length == 0) {
                throw new InvalidDataException($"Effect '{id}' must declare at least one pass.");
            }

            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal) { EffectAsset.OutputTargetName };
            try {
                foreach (EffectInputAsset input in effect.Inputs) {
                    AddName(names, input == null ? null : input.Name, id);
                }
                if (effect.Targets != null) {
                    foreach (EffectTargetAsset target in effect.Targets) {
                        AddName(names, target == null ? null : target.Name, id);
                        if (!float.IsFinite(target.Scale) || target.Scale <= 0f || target.Scale > 1f) {
                            throw new InvalidDataException($"Effect '{id}' target '{target.Name}' scale must be greater than 0 and at most 1.");
                        }
                        if (target.Format != EffectTargetFormat.Rgba8 && target.Format != EffectTargetFormat.Rgba16Float) {
                            throw new InvalidDataException($"Effect '{id}' target '{target.Name}' has an unknown format.");
                        }
                    }
                }
                ValidatePasses(effect, id);
                ValidateParameters(effect, id);
            } finally {
                NativeOwnership.Delete(names);
            }
        }

        /// <summary>Adds one input or target name, rejecting blanks, duplicates and the reserved output name.</summary>
        /// <param name="names">Borrowed set of names declared so far.</param>
        /// <param name="name">Name to add without retaining any declaration object.</param>
        /// <param name="id">Effect identifier used in diagnostics.</param>
        static void AddName([NativeNoEscape] HashSet<string> names, string name, string id) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new InvalidDataException($"Effect '{id}' has an input or target without a name.");
            }
            if (!names.Add(name)) {
                throw new InvalidDataException($"Effect '{id}' declares '{name}' more than once or reuses the reserved '{EffectAsset.OutputTargetName}' name.");
            }
        }

        /// <summary>Checks ordered image dependencies and requires the final image to be written exactly by the last pass.</summary>
        /// <param name="effect">Borrowed definition whose pass dependencies are checked.</param>
        /// <param name="id">Effect identifier used in diagnostics.</param>
        static void ValidatePasses([NativeNoEscape] EffectAsset effect, string id) {
            HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> readable = null;
            try {
                readable = new HashSet<string>(StringComparer.Ordinal);
                if (effect.Targets != null) {
                    foreach (EffectTargetAsset target in effect.Targets) {
                        targets.Add(target.Name);
                    }
                }
                foreach (EffectInputAsset input in effect.Inputs) {
                    readable.Add(input.Name);
                }
                for (int index = 0; index < effect.Passes.Length; index++) {
                    EffectPassAsset pass = effect.Passes[index];
                    if (pass == null || string.IsNullOrWhiteSpace(pass.ShaderPath) || string.IsNullOrWhiteSpace(pass.PixelEntryPoint)) {
                        throw new InvalidDataException($"Effect '{id}' pass {index} requires a shader path and pixel entry point.");
                    }
                    if (Path.IsPathRooted(pass.ShaderPath) || HasParentDirectorySegment(pass.ShaderPath)) {
                        throw new InvalidDataException($"Effect '{id}' pass {index} shader path must stay inside its shader root.");
                    }
                    if (pass.Reads != null) {
                        foreach (string read in pass.Reads) {
                            if (!readable.Contains(read)) {
                                throw new InvalidDataException($"Effect '{id}' pass {index} reads '{read}' before it is an input or a written target.");
                            }
                        }
                    }
                    bool writesOutput = pass.Writes == EffectAsset.OutputTargetName;
                    if (!writesOutput && !targets.Contains(pass.Writes ?? string.Empty)) {
                        throw new InvalidDataException($"Effect '{id}' pass {index} writes undeclared target '{pass.Writes}'.");
                    }
                    if (ContainsName(pass.Reads, pass.Writes)) {
                        throw new InvalidDataException($"Effect '{id}' pass {index} cannot read and write '{pass.Writes}' at once.");
                    }
                    if (writesOutput != (index == effect.Passes.Length - 1)) {
                        throw new InvalidDataException($"Effect '{id}' must write '{EffectAsset.OutputTargetName}' exactly in its last pass.");
                    }
                    readable.Add(pass.Writes);
                }
            } finally {
                NativeOwnership.Delete(readable);
                NativeOwnership.Delete(targets);
            }
        }

        /// <summary>Checks whether a path contains a parent segment using both authored slash conventions.</summary>
        /// <param name="path">Shader path already checked for a rooted host path.</param>
        /// <returns>True for a complete parent-directory segment, including one separated by backslashes.</returns>
        static bool HasParentDirectorySegment(string path) {
            string[] segments = path.Replace('\\', '/').Split('/');
            try {
                return ContainsName(segments, "..");
            } finally {
                NativeOwnership.Delete(segments);
            }
        }

        /// <summary>Checks exact ordinal name membership while preserving absent-list semantics.</summary>
        /// <param name="names">Borrowed names, or null when no names were declared.</param>
        /// <param name="name">Name being compared.</param>
        /// <returns>True when the name is present in the supplied list.</returns>
        static bool ContainsName([NativeNoEscape] string[] names, string name) {
            if (names != null) {
                foreach (string entry in names) {
                    if (entry == name) {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Checks names, supported parameter shapes, ranges, defaults and nonoverlapping constant slots.</summary>
        /// <param name="effect">Borrowed effect whose parameters are checked.</param>
        /// <param name="id">Effect identifier used in diagnostics.</param>
        static void ValidateParameters([NativeNoEscape] EffectAsset effect, string id) {
            bool[] used = new bool[VfxFrameConstants.ParamSlotCount];
            HashSet<string> names = null;
            try {
                names = new HashSet<string>(StringComparer.Ordinal);
                if (effect.Parameters == null) {
                    return;
                }
                foreach (EffectParameterAsset parameter in effect.Parameters) {
                    if (parameter == null || string.IsNullOrWhiteSpace(parameter.Name) || !names.Add(parameter.Name)) {
                        throw new InvalidDataException($"Effect '{id}' has a parameter without a unique name.");
                    }
                    if (!IsSupportedParameterType(parameter.Type)) {
                        throw new InvalidDataException($"Effect '{id}' parameter '{parameter.Name}' has an unknown type.");
                    }
                    if (!float.IsFinite(parameter.Minimum) || !float.IsFinite(parameter.Maximum) || parameter.Minimum > parameter.Maximum) {
                        throw new InvalidDataException($"Effect '{id}' parameter '{parameter.Name}' has an invalid range.");
                    }
                    int count = VfxParameterLayout.SlotCount(parameter.Type);
                    if (parameter.Slot < 0 || parameter.Slot + count > VfxFrameConstants.ParamSlotCount) {
                        throw new InvalidDataException($"Effect '{id}' parameter '{parameter.Name}' does not fit in slots 0 to {VfxFrameConstants.ParamSlotCount - 1}.");
                    }
                    for (int slot = parameter.Slot; slot < parameter.Slot + count; slot++) {
                        if (used[slot]) {
                            throw new InvalidDataException($"Effect '{id}' parameter '{parameter.Name}' overlaps slot {slot}.");
                        }
                        used[slot] = true;
                    }
                    if (parameter.Type == EffectParameterType.Enum) {
                        int length = parameter.AllowedValues == null ? 0 : parameter.AllowedValues.Length;
                        if (length == 0 || parameter.DefaultValue.X < 0 || parameter.DefaultValue.X >= length || parameter.DefaultValue.X != Math.Floor(parameter.DefaultValue.X.ToDouble())) {
                            throw new InvalidDataException($"Effect '{id}' enum parameter '{parameter.Name}' needs allowed values and a valid default index.");
                        }
                    } else {
                        for (int component = 0; component < count; component++) {
                            float value = GetDefaultComponent(parameter, component);
                            if (value < parameter.Minimum || value > parameter.Maximum || (VfxParameterLayout.IsWholeNumber(parameter.Type) && value != Math.Floor(value))) {
                                throw new InvalidDataException($"Effect '{id}' parameter '{parameter.Name}' default is outside its declared range.");
                            }
                        }
                    }
                }
            } finally {
                NativeOwnership.Delete(names);
                NativeOwnership.Delete(used);
            }
        }

        /// <summary>Recognizes exactly the seven parameter shapes currently defined by the effect contract.</summary>
        /// <param name="type">Serialized or authored parameter shape.</param>
        /// <returns>True for the named values supported by the shared slot layout and resolver.</returns>
        static bool IsSupportedParameterType(EffectParameterType type) {
            return type == EffectParameterType.Float || type == EffectParameterType.Integer
                || type == EffectParameterType.Float2 || type == EffectParameterType.Float4
                || type == EffectParameterType.Color || type == EffectParameterType.Bool || type == EffectParameterType.Enum;
        }

        /// <summary>Reads one fixed32 default component without allocating a temporary vector array per parameter.</summary>
        /// <param name="parameter">Borrowed declaration containing the authored default vector.</param>
        /// <param name="component">Validated component index from zero through three.</param>
        /// <returns>The same fixed32 component used by GPU slot validation.</returns>
        static float GetDefaultComponent([NativeNoEscape] EffectParameterAsset parameter, int component) {
            switch (component) {
                case 0: return parameter.DefaultValue.X.ToSingle();
                case 1: return parameter.DefaultValue.Y.ToSingle();
                case 2: return parameter.DefaultValue.Z.ToSingle();
                case 3: return parameter.DefaultValue.W.ToSingle();
                default: throw new ArgumentOutOfRangeException(nameof(component));
            }
        }
    }
}
