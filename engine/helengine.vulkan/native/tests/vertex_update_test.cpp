#include "vulkan_mesh_renderer.hpp"
#include "vulkan_renderer_2d.hpp"
#include <chrono>
#include <cstring>
#include <fstream>
#include <iostream>
#include <limits>
#include <stdexcept>

using namespace helengine::vulkan;

/// <summary>Rejects regressions in release builds without relying on disabled assertions.</summary>
void RequireVertexTest(bool value,const char* message) { if(!value) throw std::runtime_error(message); }

/// <summary>Requires an explicit validation/ownership rejection instead of accepting silent mutation.</summary>
template<class Action> void RequireVertexRejection(Action action) {
    bool rejected=false;try {action();} catch(const std::logic_error&) {rejected=true;}
    RequireVertexTest(rejected,"Invalid or pending vertex update was accepted.");
}

/// <summary>Reads only the shader fixture compiled by the ordinary native CMake target.</summary>
std::vector<uint32_t> VertexWords(const char* name) {
    std::ifstream input(std::string(HELENGINE_VULKAN_SHADER_ROOT)+"/"+name,std::ios::binary|std::ios::ate);
    if(!input) throw std::runtime_error("Vertex-update fixture shader missing.");
    const auto length=input.tellg();std::vector<uint32_t> result(static_cast<size_t>(length)/4);input.seekg(0);input.read(reinterpret_cast<char*>(result.data()),length);return result;
}

/// <summary>Queues separate resident submesh ranges and serializes all normal/UV attributes into actual GPU pixels.</summary>
std::vector<uint8_t> VertexPixels(VulkanMeshRenderer& renderer,VulkanRenderer2D& target,size_t mesh,size_t material,float mode) {
    const std::array<float,4> settings{mode,0,0,0};
    VulkanMeshRenderer::BufferBinding binding{0,std::vector<uint8_t>(sizeof(settings))};std::memcpy(binding.Bytes.data(),settings.data(),sizeof(settings));
    const std::array<VulkanMeshRenderer::BufferBinding,1> bindings{binding};
    renderer.QueueDraw(mesh,material,bindings,{},0,3);renderer.QueueDraw(mesh,material,bindings,{},3,3);
    renderer.RenderFrame(target.GetOutputImageView(),64,64,{0,0,0,1});target.BeginFrame({0,0,0,1},true);return target.EndFrameAndReadback();
}

/// <summary>Exercises real staging/fence lifetime, stable indexed submeshes, full attributes, rejections and repeated frames under validation.</summary>
int main() {
    try {
        VulkanContext context({},true,VK_API_VERSION_1_2);
        uint32_t frames=0,rejections=0;double updateSeconds=0;
        {
            VulkanRenderer2D target(context,64,64);VulkanMeshRenderer renderer(context);
            const std::array<VulkanMeshRenderer::Vertex,6> original{{
                {{-.9f,-.3f,.5f},{.2f,-.4f,.6f},{.25f,.75f}},{{-.3f,-.3f,.5f},{.2f,-.4f,.6f},{.25f,.75f}},{{-.6f,.3f,.5f},{.2f,-.4f,.6f},{.25f,.75f}},
                {{.3f,-.3f,.5f},{.2f,-.4f,.6f},{.25f,.75f}},{{.9f,-.3f,.5f},{.2f,-.4f,.6f},{.25f,.75f}},{{.6f,.3f,.5f},{.2f,-.4f,.6f},{.25f,.75f}}
            }};
            const std::array<uint32_t,6> indices{2,1,0,5,4,3};
            const auto source=renderer.UploadMesh(original,indices);
            VulkanMeshRenderer::MaterialState state;state.CullMode=0;
            const std::array<VulkanMeshRenderer::BindingLayout,1> layout{{{0,VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,VK_SHADER_STAGE_VERTEX_BIT,16}}};
            const auto material=renderer.UploadMaterial(VertexWords("vertex_update.vert.spv"),"main",VertexWords("vertex_update.frag.spv"),"main",layout,state);
            const auto baseline=VertexPixels(renderer,target,source,material,0);
            RequireVertexTest(renderer.GetLastVisibleSamples()>0,"Synthetic vertex fixture rendered no samples.");
            RequireVertexRejection([&]{renderer.UpdateMeshVertices(0,original);});++rejections;
            RequireVertexRejection([&]{renderer.UpdateMeshVertices(source,{});});++rejections;
            RequireVertexRejection([&]{renderer.UpdateMeshVertices(source,std::span(original).first(3));});++rejections;
            for(size_t channel=0;channel<3;++channel) {
                auto invalid=original;
                if(channel==0) invalid[4].Position[0]=std::numeric_limits<float>::quiet_NaN();
                else if(channel==1) invalid[4].Normal[1]=std::numeric_limits<float>::infinity();
                else invalid[4].Uv[0]=std::numeric_limits<float>::quiet_NaN();
                RequireVertexRejection([&]{renderer.UpdateMeshVertices(source,invalid);});++rejections;
            }
            RequireVertexTest(VertexPixels(renderer,target,source,material,0)==baseline,"A rejected pose changed resident GPU geometry.");
            const std::array<VulkanIndirectRange,2> ranges{{{0,3},{3,3}}};
            const auto alias=renderer.UploadIndirectPageForMesh(source,original,indices,ranges);
            RequireVertexRejection([&]{renderer.UpdateMeshVertices(source,original);});++rejections;
            RequireVertexRejection([&]{renderer.UpdateMeshVertices(alias,original);});++rejections;
            renderer.ReleaseMesh(alias);
            for(uint32_t frame=0;frame<12;++frame) {
                auto pose=original;
                for(auto& vertex:pose) {vertex.Position[0]+=.005f*frame;vertex.Position[1]+=.01f*frame;vertex.Normal[0]=.1f+.03f*frame;vertex.Uv[0]=.15f+.02f*frame;}
                const auto begin=std::chrono::steady_clock::now();renderer.UpdateMeshVertices(source,pose);updateSeconds+=std::chrono::duration<double>(std::chrono::steady_clock::now()-begin).count();
                const auto reference=renderer.UploadMesh(pose,indices);
                for(float mode:{0.f,1.f}) RequireVertexTest(VertexPixels(renderer,target,source,material,mode)==VertexPixels(renderer,target,reference,material,mode),"Resident update lost positions, normals, UVs or index/submesh order.");
                renderer.ReleaseMesh(reference);++frames;
            }
            VulkanMeshRenderer::BufferBinding binding{0,std::vector<uint8_t>(16)};
            const std::array<VulkanMeshRenderer::BufferBinding,1> bindings{binding};
            renderer.QueueDraw(source,material,bindings,{},0,3);
            RequireVertexRejection([&]{renderer.UpdateMeshVertices(source,original);});++rejections;
            RequireVertexRejection([&]{renderer.ReleaseMesh(source);});++rejections;
            renderer.DiscardFrame();renderer.UpdateMeshVertices(source,original);
            RequireVertexTest(VertexPixels(renderer,target,source,material,0)==baseline,"Discard/reuse did not restore the complete original pose.");
            renderer.ReleaseMesh(source);
            RequireVertexRejection([&]{renderer.UpdateMeshVertices(source,original);});++rejections;
            renderer.ReleaseMaterial(material);
        }
        RequireVertexTest(context.GetValidationErrorCount()==0,"Vertex update or destruction produced Vulkan validation errors.");
        std::cout<<"PASS resident_vertex_update frames="<<frames<<" rejections="<<rejections<<" validation_errors=0 mean_update_us="<<updateSeconds*1000000/frames<<" device="<<context.GetProperties().deviceName<<'\n';return 0;
    } catch(const std::exception& error) {std::cerr<<"FAIL resident_vertex_update "<<error.what()<<'\n';return 1;}
}
