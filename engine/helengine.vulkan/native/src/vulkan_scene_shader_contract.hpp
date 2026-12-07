#pragma once
#include "vulkan_material_resource.hpp"
#include <cstring>
#include <stdexcept>
namespace helengine::vulkan {
/// <summary>Validates the opt-in native scene ABI against the legacy reflected material interface.</summary>
class VulkanSceneShaderContract final {
public:
    /// <summary>Preserves the serialized member facts needed to reject same-size but incompatible shader records.</summary>
    struct Member {
        /// <summary>Names the authored value consumed by the unchanged shader calculations.</summary>
        std::string Name;
        /// <summary>Preserves the fixed float4 or float4x4 GPU type.</summary>
        std::string Type;
        /// <summary>Stores the reflected byte offset within this record.</summary>
        int Offset;
        /// <summary>Stores the complete reflected member extent.</summary>
        int Size;
    };
    /// <summary>Validates the precise member order and extent of each new scene ABI record.</summary>
    static void ValidateMembers(const std::string& name,const std::vector<Member>& members) {
        const bool object=name=="TransformBuffer",frame=name=="SceneFrameBuffer",flags=name=="SceneMaterialFlagsBuffer";
        if(!object && !frame && !flags) return;
        if(members.size()!=(object?3u:1u)) throw std::invalid_argument("Separated scene record has an invalid reflected member count.");
        const char* matrices[]={"world","worldViewProj","normalMatrix"};
        for(size_t index=0;index<members.size();++index) {
            const auto& member=members[index];
            if(member.Name!=(object?matrices[index]:frame?"cameraPosition":"materialFlags") || member.Type!=(object?"float4x4":"float4") || member.Offset!=(object?static_cast<int>(index*64):0) || member.Size!=(object?64:16)) throw std::invalid_argument("Separated scene shader member layout is incompatible.");
        }
    }
    /// <summary>Defaults the available native variant on and rejects ambiguous environment values.</summary>
    static bool Enabled(const char* value) {
        if(!value || std::strcmp(value,"1")==0) return true;
        if(std::strcmp(value,"0")==0) return false;
        throw std::invalid_argument("HELENGINE_VULKAN_SEPARATED_SCENE must be 0 or 1.");
    }
    /// <summary>Requires unchanged authored descriptors except the explicitly separated transform, camera and flags buffers.</summary>
    static void Validate(const std::vector<VulkanMaterialResource::Binding>& legacy,const std::vector<VulkanMaterialResource::Binding>& scene) {
        if(scene.size()!=legacy.size()+2) throw std::invalid_argument("Scene shader must preserve the legacy bindings and add exactly camera and flags.");
        bool transform=false,frame=false,flags=false;
        for(size_t index=0;index<scene.size();++index) {
            const auto& binding=scene[index];const auto& layout=binding.Layout;
            for(size_t previous=0;previous<index;++previous) if(scene[previous].Layout.Slot==layout.Slot || scene[previous].Name==binding.Name) throw std::invalid_argument("Scene shader repeats a descriptor identity.");
            if(layout.Set!=0 || layout.Count!=1) throw std::invalid_argument("Scene shader requires scalar set-zero resources.");
            if(binding.Name=="SceneFrameBuffer" || binding.Name=="SceneMaterialFlagsBuffer") {
                const bool camera=binding.Name=="SceneFrameBuffer";
                if(layout.Type!=VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER || layout.Slot!=(camera?8u:9u) || layout.MinimumBytes!=16) throw std::invalid_argument("Scene camera and flags must preserve their exact 16-byte ABI.");
                if(camera) frame=true;else flags=true;
                continue;
            }
            const VulkanMaterialResource::Binding* original=nullptr;
            for(const auto& candidate:legacy) if(candidate.Name==binding.Name) original=&candidate;
            if(!original) throw std::invalid_argument("Scene shader introduces an unknown authored resource.");
            const auto& prior=original->Layout;const bool object=binding.Name=="TransformBuffer";
            if(layout.Slot!=prior.Slot || layout.Type!=prior.Type || layout.ViewType!=prior.ViewType || layout.Stages!=prior.Stages || layout.MinimumBytes!=(object?192:prior.MinimumBytes)) throw std::invalid_argument("Scene shader changes the reflected authored resource contract.");
            if(object) {
                if(layout.Slot!=0 || layout.Type!=VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER || prior.MinimumBytes!=224) throw std::invalid_argument("Scene object buffer requires the original 224-byte transform ABI.");
                transform=true;
            }
        }
        if(!transform || !frame || !flags) throw std::invalid_argument("Scene shader lacks a required separated record.");
    }
};
}
