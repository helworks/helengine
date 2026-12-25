#include "vulkan_material_sampler.hpp"
#include <iostream>
#include <stdexcept>
#include <type_traits>

namespace {
int Created=0,Destroyed=0;
bool Fail=false;
VkSamplerCreateInfo Received{};
void Check(bool value,const char* message) { if(!value) throw std::runtime_error(message); }
}
VKAPI_ATTR VkResult VKAPI_CALL vkCreateSampler(VkDevice,const VkSamplerCreateInfo* info,const VkAllocationCallbacks*,VkSampler* sampler) {
    Received=*info;
    if(Fail) return VK_ERROR_OUT_OF_HOST_MEMORY;
    ++Created; *sampler=reinterpret_cast<VkSampler>(static_cast<uintptr_t>(Created)); return VK_SUCCESS;
}
VKAPI_ATTR void VKAPI_CALL vkDestroySampler(VkDevice,VkSampler sampler,const VkAllocationCallbacks*) {
    Check(sampler!=VK_NULL_HANDLE,"Destroy null sampler"); ++Destroyed;
}
int main() {
    using helengine::vulkan::VulkanMaterialSampler;
    static_assert(!std::is_copy_constructible_v<VulkanMaterialSampler>);
    static_assert(!std::is_copy_assignable_v<VulkanMaterialSampler>);
    const auto d=VulkanMaterialSampler::CreateInfo();
    Check(d.sType==VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,"sType");
    Check(d.minFilter==VK_FILTER_LINEAR && d.magFilter==VK_FILTER_LINEAR && d.mipmapMode==VK_SAMPLER_MIPMAP_MODE_LINEAR,"filter");
    Check(d.addressModeU==VK_SAMPLER_ADDRESS_MODE_REPEAT && d.addressModeV==d.addressModeU && d.addressModeW==d.addressModeU,"repeatUVW");
    Check(!d.anisotropyEnable && !d.compareEnable && !d.unnormalizedCoordinates && d.minLod==0 && d.maxLod==VK_LOD_CLAMP_NONE,"portable default");
    {
        VulkanMaterialSampler sampler(VK_NULL_HANDLE);
        Check(Created==1 && Destroyed==0 && Received.addressModeU==VK_SAMPLER_ADDRESS_MODE_REPEAT,"creation");
        const auto descriptor=sampler.Descriptor();
        Check(descriptor.sampler!=VK_NULL_HANDLE && descriptor.imageView==VK_NULL_HANDLE,"standalone descriptor");
        sampler.Release(); sampler.Release();
        Check(Destroyed==1,"double release");
        bool rejected=false; try { sampler.Descriptor(); } catch(const std::logic_error&) { rejected=true; }
        Check(rejected,"post-disposal borrow");
    }
    Check(Destroyed==1,"destructor after release");
    { VulkanMaterialSampler sampler(VK_NULL_HANDLE); }
    Check(Created==2 && Destroyed==2,"automatic destruction");
    Fail=true; bool rejected=false;
    try { VulkanMaterialSampler sampler(VK_NULL_HANDLE); } catch(const std::runtime_error&) { rejected=true; }
    Check(rejected && Created==2 && Destroyed==2,"failure ownership");
    std::cout<<"MATERIAL_SAMPLER_CPU passed create=2 destroy=2 noVulkanDevice=true\n";
}
