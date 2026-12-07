using helengine.files;

namespace helengine.vfx.tests {
    /// <summary>
    /// Exercises the runtime boundary using bytes written by the actual authoring serializer and a real content registry.
    /// </summary>
    public class EffectAssetRuntimeContentTests {
        /// <summary>
        /// A runtime load retains identity and every executable effect field, including all supported parameter shapes.
        /// </summary>
        [Fact]
        public void Deserialize_EditorAsset_PreservesCompleteDefinition() {
            using EffectAsset original = Sample();
            using MemoryStream stream = new MemoryStream(Serialize(original));

            using EffectAsset restored = EffectAssetBinarySerializer.Deserialize(stream);

            Assert.Equal(original.Id, restored.Id);
            Assert.Equal(original.RuntimeAssetId, restored.RuntimeAssetId);
            Assert.Equal(original.AuthoringAssetId, restored.AuthoringAssetId);
            Assert.Equal(original.FormerAuthoringAssetIds, restored.FormerAuthoringAssetIds);
            Assert.Equal(original.EffectId, restored.EffectId);
            Assert.Equal(original.DisplayName, restored.DisplayName);
            Assert.Equal(original.EffectVersion, restored.EffectVersion);
            Assert.Equal(original.DowngradeMode, restored.DowngradeMode);
            Assert.Equal(original.Category, restored.Category);
            Assert.Equal(original.Inputs.Length, restored.Inputs.Length);
            for (int index = 0; index < original.Inputs.Length; index++) {
                Assert.Equal(original.Inputs[index].Name, restored.Inputs[index].Name);
                Assert.Equal(original.Inputs[index].RequiresAlpha, restored.Inputs[index].RequiresAlpha);
            }
            EffectTargetAsset target = Assert.Single(restored.Targets);
            Assert.Equal(original.Targets[0].Name, target.Name);
            Assert.Equal(original.Targets[0].Scale, target.Scale);
            Assert.Equal(original.Targets[0].Format, target.Format);
            Assert.Equal(original.Passes.Length, restored.Passes.Length);
            for (int index = 0; index < original.Passes.Length; index++) {
                Assert.Equal(original.Passes[index].ShaderPath, restored.Passes[index].ShaderPath);
                Assert.Equal(original.Passes[index].PixelEntryPoint, restored.Passes[index].PixelEntryPoint);
                Assert.Equal(original.Passes[index].Reads, restored.Passes[index].Reads);
                Assert.Equal(original.Passes[index].Writes, restored.Passes[index].Writes);
                AssertVector(original.Passes[index].PassConstants, restored.Passes[index].PassConstants);
            }
            Assert.Equal(original.Parameters.Length, restored.Parameters.Length);
            for (int index = 0; index < original.Parameters.Length; index++) {
                EffectParameterAsset expected = original.Parameters[index];
                EffectParameterAsset actual = restored.Parameters[index];
                Assert.Equal(expected.Name, actual.Name);
                Assert.Equal(expected.Description, actual.Description);
                Assert.Equal(expected.Type, actual.Type);
                AssertVector(expected.DefaultValue, actual.DefaultValue);
                Assert.Equal(expected.Minimum, actual.Minimum);
                Assert.Equal(expected.Maximum, actual.Maximum);
                Assert.Equal(expected.Slot, actual.Slot);
                Assert.Equal(expected.AllowedValues, actual.AllowedValues);
            }
            Assert.True(stream.CanRead);
        }

        /// <summary>
        /// Runtime streams that cannot seek retain the same decoding contract as seekable packaged content.
        /// </summary>
        [Fact]
        public void Deserialize_NonseekableStream_PreservesDefinition() {
            using MemoryStream compressed = new MemoryStream();
            using (System.IO.Compression.DeflateStream writer = new System.IO.Compression.DeflateStream(compressed, System.IO.Compression.CompressionMode.Compress, true)) {
                writer.Write(Serialize(Sample()));
            }
            compressed.Position = 0;
            using System.IO.Compression.DeflateStream stream = new System.IO.Compression.DeflateStream(compressed, System.IO.Compression.CompressionMode.Decompress);
            Assert.False(stream.CanSeek);

            using EffectAsset restored = EffectAssetBinarySerializer.Deserialize(stream);

            Assert.Equal("runtime-transition", restored.EffectId);
            Assert.Equal(7, restored.Parameters.Length);
            Assert.Equal(new[] { "Half", "Incoming", "Source" }, restored.Passes[1].Reads);
        }

        /// <summary>
        /// Corrupt HELE identity, format, record, value kind and stale version fail before payload interpretation.
        /// </summary>
        [Theory]
        [InlineData(0, 0, "HELE")]
        [InlineData(6, 255, "format id")]
        [InlineData(8, 255, "record kind")]
        [InlineData(10, 255, "not an effect asset")]
        [InlineData(5, 0, "Regenerate")]
        public void Deserialize_InvalidHeader_Throws(int offset, byte value, string message) {
            byte[] bytes = Serialize(Sample());
            bytes[offset] = value;
            using MemoryStream stream = new MemoryStream(bytes);

            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => EffectAssetBinarySerializer.Deserialize(stream));

            Assert.Contains(message, failure.Message);
        }

        /// <summary>
        /// Truncation at every byte boundary is rejected, including partial nested passes and parameter arrays.
        /// </summary>
        [Fact]
        public void Deserialize_TruncatedAsset_ThrowsAtEveryBoundary() {
            byte[] bytes = Serialize(Sample());
            for (int length = 0; length < bytes.Length; length++) {
                using MemoryStream stream = new MemoryStream(bytes, 0, length);
                Assert.Throws<EndOfStreamException>(() => EffectAssetBinarySerializer.Deserialize(stream));
            }
        }

        /// <summary>
        /// Impossible string and array lengths are rejected against available bytes before allocating their containers.
        /// </summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Deserialize_ImpossibleDeclaredLength_ThrowsBeforeAllocation(bool arrayLength) {
            byte[] bytes = Serialize(Sample());
            using MemoryStream source = new MemoryStream(bytes);
            EngineBinaryHeader header = EngineBinaryHeaderSerializer.Read(source);
            using EngineBinaryReader reader = EngineBinaryReader.Create(source, header.Endianness);
            reader.NumericPolicy = RealBinaryCodec.ReadAndValidatePolicy(reader, RealRepresentation.Policy);
            if (arrayLength) {
                reader.ReadString();
                reader.ReadInt64();
                reader.ReadString();
            }
            int offset = checked((int)source.Position);
            Array.Copy(BitConverter.GetBytes(int.MaxValue), 0, bytes, offset, sizeof(int));
            using MemoryStream stream = new MemoryStream(bytes);

            Assert.Throws<EndOfStreamException>(() => EffectAssetBinarySerializer.Deserialize(stream));
        }

        /// <summary>
        /// A count of one with fewer bytes than one minimal declaration fails before reading any element fields.
        /// Minimum sizes come from the real editor writer so the assertion follows the selected numeric policy.
        /// </summary>
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void Deserialize_DeclarationCannotFit_RejectsBeforeReadingElement(int declarationIndex) {
            using EffectAsset effect = Sample();
            if (declarationIndex <= 0) {
                effect.Inputs = Array.Empty<EffectInputAsset>();
            }
            if (declarationIndex <= 1) {
                effect.Targets = Array.Empty<EffectTargetAsset>();
            }
            if (declarationIndex <= 2) {
                effect.Passes = Array.Empty<EffectPassAsset>();
            }
            effect.Parameters = Array.Empty<EffectParameterAsset>();
            byte[] empty = Serialize(effect);
            int countOffset = empty.Length - (4 - declarationIndex) * sizeof(int);
            if (declarationIndex == 0) {
                effect.Inputs = new[] { new EffectInputAsset() };
            } else if (declarationIndex == 1) {
                effect.Targets = new[] { new EffectTargetAsset() };
            } else if (declarationIndex == 2) {
                effect.Passes = new[] { new EffectPassAsset { Writes = string.Empty } };
            } else {
                effect.Parameters = new[] { new EffectParameterAsset() };
            }
            byte[] complete = Serialize(effect);
            int minimumElementBytes = complete.Length - empty.Length;
            using MemoryStream completeStream = new MemoryStream(complete);
            Assert.Throws<InvalidDataException>(() => EffectAssetBinarySerializer.Deserialize(completeStream));
            Assert.Equal(complete.Length, completeStream.Position);
            byte[] bytes = new byte[countOffset + sizeof(int) + minimumElementBytes - 1];
            Array.Copy(empty, bytes, countOffset);
            Array.Copy(BitConverter.GetBytes(1), 0, bytes, countOffset, sizeof(int));
            using MemoryStream stream = new MemoryStream(bytes);

            Assert.Throws<EndOfStreamException>(() => EffectAssetBinarySerializer.Deserialize(stream));

            Assert.Equal(countOffset + sizeof(int), stream.Position);
        }

        /// <summary>
        /// Structural authoring errors are rejected by runtime validation even when the editor can encode them.
        /// </summary>
        [Theory]
        [InlineData(0, "before")]
        [InlineData(1, "scale")]
        [InlineData(2, "overlaps")]
        public void Deserialize_InvalidDefinition_Throws(int invalidCase, string message) {
            EffectAsset effect = Sample();
            if (invalidCase == 0) {
                effect.Passes[0].Reads = new[] { "Half" };
            } else if (invalidCase == 1) {
                effect.Targets[0].Scale = 0;
            } else {
                effect.Parameters[1].Slot = effect.Parameters[0].Slot;
            }
            using MemoryStream stream = new MemoryStream(Serialize(effect));

            InvalidDataException failure = Assert.Throws<InvalidDataException>(() => EffectAssetBinarySerializer.Deserialize(stream));

            Assert.Contains(message, failure.Message);
        }

        /// <summary>
        /// Runtime precision must match the cooked numeric policy before any configurable vector values are read.
        /// </summary>
        [Fact]
        public void Deserialize_MismatchedNumericPolicy_ThrowsRegenerationGuidance() {
            using MemoryStream stream = new MemoryStream();
            NumericPrecisionPolicy policy = new NumericPrecisionPolicy(RealRepresentation.Policy.StorageBits == 32 ? 64 : 32, 32);
            EditorAssetBinarySerializer.Serialize(stream, Sample(), policy);
            stream.Position = 0;

            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => EffectAssetBinarySerializer.Deserialize(stream));

            Assert.Contains("Regenerate", failure.Message);
        }

        /// <summary>
        /// Explicit module registration resolves authored and cooked extensions and may be called repeatedly.
        /// </summary>
        [Theory]
        [InlineData(".heffect")]
        [InlineData(".hasset")]
        public void Register_ContentManager_LoadsRealAssetAndAllowsRepeatedRegistration(string extension) {
            string root = Path.Combine("/tmp/helengine/gevo/macos/managed", "vfx-content-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {
                File.WriteAllBytes(Path.Combine(root, "effect" + extension), Serialize(Sample()));
                using ContentManager manager = new ContentManager(new HostFileSystemContentStreamSource(root));
                VfxRuntimeContentRegistration.Register(manager);
                VfxRuntimeContentRegistration.Register(manager);

                using EffectAsset byExtension = manager.Load<EffectAsset>("effect" + extension);
                using EffectAsset byId = manager.Load<EffectAsset>("effect" + extension, VfxRuntimeContentRegistration.EffectAssetProcessorId);

                Assert.Equal("runtime-transition", byExtension.EffectId);
                Assert.Equal(byExtension.EffectId, byId.EffectId);
                Assert.True(manager.IsProcessorRegistered(VfxRuntimeContentRegistration.EffectAssetProcessorId));
            } finally {
                Directory.Delete(root, true);
            }
        }

        /// <summary>
        /// Registration follows the shader convention of preserving an existing processor with the same stable id.
        /// </summary>
        [Fact]
        public void Register_ExistingProcessorId_IsPreserved() {
            using ContentManager manager = new ContentManager(new HostFileSystemContentStreamSource("/tmp/helengine/gevo/macos/managed"));
            manager.RegisterProcessor(VfxRuntimeContentRegistration.EffectAssetProcessorId, new EffectAssetContentProcessor());

            VfxRuntimeContentRegistration.Register(manager);

            Assert.Throws<InvalidOperationException>(() => manager.Load<EffectAsset>("missing.heffect"));
            Assert.Throws<InvalidOperationException>(() => manager.RegisterProcessor(VfxRuntimeContentRegistration.EffectAssetProcessorId, new EffectAssetContentProcessor()));
        }

        /// <summary>
        /// Another processor already claiming the effect extension remains a visible registration failure.
        /// </summary>
        [Fact]
        public void Register_ConflictingDefaultProcessor_Throws() {
            using ContentManager manager = new ContentManager(new HostFileSystemContentStreamSource("/tmp/helengine/gevo/macos/managed"));
            manager.RegisterProcessor("custom.effect", new EffectAssetContentProcessor(), new[] { EffectAsset.FileExtension });

            Assert.Throws<InvalidOperationException>(() => VfxRuntimeContentRegistration.Register(manager));
        }

        /// <summary>
        /// The processor exposes both typed and boxed contracts while refusing a missing stream or registry.
        /// </summary>
        [Fact]
        public void Processor_UsesRuntimeReaderAndRejectsMissingArguments() {
            EffectAssetContentProcessor processor = new EffectAssetContentProcessor();
            using MemoryStream stream = new MemoryStream(Serialize(Sample()));
            using EffectAsset asset = Assert.IsType<EffectAsset>(((IContentProcessor)processor).ReadObject(stream));

            Assert.Equal(typeof(EffectAsset), processor.OutputType);
            Assert.Equal("runtime-transition", asset.EffectId);
            Assert.Throws<ArgumentNullException>(() => processor.Read(null));
            Assert.Throws<ArgumentNullException>(() => EffectAssetBinarySerializer.Deserialize(null));
            Assert.Throws<ArgumentNullException>(() => VfxRuntimeContentRegistration.Register(null));
        }

        /// <summary>
        /// Compares all configurable numeric components without assuming a particular Real storage width.
        /// </summary>
        /// <param name="expected">Authoring vector.</param>
        /// <param name="actual">Runtime vector.</param>
        static void AssertVector(float4 expected, float4 actual) {
            Assert.Equal(expected.X, actual.X);
            Assert.Equal(expected.Y, actual.Y);
            Assert.Equal(expected.Z, actual.Z);
            Assert.Equal(expected.W, actual.W);
        }

        /// <summary>
        /// Uses the real authoring serializer rather than recreating the runtime reader's field layout in tests.
        /// </summary>
        /// <param name="effect">Definition to encode.</param>
        /// <returns>Current HELE asset bytes.</returns>
        static byte[] Serialize(EffectAsset effect) {
            using MemoryStream stream = new MemoryStream();
            EditorAssetBinarySerializer.Serialize(stream, effect);
            return stream.ToArray();
        }

        /// <summary>
        /// Builds a valid transition with every parameter type, two inputs and ordered dependent shader passes.
        /// </summary>
        /// <returns>Complete authoring definition.</returns>
        static EffectAsset Sample() {
            return new EffectAsset {
                Id = "effects/runtime-transition",
                RuntimeAssetId = 0xfedcba9876543210ul,
                AuthoringAssetId = new string('a', 32),
                FormerAuthoringAssetIds = new[] { new string('b', 32), new string('c', 32) },
                EffectId = "runtime-transition",
                DisplayName = "Runtime Transition",
                EffectVersion = 3,
                DowngradeMode = RendererFeatureDowngradeMode.Drop,
                Category = EffectCategory.Transition,
                Inputs = new[] { new EffectInputAsset("Source", true), new EffectInputAsset("Incoming", false) },
                Targets = new[] { new EffectTargetAsset("Half", 0.375f, EffectTargetFormat.Rgba16Float) },
                Passes = new[] {
                    new EffectPassAsset { ShaderPath = "shaders/Blur.hlsl", PixelEntryPoint = "HorizontalPS", Reads = new[] { "Source" }, Writes = "Half", PassConstants = new float4(0.125, -0.25, 0.5, 1) },
                    new EffectPassAsset { ShaderPath = "shaders/Blend.hlsl", PixelEntryPoint = "BlendPS", Reads = new[] { "Half", "Incoming", "Source" }, Writes = EffectAsset.OutputTargetName, PassConstants = new float4(0.75, 1.25, -2.5, 4) }
                },
                Parameters = new[] {
                    new EffectParameterAsset { Name = "Amount", Description = "Blend amount.", Type = EffectParameterType.Float, DefaultValue = new float4(0.375, 0, 0, 0), Minimum = 0, Maximum = 1, Slot = 0 },
                    new EffectParameterAsset { Name = "Count", Type = EffectParameterType.Integer, DefaultValue = new float4(3, 0, 0, 0), Minimum = 1, Maximum = 8, Slot = 1 },
                    new EffectParameterAsset { Name = "Offset", Type = EffectParameterType.Float2, DefaultValue = new float4(-0.5, 0.25, 0, 0), Minimum = -1, Maximum = 1, Slot = 2 },
                    new EffectParameterAsset { Name = "Bounds", Type = EffectParameterType.Float4, DefaultValue = new float4(-2, -1, 1, 2), Minimum = -4, Maximum = 4, Slot = 4 },
                    new EffectParameterAsset { Name = "Tint", Type = EffectParameterType.Color, DefaultValue = new float4(0.125, 0.25, 0.5, 0.75), Minimum = 0, Maximum = 1, Slot = 8 },
                    new EffectParameterAsset { Name = "Enabled", Type = EffectParameterType.Bool, DefaultValue = new float4(1, 0, 0, 0), Minimum = 0, Maximum = 1, Slot = 12 },
                    new EffectParameterAsset { Name = "Mode", Type = EffectParameterType.Enum, DefaultValue = new float4(1, 0, 0, 0), Slot = 13, AllowedValues = new[] { "Linear", "Smooth" } }
                }
            };
        }
    }
}
