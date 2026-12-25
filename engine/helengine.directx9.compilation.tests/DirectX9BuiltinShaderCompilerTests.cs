using helengine;
using helengine.directx9;
using Xunit;

namespace helengine.directx9.tests {
    /// <summary>Compiles the actual engine built-ins on the CPU and checks their shared logical material layout against compiled SM3 registers.</summary>
    public sealed class DirectX9BuiltinShaderCompilerTests {
        /// <summary>Both stages and every official standard variant retain real SM3 bytecode, resource identity and constant-member footprints.</summary>
        [Theory]
        [InlineData("SpriteBatchShader.hlsl")]
        [InlineData("EditorExact2DPreview.hlsl")]
        [InlineData("EditorWorldSpaceSpritePreview.hlsl")]
        [InlineData("ForwardStandardShader.hlsl")]
        public void BuiltinsCompileWithUnchangedLogicalLayouts(string filename) {
            string path=Path.Combine(AppContext.BaseDirectory,"shaders","builtin",filename);
            string source=File.ReadAllText(path);
            ShaderBinding[] logical=HlslShaderBindingParser.ParseBindings(source,ShaderBindingPolicies.Default,
                ShaderPlatformDefines.BuildDefines(ShaderCompileTarget.DirectX11,new ShaderModel(4,0),[]));
            string[] variants=filename=="ForwardStandardShader.hlsl"?["ForwardStandard","ForwardStandardShadowed","ShadowDepth","default","Mesh"]:["default"];
            foreach(string variant in variants) {
                ShaderDefine[] extra=variant=="ForwardStandardShadowed"?[new ShaderDefine("HELENGINE_STANDARD_SHADOWED","1")]:variant=="ShadowDepth"?[new ShaderDefine("HELENGINE_STANDARD_SHADOW_DEPTH","1")]:[];
                foreach(ShaderStage stage in new[]{ShaderStage.Vertex,ShaderStage.Pixel}) {
                    ShaderCompileResult result=Compile(path,source,stage,stage==ShaderStage.Pixel && variant=="ShadowDepth"?"ShadowDepthPS":stage==ShaderStage.Vertex?"VS":"PS",variant,extra);
                    Assert.Equal(stage==ShaderStage.Vertex?0xfffe0300u:0xffff0300u,BitConverter.ToUInt32(result.Binary.Bytecode));
                    foreach(ShaderBinding binding in result.ProgramDefinition.Bindings) {
                        if(binding.Type==ShaderResourceType.Sampler) {
                            // A legacy combined sampler takes the texture's identity; modern HLSL can share one sampler across several textures.
                            Assert.Contains(logical,item=>item.Name==binding.Name && (item.Type==ShaderResourceType.Texture2D || item.Type==ShaderResourceType.TextureCube)
                                && item.Slot-ShaderBindingPolicies.Default.GetSlot(item.Type,0)==binding.Slot-ShaderBindingPolicies.Default.GetSlot(ShaderResourceType.Sampler,0));
                            continue;
                        }
                        ShaderBinding expected=Assert.Single(logical,item=>item.Name==binding.Name && item.Type==binding.Type);
                        Assert.Equal(expected.Size,binding.Size);
                        Assert.Equal(expected.Members.Select(member=>member.Name+":"+member.Type+":"+member.Offset+":"+member.Size),
                            binding.Members.Select(member=>member.Name+":"+member.Type+":"+member.Offset+":"+member.Size));
                        if(binding.Type!=ShaderResourceType.ConstantBuffer)Assert.Equal(expected.Slot,binding.Slot);
                    }
                    if(stage==ShaderStage.Vertex) {
                        ShaderBinding transform=Assert.Single(result.ProgramDefinition.Bindings,binding=>binding.Type==ShaderResourceType.ConstantBuffer);
                        Assert.Equal(0,transform.Slot);
                        Assert.Equal(filename=="ForwardStandardShader.hlsl"?224:64,transform.Size);
                    }
                }
            }
        }

        /// <summary>The rounded sprite branch keeps its complete border/corner/alpha program without requiring a combined texture sampler.</summary>
        [Theory]
        [InlineData(ShaderStage.Vertex)]
        [InlineData(ShaderStage.Pixel)]
        public void RoundedSpritesCompileWithoutTextureBindings(ShaderStage stage) {
            string path=Path.Combine(AppContext.BaseDirectory,"shaders","builtin","SpriteBatchShader.hlsl");
            ShaderCompileResult result=Compile(path,File.ReadAllText(path),stage,stage==ShaderStage.Vertex?"VS":"PS","RoundedShape",[new ShaderDefine("HELENGINE_BATCH_ROUNDED","1")]);
            Assert.DoesNotContain(result.ProgramDefinition.Bindings,binding=>binding.Type==ShaderResourceType.Texture2D || binding.Type==ShaderResourceType.Sampler);
        }

        /// <summary>Uses the official target defines, debug/unoptimized cook options, include resolver and backend contract without constructing a graphics device.</summary>
        static ShaderCompileResult Compile(string path,string source,ShaderStage stage,string entryPoint,string variant,ShaderDefine[] extra) {
            ShaderModel model=new(3,0);
            ShaderCompileRequest request=new(new ShaderSourceInfo(path,source),Path.GetFileNameWithoutExtension(path)+"."+stage,entryPoint,stage,
                ShaderCompileTarget.DirectX9,model,variant,ShaderPlatformDefines.BuildDefines(ShaderCompileTarget.DirectX9,model,extra),
                new ShaderCompileOptions(ShaderBindingPolicies.Default,true,false,false));
            return new DirectX9ShaderBackend().Compile(request,new ShaderFilesystemIncludeResolver(Path.GetDirectoryName(path)));
        }
    }
}
