#include "vulkan_prepared_material.hpp"
#include <iostream>
using namespace helengine::vulkan;
/// <summary>Fails a material/scene lifetime invariant without requiring a Vulkan device.</summary>
static void Require(bool value,const char* message) { if(!value) throw std::runtime_error(message); }
/// <summary>Exercises camera-independent retained material identity and immutable shared payload lifetime.</summary>
int main() {
    auto bytes=std::make_shared<const std::vector<uint8_t>>(16,7);
    std::vector<VulkanMeshRenderer::BufferBinding> buffers{{3,{},bytes},{9,{},bytes}};
    auto snapshot=std::make_shared<const VulkanMeshMaterialSnapshot>(1,2,true,buffers,std::vector<VulkanMeshRenderer::BufferBinding>{},std::vector<VulkanMeshRenderer::ImageBinding>{},true,true,true);
    VulkanPreparedMaterial prepared;prepared.Publish(snapshot);prepared.RecordMaterialDependencies(5,3);
    Require(prepared.MatchesMaterialDependencies(5,3),"material guard missed");
    Require(!prepared.MatchesDependencies("world",1,5,3),"material guard accepted legacy camera dependency");
    for(uint64_t camera=1;camera<10;++camera) Require(prepared.Read(true,true,true,true)==snapshot && prepared.MatchesMaterialDependencies(5,3),"camera movement changed material identity");
    Require(!prepared.MatchesMaterialDependencies(6,3),"resource release reused guard");
    Require(!prepared.MatchesMaterialDependencies(5,2),"material flag mutation reused guard");
    const auto key=snapshot->State;const auto cache=snapshot->CacheState;
    bytes.reset();buffers.clear();
    Require(snapshot->Buffers[0].GetBytes()[0]==7 && snapshot->GetPayloadBytes()==32,"immutable shared material bytes lost ownership");
    auto changed=std::make_shared<const std::vector<uint8_t>>(16,8);
    VulkanMeshMaterialSnapshot next(1,2,true,{{3,{},changed},{9,{},changed}},{},{},true,true,true);
    Require(next.State!=key && next.CacheState!=cache,"shared bytes missing from material compatibility keys");
    Require(!prepared.Read(true,true,true,false),"scene preparation reused after normal-map fallback");
    auto legacySnapshot=std::make_shared<const VulkanMeshMaterialSnapshot>(1,2,true,std::vector<VulkanMeshRenderer::BufferBinding>{},std::vector<VulkanMeshRenderer::BufferBinding>{},std::vector<VulkanMeshRenderer::ImageBinding>{});
    prepared.Publish(legacySnapshot);prepared.RecordDependencies("legacy-world",1,5,3);
    Require(prepared.Read(true,true,true,false)==legacySnapshot && !prepared.Read(true,true,true,true),"legacy preparation reused as scene after flag toggle");
    prepared.Publish(snapshot);prepared.RecordMaterialDependencies(5,3);
    Require(prepared.Read(true,true,true,true)==snapshot,"scene mode could not resume after legacy fallback");
    prepared.InvalidateDependencies();Require(!prepared.MatchesMaterialDependencies(5,3),"failed refresh kept dependency guard");
    VulkanPreparedMaterial legacy;legacy.Publish(std::make_shared<const VulkanMeshMaterialSnapshot>(1,2,true,std::vector<VulkanMeshRenderer::BufferBinding>{},std::vector<VulkanMeshRenderer::BufferBinding>{},std::vector<VulkanMeshRenderer::ImageBinding>{}));
    bool rejected=false;try {legacy.RecordMaterialDependencies(5,3);} catch(const std::invalid_argument&) {rejected=true;}
    Require(rejected,"legacy accepted scene-only dependency API");
    std::cout << "scene material contracts passed\n";
}
