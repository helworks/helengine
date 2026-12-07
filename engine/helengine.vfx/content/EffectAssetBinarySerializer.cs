namespace helengine.vfx {
    /// <summary>
    /// Reads executable effect definitions directly from the current HELE asset format without invoking authoring serializers.
    /// </summary>
    public static class EffectAssetBinarySerializer {
        /// <summary>Minimum input bytes: an empty name length and one alpha requirement byte.</summary>
        const int InputMinimumBytes = sizeof(int) + sizeof(byte);

        /// <summary>Minimum target bytes: an empty name length, a fixed32 scale and a format identifier.</summary>
        const int TargetMinimumBytes = 2 * sizeof(int) + sizeof(float);

        /// <summary>Minimum pass bytes: three empty string lengths, an empty read-array count and four fixed32 constants.</summary>
        const int PassMinimumBytes = 4 * sizeof(int) + 4 * sizeof(float);

        /// <summary>Minimum parameter bytes: two empty string lengths, type, slot, enum count and six fixed32 values.</summary>
        const int ParameterMinimumBytes = 5 * sizeof(int) + 6 * sizeof(float);

        /// <summary>
        /// Reads and validates one effect, transferring its definition tree to the caller while leaving the stream open.
        /// </summary>
        /// <param name="stream">Borrowed stream containing the HELE header and effect payload.</param>
        /// <returns>An owned effect whose passes and parameter layout have passed runtime validation.</returns>
        [NativeOwnedReturn]
        public static EffectAsset Deserialize([NativeNoEscape] Stream stream) {
            if (stream == null) {
                throw new ArgumentNullException(nameof(stream));
            }

            EngineBinaryHeader header = EngineBinaryHeaderSerializer.Read(stream);
            try {
                if (header.FormatId != PackagedAssetBinarySerializer.FormatId) {
                    throw new InvalidOperationException($"Unsupported asset binary format id '{header.FormatId}'.");
                }
                if (header.RecordKind != (ushort)PackagedAssetBinarySerializer.RecordKind) {
                    throw new InvalidOperationException($"Unexpected effect asset record kind '{header.RecordKind}'.");
                }
                if ((EditorAssetBinaryValueKind)header.ValueKind != EditorAssetBinaryValueKind.EffectAsset) {
                    throw new InvalidOperationException($"Serialized asset value kind '{header.ValueKind}' is not an effect asset.");
                }
                if (header.Version != PackagedAssetBinarySerializer.CurrentVersion) {
                    throw new InvalidOperationException(
                        $"Effect asset binary version '{header.Version}' is unsupported; version '{PackagedAssetBinarySerializer.CurrentVersion}' is required. Regenerate the effect asset.");
                }

                using EngineBinaryReader reader = EngineBinaryReader.Create(stream, header.Endianness);
                reader.NumericPolicy = RealBinaryCodec.ReadAndValidatePolicy(reader, RealRepresentation.Policy);
                return ReadEffect(reader, stream);
            } finally {
                NativeOwnership.Delete(header);
            }
        }

        /// <summary>
        /// Decodes the shared identity and ordered effect declarations, releasing the tree if any read or validation fails.
        /// </summary>
        /// <param name="reader">Reader configured with the payload endianness and numeric policy.</param>
        /// <param name="stream">Borrowed payload stream used to check available bytes when seeking is supported.</param>
        /// <returns>An owned and validated effect definition.</returns>
        [NativeOwnedReturn]
        static EffectAsset ReadEffect([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            EffectAsset effect = new EffectAsset();
            try {
                effect.Id = ReadString(reader, stream);
                effect.RuntimeAssetId = unchecked((ulong)reader.ReadInt64());
                effect.AuthoringAssetId = ReadString(reader, stream);
                effect.FormerAuthoringAssetIds = ReadNames(reader, stream);
                effect.EffectId = ReadString(reader, stream);
                effect.DisplayName = ReadString(reader, stream);
                effect.EffectVersion = reader.ReadInt32();
                effect.DowngradeMode = (RendererFeatureDowngradeMode)reader.ReadInt32();
                effect.Category = (EffectCategory)reader.ReadInt32();
                effect.Inputs = ReadInputs(reader, stream);
                effect.Targets = ReadTargets(reader, stream);
                effect.Passes = ReadPasses(reader, stream);
                effect.Parameters = ReadParameters(reader, stream);
                VfxEffectValidator.Validate(effect);
                return effect;
            } catch {
                NativeOwnership.DisposeAndDelete(effect);
                throw;
            }
        }

        /// <summary>
        /// Reads one named image input after all of its scalar fields are available.
        /// </summary>
        /// <param name="reader">Reader positioned at an input declaration.</param>
        /// <param name="stream">Borrowed payload stream.</param>
        /// <returns>An owned image input declaration.</returns>
        [NativeOwnedReturn]
        static EffectInputAsset ReadInput([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            string name = ReadString(reader, stream);
            bool requiresAlpha = reader.ReadByte() != 0;
            return new EffectInputAsset(name, requiresAlpha);
        }

        /// <summary>
        /// Reads the fixed-width scale and format of one intermediate render target.
        /// </summary>
        /// <param name="reader">Reader positioned at a target declaration.</param>
        /// <param name="stream">Borrowed payload stream.</param>
        /// <returns>An owned intermediate target declaration.</returns>
        [NativeOwnedReturn]
        static EffectTargetAsset ReadTarget([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            string name = ReadString(reader, stream);
            float scale = reader.ReadSingle();
            EffectTargetFormat format = (EffectTargetFormat)reader.ReadInt32();
            return new EffectTargetAsset(name, scale, format);
        }

        /// <summary>
        /// Reads one ordered shader pass and releases its input-name array if a later field is truncated.
        /// </summary>
        /// <param name="reader">Reader positioned at a pass declaration.</param>
        /// <param name="stream">Borrowed payload stream.</param>
        /// <returns>An owned shader pass declaration.</returns>
        [NativeOwnedReturn]
        static EffectPassAsset ReadPass([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            EffectPassAsset pass = new EffectPassAsset();
            try {
                pass.ShaderPath = ReadString(reader, stream);
                pass.PixelEntryPoint = ReadString(reader, stream);
                pass.Reads = ReadNames(reader, stream);
                pass.Writes = ReadString(reader, stream);
                pass.PassConstants = reader.ReadFloat4();
                return pass;
            } catch {
                NativeOwnership.DisposeAndDelete(pass);
                throw;
            }
        }

        /// <summary>
        /// Reads one typed parameter using fixed32 default and range values and fixed-width type and slot fields.
        /// </summary>
        /// <param name="reader">Reader positioned at a parameter declaration.</param>
        /// <param name="stream">Borrowed payload stream.</param>
        /// <returns>An owned parameter declaration, including its enum names.</returns>
        [NativeOwnedReturn]
        static EffectParameterAsset ReadParameter([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            EffectParameterAsset parameter = new EffectParameterAsset();
            try {
                parameter.Name = ReadString(reader, stream);
                parameter.Description = ReadString(reader, stream);
                parameter.Type = (EffectParameterType)reader.ReadInt32();
                parameter.DefaultValue = reader.ReadFloat4();
                parameter.Minimum = reader.ReadSingle();
                parameter.Maximum = reader.ReadSingle();
                parameter.Slot = reader.ReadInt32();
                parameter.AllowedValues = ReadNames(reader, stream);
                return parameter;
            } catch {
                NativeOwnership.DisposeAndDelete(parameter);
                throw;
            }
        }

        /// <summary>Reads owned Input declarations and releases every completed declaration if a later read fails.</summary>
        /// <param name="reader">Borrowed reader positioned at the declaration-array count.</param>
        /// <param name="stream">Borrowed payload stream used for exact minimum-size bounds.</param>
        /// <returns>An owned declaration array, including an owned empty array when the serialized count is zero.</returns>
        [NativeOwnedReturn]
        static EffectInputAsset[] ReadInputs([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            int length = ReadRequiredArrayLength(reader, stream, InputMinimumBytes);
            EffectInputAsset[] values = new EffectInputAsset[length];
            try {
                for (int index = 0; index < values.Length; index++) {
                    values[index] = ReadInput(reader, stream);
                }
                return values;
            } catch {
                ReleaseDeclarations(values);
                throw;
            }
        }

        /// <summary>Reads owned Target declarations and releases every completed declaration if a later read fails.</summary>
        /// <param name="reader">Borrowed reader positioned at the declaration-array count.</param>
        /// <param name="stream">Borrowed payload stream used for exact minimum-size bounds.</param>
        /// <returns>An owned declaration array, including an owned empty array when the serialized count is zero.</returns>
        [NativeOwnedReturn]
        static EffectTargetAsset[] ReadTargets([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            int length = ReadRequiredArrayLength(reader, stream, TargetMinimumBytes);
            EffectTargetAsset[] values = new EffectTargetAsset[length];
            try {
                for (int index = 0; index < values.Length; index++) {
                    values[index] = ReadTarget(reader, stream);
                }
                return values;
            } catch {
                ReleaseDeclarations(values);
                throw;
            }
        }

        /// <summary>Reads owned Pass declarations and releases every completed declaration if a later read fails.</summary>
        /// <param name="reader">Borrowed reader positioned at the declaration-array count.</param>
        /// <param name="stream">Borrowed payload stream used for exact minimum-size bounds.</param>
        /// <returns>An owned declaration array, including an owned empty array when the serialized count is zero.</returns>
        [NativeOwnedReturn]
        static EffectPassAsset[] ReadPasses([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            int length = ReadRequiredArrayLength(reader, stream, PassMinimumBytes);
            EffectPassAsset[] values = new EffectPassAsset[length];
            try {
                for (int index = 0; index < values.Length; index++) {
                    values[index] = ReadPass(reader, stream);
                }
                return values;
            } catch {
                ReleaseDeclarations(values);
                throw;
            }
        }

        /// <summary>Reads owned Parameter declarations and releases every completed declaration if a later read fails.</summary>
        /// <param name="reader">Borrowed reader positioned at the declaration-array count.</param>
        /// <param name="stream">Borrowed payload stream used for exact minimum-size bounds.</param>
        /// <returns>An owned declaration array, including an owned empty array when the serialized count is zero.</returns>
        [NativeOwnedReturn]
        static EffectParameterAsset[] ReadParameters([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            int length = ReadRequiredArrayLength(reader, stream, ParameterMinimumBytes);
            EffectParameterAsset[] values = new EffectParameterAsset[length];
            try {
                for (int index = 0; index < values.Length; index++) {
                    values[index] = ReadParameter(reader, stream);
                }
                return values;
            } catch {
                ReleaseDeclarations(values);
                throw;
            }
        }

        /// <summary>Rejects absent required declaration lists after checking their exact minimum wire size.</summary>
        /// <param name="reader">Borrowed reader positioned at the declaration count.</param>
        /// <param name="stream">Borrowed payload stream used to validate available bytes.</param>
        /// <param name="minimumElementBytes">Smallest possible serialized declaration size.</param>
        /// <returns>A nonnegative declaration count safe to allocate for a seekable payload.</returns>
        static int ReadRequiredArrayLength([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream, int minimumElementBytes) {
            int length = ReadArrayLength(reader, stream, minimumElementBytes);
            if (length == -1) {
                throw new InvalidDataException("Effect asset declaration arrays must be present.");
            }
            return length;
        }

        /// <summary>Consumes a partially decoded declaration array and releases its completed elements and container.</summary>
        /// <typeparam name="T">Disposable declaration type owned by the array.</typeparam>
        /// <param name="values">Array whose cleanup responsibility transfers to this method after a read failure.</param>
        static void ReleaseDeclarations<T>([NativeTakesOwnership] T[] values) where T : class, IDisposable {
            for (int index = 0; index < values.Length; index++) {
                NativeOwnership.DisposeAndDelete(values[index]);
            }
            NativeOwnership.Delete(values);
        }

        /// <summary>
        /// Reads an optional list of identity, image or enum names, preserving the authoring format's empty-list semantics.
        /// </summary>
        /// <param name="reader">Reader positioned at the name-array count.</param>
        /// <param name="stream">Borrowed payload stream.</param>
        /// <returns>An owned array container, including an empty owned container when no names were serialized.</returns>
        [NativeOwnedReturn]
        static string[] ReadNames([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            int length = ReadArrayLength(reader, stream, sizeof(int));
            if (length <= 0) {
                return new string[0];
            }

            string[] values = new string[length];
            try {
                for (int index = 0; index < values.Length; index++) {
                    values[index] = ReadString(reader, stream);
                }
                return values;
            } catch {
                NativeOwnership.Delete(values);
                throw;
            }
        }

        /// <summary>
        /// Rejects negative counts and counts whose minimum declaration bytes cannot fit in a seekable payload.
        /// Nonseekable streams retain the shared binary reader's streaming contract without an invented format size limit.
        /// </summary>
        /// <param name="reader">Reader positioned at a signed array count.</param>
        /// <param name="stream">Borrowed payload stream used for available-byte checks.</param>
        /// <param name="minimumElementBytes">Smallest wire size of one declaration or an empty string's length prefix.</param>
        /// <returns>The serialized count, including minus one for an absent optional array.</returns>
        static int ReadArrayLength([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream, int minimumElementBytes) {
            int length = reader.ReadInt32();
            if (length < -1) {
                throw new InvalidOperationException("Array length cannot be negative.");
            }
            if (stream.CanSeek && length > (stream.Length - stream.Position) / minimumElementBytes) {
                throw new EndOfStreamException("The effect array count exceeds the remaining payload bytes.");
            }
            return length;
        }

        /// <summary>
        /// Checks string byte lengths against the actual seekable payload before using the shared UTF-8 decoder.
        /// Nonseekable streams are decoded directly through the existing binary reader contract.
        /// </summary>
        /// <param name="reader">Reader positioned at a string byte-length prefix.</param>
        /// <param name="stream">Borrowed payload stream used to check remaining bytes without allocating.</param>
        /// <returns>The decoded string using the standard HELE null and empty string semantics.</returns>
        static string ReadString([NativeNoEscape] EngineBinaryReader reader, [NativeNoEscape] Stream stream) {
            if (stream.CanSeek) {
                long position = stream.Position;
                int length = reader.ReadInt32();
                if (length > stream.Length - stream.Position) {
                    throw new EndOfStreamException("The effect string length exceeds the remaining payload bytes.");
                }
                stream.Position = position;
            }
            return reader.ReadString();
        }
    }
}
