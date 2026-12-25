using SharpDX.D3DCompiler;
using SharpDX.Direct3D;

namespace helengine.directx9 {
    /// <summary>Compiles actual Shader Model 3 programs through FXC and reads their compiled CTAB register layout.</summary>
    public sealed class DirectX9ShaderBackend : ShaderBackendBase {
        /// <summary>Registers only verified vertex/pixel Shader Model 3 support, independent of graphics-device creation.</summary>
        public DirectX9ShaderBackend():base(ShaderCompileTarget.DirectX9,new ShaderBackendCapabilities(new ShaderModel(3,0),new ShaderModel(3,0),[ShaderStage.Vertex,ShaderStage.Pixel],false),"DirectX9") {}

        /// <summary>Compiles one real legacy HLSL entrypoint with engine defines, includes and requested diagnostic/optimization flags.</summary>
        /// <param name="request">Validated SM3 vertex/pixel request.</param>
        /// <param name="includeResolver">Existing engine include resolver.</param>
        /// <param name="diagnostics">FXC warnings associated with the original source file.</param>
        /// <returns>Unmodified D3D9 bytecode including compiler-emitted CTAB metadata.</returns>
        protected override byte[] CompileBytecode(ShaderCompileRequest request,IShaderIncludeResolver includeResolver,out ShaderCompileDiagnostic[] diagnostics) {
            ShaderFlags flags=ShaderFlags.EnableBackwardsCompatibility;
            if(request.Options.GenerateDebugInfo)flags|=ShaderFlags.Debug;
            if(request.Options.TreatWarningsAsErrors)flags|=ShaderFlags.WarningsAreErrors;
            flags|=request.Options.Optimize?ShaderFlags.OptimizationLevel3:ShaderFlags.SkipOptimization;
            ShaderMacro[] macros=request.Defines.Select(define=>new ShaderMacro(define.Name,define.Value)).ToArray();
            using DirectX9ShaderIncludeAdapter include=new(includeResolver,request.Source.Path);
            using CompilationResult result=ShaderBytecode.Compile(request.Source.Source,request.EntryPoint,request.ShaderModel.GetProfile(request.Stage),flags,EffectFlags.None,macros,include,request.Source.Path);
            if(result.HasErrors || result.Bytecode==null || result.Bytecode.Data==null || result.Bytecode.Data.Length==0)
                throw new InvalidOperationException("DirectX9 shader compilation failed: "+result.Message);
            diagnostics=string.IsNullOrWhiteSpace(result.Message)?[]:[new ShaderCompileDiagnostic(ShaderDiagnosticSeverity.Warning,result.Message.Trim(),request.Source.Path,0,0)];
            return result.Bytecode.Data;
        }

        /// <summary>Describes registers actually allocated in the binary rather than assuming modern cbuffer slots equal legacy c-registers.</summary>
        /// <param name="request">Compile request naming this program and its variants.</param>
        /// <param name="bytecode">Real FXC output read without modification.</param>
        /// <returns>Program definition using shared material binding and constant-member metadata.</returns>
        protected override ShaderProgramDefinition BuildProgramDefinition(ShaderCompileRequest request,byte[] bytecode) {
            return new ShaderProgramDefinition(request.ProgramName,request.Stage,request.EntryPoint,
                ShaderModel3ConstantTableReader.ReadBindings(bytecode,request.Options.BindingPolicy),[],[],BuildVariants(request));
        }
    }
}
