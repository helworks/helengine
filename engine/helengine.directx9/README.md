# Direct3D 9.0c for Windows

This managed backend targets a single window on a hardware D3D9 device with hardware vertex processing and Shader Model 3. It never creates a Direct3D 11 device. Use the Windows D3D9 runtime, the engine SDK binaries for the current game, SharpDX.Direct3D9 4.0.1 and the SDK's SharpDX and D3DCompiler assemblies. The tested SDK uses 32-bit storage and arithmetic. The D3D9 GPU boundary uses floats.

## Core renderer

Create `DirectX9Renderer3D` with `Visible = true` for presentation, call `AddWindow` once with the HWND and pixel size, then initialize Core with the renderer and its `Render2D`. Use `Core.Update` and `Core.Draw` as usual. The HWND may stay hidden during tests. `MeasureSamples` issues a D3D9 occlusion query every 30 frames for each camera, before the overlay. The query measures passing samples including overdraw. It reads no pixels. Keeping it off avoids synchronizing with the GPU during normal play.

* Full-window perspective cameras and the standard ordered Core render queues are supported. Materials use `SetPrimaryTexture`. The shaders use diffuse RGBA8, UV0, four directional lights, an unlit option, alpha blending and per-material depth states. The lighting is an approximation. There are no PBR maps, shadows, mip generation or postprocessing.
* One indexed triangle list per submesh, with 16-bit or 32-bit input indices. Dynamic poses can refresh the data in existing buffers. Mesh topology must stay fixed. Release each owned runtime object before disposing the renderer.
* The 2D camera pass consumes Core glyphs, axis-aligned quads and solid rounded panels. Clipping, rotated sprites, panel borders, direct immediate-mode drawing and offscreen cameras are outside this subset.
* For projected geometry clients, `DirectX9Canvas` borrows a `DirectX9Surface`. Draw between a successful `Begin` and `End`. The surface owns the device. The client owns uploaded textures. Clients rebind their state each frame after temporary device loss. The implementation is windowed and fixed-size.

The renderer sends the tint and unlit switch to pixel registers c19 and c20. Materials never write vertex c20. Vertex transforms and the four directional lights occupy c0 through c19. The synthetic probe checks that switching a material preserves an existing vertex palette row.

## Regression

Use the paths returned by Sweet Storage for `$work` and a compatible SDK path in `$sdk`. Run in an interactive Windows session with access to the GPU. The form stays hidden. The test initializes a fresh hardware device, checks synthetic BGRA ordering, rejects out-of-range updates and invalid indices, draws a triangle, updates its pose without reallocating its buffer and moves it behind the camera. A successful test reports positive samples before the move and zero additional samples after it, with 31 completed presentations.

~~~powershell
$env:TMP = $env:TEMP = $env:TMPDIR = $env:HELWORKS_SWEET_TEMP = $env:DOTNET_CLI_HOME = $work
$env:NUGET_PACKAGES = $env:RestoreSources = "$HOME\.nuget\packages"
dotnet build "..\helengine.directx9.tests\helengine.directx9.tests.csproj" -c Release -m:1 --disable-build-servers --artifacts-path "$work\tests" "-p:CoreBin=$sdk" -p:HelengineRealStorageBits=32 -p:HelengineRealArithmeticBits=32
dotnet "$work\tests\bin\helengine.directx9.tests\release\helengine.directx9.tests.dll"
~~~

## Diffuse and command costs

Read `AdapterName` after `AddWindow`. It comes from the description of the adapter used by the device. `OnUnpresentedFrame` is called only after EndScene when presentation is disabled, with the completed color target still bound.

The 3D pass preserves camera and submesh order. It updates stream and index buffers together on model changes, uploads both object matrices in one register range, and compares each mutable material state with the last submitted value. The cache is reset at each camera boundary. Singular normal transforms use the identity returned by the Core so flattening a model along one axis does not discard a visible plane.

Diffuse textures arrive as straight RGBA8. The upload swaps R and B exactly once for A8R8G8B8 storage, with the input stride and device pitch handled separately. UV0 uses normalized coordinates, with wrap or clamp addressing and linear filtering. A binary alpha mask uses the same straight-alpha blend as other translucent material inputs. Set `BlendMode = MaterialBlendMode.AlphaBlend` and disable depth writes for these masks. The renderer does not infer a cutoff, coverage test or separate mask texture from color bytes. Opaque material draws ignore the source alpha when writing RGB.

The regression first samples synthetic colors of the private, non-presented test render target. It checks RGBA ordering, pitched writes, UV wrap and clamp, opaque and transparent texels, fractional coverage, lighting, an unlit material, a singular transform and a solid panel. It checks the overlay draw count for a panel followed by 300 glyphs sharing one atlas. The ordered batches have a capacity of 256 quads. This sample requires three overlay submissions.

`D3D9_COST` measures 384 mesh instances with six indexed submeshes each. Two warm-up batches precede seven measured batches of ten draws of the whole scene, each batch ending with a GPU completion query. The result is the median wall time per frame in milliseconds and average managed thread allocation in bytes. `shared` reuses one material. `alternating` changes sampler addressing, texture, depth writes and blending. The counter must agree with 2,304 indexed draws per frame. The timing path disables color readback, occlusion sampling and presentation. It measures this workload only. Do not extrapolate it to frame rate in a game.
