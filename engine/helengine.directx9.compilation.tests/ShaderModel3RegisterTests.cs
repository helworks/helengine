using System.Buffers.Binary;
using Xunit;

namespace helengine.directx9.tests {
    /// <summary>Checks the edited SM3 interface against FXC's actual register layout before runtime upload.</summary>
    public sealed class ShaderModel3RegisterTests {
        /// <summary>Uses different physical ranges for row-major and column-major storage of the same nonsquare matrix.</summary>
        [Theory]
        [InlineData("row_major", 2)]
        [InlineData("column_major", 3)]
        public void MatrixFootprintRetainsItsMajorOrder(string order, int registers) {
            string source = $$"""
                uniform {{order}} float2x3 mapping : register(c4);
                float4 PS(float2 uv:TEXCOORD0):COLOR0 { return float4(mul(uv, mapping), 1); }
                """;
            ShaderBinding binding = Assert.Single(DirectX9ShaderCompilerTests.Compile(source, ShaderStage.Pixel).ProgramDefinition.Bindings);
            Assert.Equal(4, binding.Slot);
            Assert.Equal(registers * 16, binding.Size);
            ShaderConstantMember member = Assert.Single(binding.Members);
            Assert.Equal("float2x3", member.Type);
            Assert.Equal(0, member.Offset);
            Assert.Equal(registers * 16, member.Size);
        }

        /// <summary>Confirms that the declared tail of a partially used struct survives optimization and nested names remain unambiguous.</summary>
        [Fact]
        public void StructPaddingSurvivesTrailingFieldElimination() {
            const string source = """
                struct Pair { float4 scale; float4 tint; };
                struct Material { float4 anchor; Pair video; float4 unused; };
                uniform Material Surface : register(c8);
                float4 PS(float2 uv:TEXCOORD0):COLOR0 { return Surface.video.tint + Surface.anchor * uv.y; }
                """;
            ShaderBinding binding = Assert.Single(DirectX9ShaderCompilerTests.Compile(source, ShaderStage.Pixel).ProgramDefinition.Bindings);
            Assert.Equal("Surface", binding.Name);
            Assert.Equal(8, binding.Slot);
            Assert.Equal(64, binding.Size);
            Assert.Equal(new[] { "anchor", "video.scale", "video.tint", "unused" }, binding.Members.Select(member => member.Name));
            Assert.Equal(new[] { 0, 16, 32, 48 }, binding.Members.Select(member => member.Offset));
        }

        /// <summary>Represents a pair of independent decoded planes. Both halves of each SM3 sampler must map to one physical register.</summary>
        [Fact]
        public void TwoIndependentVideoTexturesRetainSeparateSamplerIdentities() {
            const string source = """
                sampler2D PrimaryFrame : register(s1);
                sampler2D SecondaryFrame : register(s4);
                float4 PS(float2 uv:TEXCOORD0):COLOR0 { return lerp(tex2D(PrimaryFrame,uv), tex2D(SecondaryFrame,uv), .5); }
                """;
            ShaderBinding[] bindings = DirectX9ShaderCompilerTests.Compile(source, ShaderStage.Pixel).ProgramDefinition.Bindings;
            Assert.Equal(4, bindings.Length);
            foreach (var type in new[] { ShaderResourceType.Sampler, ShaderResourceType.Texture2D }) {
                Assert.Equal(ShaderBindingPolicies.Default.GetSlot(type, 1),
                    Assert.Single(bindings, b => b.Name == "PrimaryFrame" && b.Type == type).Slot);
                Assert.Equal(ShaderBindingPolicies.Default.GetSlot(type, 4),
                    Assert.Single(bindings, b => b.Name == "SecondaryFrame" && b.Type == type).Slot);
            }
        }

        /// <summary>Rejects malformed metadata mapping two independent textures onto one stage-local hardware slot.</summary>
        [Fact]
        public void DuplicatePhysicalSamplerIsRejected() {
            const string source = """
                sampler2D firstFrame : register(s0);
                sampler2D secondFrame : register(s1);
                float4 PS(float2 uv:TEXCOORD0):COLOR0 { return tex2D(firstFrame,uv) + tex2D(secondFrame,uv); }
                """;
            byte[] bytes = DirectX9ShaderCompilerTests.Compile(source, ShaderStage.Pixel).Binary.Bytecode.ToArray();
            int table = Header(bytes);
            Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + 12)));
            int info = table + checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + 16)));
            bytes.AsSpan(info + 6, 2).CopyTo(bytes.AsSpan(info + 20 + 6, 2));
            Assert.Throws<InvalidDataException>(() => ShaderModel3ConstantTableReader.ReadBindings(bytes, ShaderBindingPolicies.Default));
        }

        /// <summary>Requires the type descriptor to match the compiler's scalar or vector dimensions.</summary>
        [Fact]
        public void MultirowVectorCannotBePackedAsOneRegister() {
            byte[] bytes = DirectX9ShaderCompilerTests.Compile(
                "float4 tint : register(c1); float4 PS():COLOR0 { return tint; }", ShaderStage.Pixel).Binary.Bytecode.ToArray();
            int table = Header(bytes);
            int info = table + checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + 16)));
            int type = table + checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(info + 12)));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(type + 4), 3);
            Assert.Throws<InvalidDataException>(() => ShaderModel3ConstantTableReader.ReadBindings(bytes, ShaderBindingPolicies.Default));
        }

        /// <summary>Requires each member to have one distinct name within a single reflected struct.</summary>
        [Fact]
        public void DuplicateStructFieldDoesNotAliasAnotherRegister() {
            const string source = """
                struct Scene { float4 scale; float4 tint; };
                uniform Scene surface : register(c8);
                float4 PS(float2 uv:TEXCOORD0):COLOR0 { return surface.tint + surface.scale * uv.y; }
                """;
            byte[] bytes = DirectX9ShaderCompilerTests.Compile(source, ShaderStage.Pixel).Binary.Bytecode.ToArray();
            int table = Header(bytes);
            int info = table + checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + 16)));
            int type = table + checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(info + 12)));
            Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(type + 10)));
            int fields = table + checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(type + 12)));
            bytes.AsSpan(fields, 4).CopyTo(bytes.AsSpan(fields + 8, 4));
            Assert.Throws<InvalidDataException>(() => ShaderModel3ConstantTableReader.ReadBindings(bytes, ShaderBindingPolicies.Default));
        }

        /// <summary>Ensures that logical arrays fit the stage even when only the first element is active.</summary>
        [Theory]
        [InlineData(222, true)]
        [InlineData(223, false)]
        public void LogicalPixelArrayIsCheckedAtTheLastHardwareRegister(ushort first, bool valid) {
            const string source = """
                uniform float4 tint[2] : register(c1);
                float4 PS(float2 uv:TEXCOORD0):COLOR0 { return tint[0] * uv.y; }
                """;
            byte[] bytes = DirectX9ShaderCompilerTests.Compile(source, ShaderStage.Pixel).Binary.Bytecode.ToArray();
            int table = Header(bytes);
            int info = table + checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(table + 16)));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(info + 6), first);
            if (valid) {
                ShaderBinding value = Assert.Single(ShaderModel3ConstantTableReader.ReadBindings(bytes, ShaderBindingPolicies.Default));
                Assert.Equal(first, value.Slot);
                Assert.Equal(32, value.Size);
            }
            else {
                Assert.Throws<InvalidDataException>(() => ShaderModel3ConstantTableReader.ReadBindings(bytes, ShaderBindingPolicies.Default));
            }
        }

        /// <summary>Locates the compiler table in test-produced bytecode before mutating one descriptor.</summary>
        static int Header(byte[] bytes) {
            for (int offset = 4; offset < bytes.Length - 4; offset += 4) {
                if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)) == 0x42415443u) {
                    return offset + 4;
                }
            }
            throw new InvalidDataException("No constant table found in the compiler fixture.");
        }
    }
}
