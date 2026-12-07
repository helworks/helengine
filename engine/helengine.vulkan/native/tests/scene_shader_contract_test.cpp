#include "vulkan_scene_shader_contract.hpp"
#include <iostream>
using namespace helengine::vulkan;
/// <summary>Checks opt-in parsing and reflected ABI rejection before any GPU pipeline is allocated.</summary>
int main() {
 if(!VulkanSceneShaderContract::Enabled(nullptr) || VulkanSceneShaderContract::Enabled("0") || !VulkanSceneShaderContract::Enabled("1")) return 1;
 bool failed=false;try{VulkanSceneShaderContract::Enabled("yes");}catch(const std::invalid_argument&){failed=true;}if(!failed)return 2;
 std::vector<VulkanMaterialResource::Binding> legacy{{"TransformBuffer",{0,VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,VK_SHADER_STAGE_VERTEX_BIT,224}}};
 auto scene=legacy;scene[0].Layout.MinimumBytes=192;
 scene.push_back({"SceneFrameBuffer",{8,VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,VK_SHADER_STAGE_FRAGMENT_BIT,16}});
 scene.push_back({"SceneMaterialFlagsBuffer",{9,VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,VK_SHADER_STAGE_FRAGMENT_BIT,16}});
 VulkanSceneShaderContract::Validate(legacy,scene);
 std::vector<VulkanSceneShaderContract::Member> members{{"world","float4x4",0,64},{"worldViewProj","float4x4",64,64},{"normalMatrix","float4x4",128,64}};
 VulkanSceneShaderContract::ValidateMembers("TransformBuffer",members);
 members[1].Offset=0;failed=false;try{VulkanSceneShaderContract::ValidateMembers("TransformBuffer",members);}catch(const std::invalid_argument&){failed=true;}if(!failed)return 5;
 failed=false;try{VulkanSceneShaderContract::ValidateMembers("SceneFrameBuffer",{{"wrong","float4",0,16}});}catch(const std::invalid_argument&){failed=true;}if(!failed)return 6;

 scene[0].Layout.MinimumBytes=224;failed=false;try{VulkanSceneShaderContract::Validate(legacy,scene);}catch(const std::invalid_argument&){failed=true;}if(!failed)return 3;
 scene[0].Layout.MinimumBytes=192;scene[2].Layout.Slot=8;failed=false;try{VulkanSceneShaderContract::Validate(legacy,scene);}catch(const std::invalid_argument&){failed=true;}if(!failed)return 4;
 std::cout<<"PASS scene shader ABI selection and rejection\n";
}
