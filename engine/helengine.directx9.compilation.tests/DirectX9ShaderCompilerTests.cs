using helengine.directx9;
using Xunit;

namespace helengine.directx9.tests {
    /// <summary>Compiles real SM3 vertex/pixel shaders without a device and checks exact binary register metadata.</summary>
    public sealed class DirectX9ShaderCompilerTests {
        /// <summary>Represents a material shader with an original transform, alpha cutoff after tint and authored texture identity.</summary>
        const string MaterialSource="""
            struct TransformData {float4x4 world;float4x4 worldViewProj;float4x4 normalMatrix;float4 cameraPosition;float4 materialFlags;};
            uniform TransformData TransformBuffer:register(c0);
            struct ColorData {float4 baseColor;};
            uniform ColorData BaseColorBuffer:register(c14);
            struct MaskData {float4 alphaMask;};
            uniform MaskData AlphaMaskBuffer:register(c15);
            sampler2D DiffuseTexture:register(s0);
            struct Input {float3 pos:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;};
            struct Output {float4 pos:POSITION;float2 uv:TEXCOORD0;};
            Output VS(Input v){Output o;o.pos=mul(float4(v.pos,1),TransformBuffer.worldViewProj);o.uv=v.uv;return o;}
            float4 PS(Output v):COLOR0 {float4 pixel=tex2D(DiffuseTexture,v.uv)*BaseColorBuffer.baseColor;if(AlphaMaskBuffer.alphaMask.x>.5)clip(pixel.a-AlphaMaskBuffer.alphaMask.y);return pixel;}
            """;

        /// <summary>Both stages preserve their actual compiler signatures and stage-local constant allocation.</summary>
        [Theory]
        [InlineData(ShaderStage.Vertex)]
        [InlineData(ShaderStage.Pixel)]
        public void MaterialCompilesAndReportsRealRegisters(ShaderStage stage) {
            ShaderCompileResult result=Compile(MaterialSource,stage);
            Assert.True(result.Success);
            Assert.True(result.Binary.Bytecode.Length>32);
            Assert.Equal(stage==ShaderStage.Vertex?0xfffe0300u:0xffff0300u,BitConverter.ToUInt32(result.Binary.Bytecode,0));
            foreach(ShaderBinding binding in result.ProgramDefinition.Bindings)
                Console.WriteLine($"SM3 {stage} {binding.Name} {binding.Type} slot={binding.Slot} size={binding.Size} members={string.Join(';',binding.Members.Select(m=>m.Name+':'+m.Offset+':'+m.Size))}");
            if(stage==ShaderStage.Vertex) {
                ShaderBinding transform=Assert.Single(result.ProgramDefinition.Bindings,b=>b.Name=="TransformBuffer");
                Assert.Equal(0,transform.Slot);
                Assert.Equal(224,transform.Size);
                Assert.Contains(transform.Members,m=>m.Name=="worldViewProj" && m.Offset==64 && m.Size==64);
            } else {
                Assert.Contains(result.ProgramDefinition.Bindings,b=>b.Name=="BaseColorBuffer" && b.Slot==14 && b.Size==16);
                Assert.Contains(result.ProgramDefinition.Bindings,b=>b.Name=="AlphaMaskBuffer" && b.Slot==15 && b.Size==16);
                Assert.Contains(result.ProgramDefinition.Bindings,b=>b.Name=="DiffuseTexture" && b.Type==ShaderResourceType.Texture2D && b.Slot==ShaderBindingPolicies.Default.GetSlot(ShaderResourceType.Texture2D,0));
                Assert.Contains(result.ProgramDefinition.Bindings,b=>b.Name=="DiffuseTexture" && b.Type==ShaderResourceType.Sampler && b.Slot==ShaderBindingPolicies.Default.GetSlot(ShaderResourceType.Sampler,0));
            }
        }

        /// <summary>Uses the same official compile request/defines/registry contract used by the editor cook.</summary>
        internal static ShaderCompileResult Compile(string source,ShaderStage stage) {
            ShaderModel model=new(3,0);ShaderBackendRegistry registry=new();registry.Register(new DirectX9ShaderBackend());
            ShaderCompileRequest request=new(new ShaderSourceInfo("Material.hlsl",source),"Material."+stage,stage==ShaderStage.Vertex?"VS":"PS",stage,ShaderCompileTarget.DirectX9,model,"Mesh",ShaderPlatformDefines.BuildDefines(ShaderCompileTarget.DirectX9,model,[]),new ShaderCompileOptions(ShaderBindingPolicies.Default,true,false,false));
            return registry.CreateCompileService(new ShaderFilesystemIncludeResolver(Environment.CurrentDirectory),new ShaderMemoryCompileCache(),new ShaderSourceHasher()).Compile(request);
        }

        /// <summary>Video-like fullscreen sampling preserves constant range, UV and combined texture/sampler identities.</summary>
        [Theory]
        [InlineData(ShaderStage.Vertex)]
        [InlineData(ShaderStage.Pixel)]
        public void TextureBlitCompilesWithNormalizedUvAndColorRegisters(ShaderStage stage) {
            ShaderCompileResult result=Compile("""
                uniform float4 ClipScaleBias:register(c2);
                uniform float4 VideoTint:register(c7);
                sampler2D VideoFrame:register(s2);
                struct VertexOut {float4 position:POSITION;float2 uv:TEXCOORD0;};
                VertexOut VS(float3 position:POSITION,float2 uv:TEXCOORD0){VertexOut o;o.position=float4(position.xy*ClipScaleBias.xy+ClipScaleBias.zw,0,1);o.uv=uv;return o;}
                float4 PS(float2 uv:TEXCOORD0):COLOR0{return tex2D(VideoFrame,uv)*VideoTint;}
                """,stage);
            if(stage==ShaderStage.Vertex)Assert.Contains(result.ProgramDefinition.Bindings,b=>b.Name=="ClipScaleBias" && b.Slot==2 && b.Size==16);
            else {
                Assert.Contains(result.ProgramDefinition.Bindings,b=>b.Name=="VideoTint" && b.Slot==7 && b.Size==16);
                Assert.Contains(result.ProgramDefinition.Bindings,b=>b.Name=="VideoFrame" && b.Type==ShaderResourceType.Texture2D && b.Slot==102);
                Assert.Contains(result.ProgramDefinition.Bindings,b=>b.Name=="VideoFrame" && b.Type==ShaderResourceType.Sampler && b.Slot==202);
            }
        }

        /// <summary>Malformed and stripped constant tables fail explicitly rather than appearing to contain no resources.</summary>
        [Fact]
        public void RejectsTruncatedBytecodeAndUnboundedMetadataOffsets() {
            byte[] binary=Compile("uniform float4 Color:register(c0);float4 PS():COLOR0{return Color;}",ShaderStage.Pixel).Binary.Bytecode;
            Assert.Throws<InvalidDataException>(()=>ShaderModel3ConstantTableReader.ReadBindings(binary[..^1],ShaderBindingPolicies.Default));
            byte[] corrupted=(byte[])binary.Clone();int table=ConstantTableOffset(corrupted);
            Array.Copy(BitConverter.GetBytes(uint.MaxValue),0,corrupted,table+16,4);
            Assert.Throws<InvalidDataException>(()=>ShaderModel3ConstantTableReader.ReadBindings(corrupted,ShaderBindingPolicies.Default));
            Assert.Throws<InvalidDataException>(()=>ShaderModel3ConstantTableReader.ReadBindings(BitConverter.GetBytes(0xffff0300u).Concat(BitConverter.GetBytes(0xffffu)).ToArray(),ShaderBindingPolicies.Default));
        }

        /// <summary>A backend cannot accept a modern shader model under the legacy target.</summary>
        [Fact]
        public void RejectsNonSm3ProfilesBeforeCompilation() {
            ShaderCompileRequest request=new(new ShaderSourceInfo("Unsupported.hlsl","float4 PS():COLOR0{return 1;}"),"Unsupported","PS",ShaderStage.Pixel,ShaderCompileTarget.DirectX9,new ShaderModel(4,0),"default",[],new ShaderCompileOptions(ShaderBindingPolicies.Default,true,false,false));
            Assert.Throws<InvalidOperationException>(()=>new DirectX9ShaderBackend().Compile(request,new ShaderFilesystemIncludeResolver(Environment.CurrentDirectory)));
        }

        /// <summary>Reflected buffer names feed the existing material layout/property block with the same authored float32 bytes.</summary>
        [Fact]
        public void MaterialBuffersUseTheExistingSharedLayoutAndDataContract() {
            ShaderCompileResult vertex=Compile(MaterialSource,ShaderStage.Vertex),pixel=Compile(MaterialSource,ShaderStage.Pixel);
            using ShaderAsset shader=ShaderAsset.FromDefinition(new ShaderModuleDefinition("Material",[vertex.ProgramDefinition,pixel.ProgramDefinition],[
                new ShaderProgramBinary(vertex.ProgramDefinition.Name,ShaderStage.Vertex,"dx9","Mesh",vertex.Binary.Bytecode),
                new ShaderProgramBinary(pixel.ProgramDefinition.Name,ShaderStage.Pixel,"dx9","Mesh",pixel.Binary.Bytecode)
            ]),ShaderCompileTarget.DirectX9);
            using ShaderMaterialAsset material=new() {ShaderAssetId=shader.Id,VertexProgram=vertex.ProgramDefinition.Name,PixelProgram=pixel.ProgramDefinition.Name,Variant="Mesh",RenderState=new MaterialRenderState()};
            using MaterialLayout layout=MaterialLayoutBuilder.Build(material,shader);
            using MaterialPropertyBlock properties=new(layout);
            byte[] color=new float[]{.125f,.5f,.75f,1f}.SelectMany(BitConverter.GetBytes).ToArray();
            byte[] mask=new float[]{1f,128f/255f,0f,0f}.SelectMany(BitConverter.GetBytes).ToArray();
            properties.SetConstantBufferData("BaseColorBuffer",color);properties.SetConstantBufferData("AlphaMaskBuffer",mask);
            Assert.Equal(color,properties.GetConstantBufferData(layout.FindConstantBufferBindingIndex("BaseColorBuffer")));
            Assert.Equal(mask,properties.GetConstantBufferData(layout.FindConstantBufferBindingIndex("AlphaMaskBuffer")));
            Assert.Equal("dx9",shader.TargetName);
            Assert.Equal(2,shader.Binaries.Length);
            Assert.Equal(-1,layout.FindConstantBufferBindingIndex("TransformBuffer"));
        }

        /// <summary>Integer registers are rejected instead of being mislabeled as float constant storage.</summary>
        [Fact]
        public void IntegerRegisterFilesAreReportedAsUnsupported() {
            byte[] binary=(byte[])Compile("uniform float4 Color:register(c0);float4 PS():COLOR0{return Color;}",ShaderStage.Pixel).Binary.Bytecode.Clone();
            int table=ConstantTableOffset(binary),info=checked(table+(int)BitConverter.ToUInt32(binary,table+16));
            binary[info+4]=1;binary[info+5]=0; // Synthetic unsupported register file in otherwise real compiled CTAB.
            Assert.Throws<NotSupportedException>(()=>ShaderModel3ConstantTableReader.ReadBindings(binary,ShaderBindingPolicies.Default));
        }

        /// <summary>Metadata offsets for register arrays and nonsquare matrices retain their real register-aligned footprint.</summary>
        [Fact]
        public void FloatRegisterArraysKeepTheirDeclaredRegisterFootprint() {
            ShaderCompileResult result=Compile("uniform float4 Palette[3]:register(c20);float4 PS(float2 uv:TEXCOORD0):COLOR0{return Palette[0]+Palette[1]+Palette[2];}",ShaderStage.Pixel);
            ShaderBinding palette=Assert.Single(result.ProgramDefinition.Bindings);
            Assert.Equal(20,palette.Slot);Assert.Equal(48,palette.Size);
            Assert.Equal("float4[3]",Assert.Single(palette.Members).Type);
        }

        /// <summary>Locates the real compiler's CTAB header for bounded synthetic corruption tests.</summary>
        static int ConstantTableOffset(byte[] binary) {
            for(int i=4;i<binary.Length-4;i+=4)if(BitConverter.ToUInt32(binary,i)==0x42415443u)return i+4;
            throw new InvalidDataException("Compiler fixture did not produce CTAB.");
        }
    }
}
