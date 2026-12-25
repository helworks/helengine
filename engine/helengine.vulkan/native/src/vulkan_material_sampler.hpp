#pragma once
#include <vulkan/vulkan.h>
#include <stdexcept>

namespace helengine::vulkan {
/// <summary>Owns the default repeating linear material sampler independently of UI atlas and shadow samplers.</summary>
class VulkanMaterialSampler final {
public:
    /// <summary>Creates one sampler matching the desktop 3D default without changing sampled image ownership.</summary>
    explicit VulkanMaterialSampler(VkDevice device):Device(device) {
        const auto description=CreateInfo();
        if(vkCreateSampler(Device,&description,nullptr,&Sampler)!=VK_SUCCESS) throw std::runtime_error("vkCreateSampler(default 3D material) failed");
    }
    /// <summary>Releases the sampler after renderer snapshots and queued draws have been discarded.</summary>
    ~VulkanMaterialSampler() { Release(); }
    /// <summary>Prevents duplicate sampler ownership.</summary>
    VulkanMaterialSampler(const VulkanMaterialSampler&)=delete;
    /// <summary>Prevents duplicate sampler ownership through assignment.</summary>
    VulkanMaterialSampler& operator=(const VulkanMaterialSampler&)=delete;
    /// <summary>Describes wrap and trilinear defaults, with no anisotropy or comparison capability requirement.</summary>
    static VkSamplerCreateInfo CreateInfo() {
        VkSamplerCreateInfo result{VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO};
        result.magFilter=result.minFilter=VK_FILTER_LINEAR;
        result.mipmapMode=VK_SAMPLER_MIPMAP_MODE_LINEAR;
        result.addressModeU=result.addressModeV=result.addressModeW=VK_SAMPLER_ADDRESS_MODE_REPEAT;
        result.minLod=0.0f; result.maxLod=VK_LOD_CLAMP_NONE;
        return result;
    }
    /// <summary>Returns only the sampler portion consumed by a reflected standalone sampler descriptor.</summary>
    VkDescriptorImageInfo Descriptor() const {
        if(!Sampler) throw std::logic_error("Default material sampler has been released");
        return {Sampler,VK_NULL_HANDLE,VK_IMAGE_LAYOUT_UNDEFINED};
    }
    /// <summary>Destroys a successfully created sampler once, including explicit renderer disposal followed by destruction.</summary>
    void Release() noexcept { if(Sampler) { vkDestroySampler(Device,Sampler,nullptr); Sampler=VK_NULL_HANDLE; } }
private:
    /// <summary>Borrows the renderer device, which outlives native material resources.</summary>
    VkDevice Device;
    /// <summary>Owns the default 3D sampler until deterministic renderer disposal.</summary>
    VkSampler Sampler=VK_NULL_HANDLE;
};
}
