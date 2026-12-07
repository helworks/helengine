#pragma once
#include "float4x4.hpp"
#include <string>
#include <memory>

namespace helengine::vulkan {
/// <summary>Owns immutable native object math independent of any camera; old generations survive queued draws.</summary>
class VulkanSceneObject final {
public:
    /// <summary>Captures exact configured scalar world values without conversion to GPU floats.</summary>
    const ::float4x4 World;
    /// <summary>Retains the configured-arithmetic inverse transpose, calculated once for this world generation.</summary>
    const ::float4x4 Normal;
    /// <summary>Identifies exact native world contents for generation reuse.</summary>
    const std::string Key;
    /// <summary>Distinguishes entity owners when an allocator reuses a drawable address with the same world matrix.</summary>
    const uint32_t EntityRuntimeId;
    /// <summary>Names this immutable generation without recycling identity when a world or owner changes.</summary>
    const uint64_t Generation;
    /// <summary>Constructs a complete camera-independent generation before it can be shared.</summary>
    VulkanSceneObject(::float4x4 world,std::string key,uint32_t entityRuntimeId,uint64_t generation):World(world),Normal(CreateNormal(world)),Key(std::move(key)),EntityRuntimeId(entityRuntimeId),Generation(generation) {}
    /// <summary>Reuses native matrix work only when both the live entity owner and exact native world are unchanged.</summary>
    bool MatchesOwner(const std::string& key,uint32_t entityRuntimeId) const {return Key==key && EntityRuntimeId==entityRuntimeId;}
    /// <summary>Selects identity only for geometry actually baked into world space; indirect source pages keep their object.</summary>
    static const std::shared_ptr<const VulkanSceneObject>& SelectForDraw(const std::shared_ptr<const VulkanSceneObject>& source,const std::shared_ptr<const VulkanSceneObject>& identity,bool baked) {
        return baked?identity:source;
    }
private:
    /// <summary>Uses engine arithmetic before the fixed GPU32 upload boundary.</summary>
    static ::float4x4 CreateNormal(::float4x4 world) {
        ::float4x4 normal;::float4x4::InverseTranspose__ref0_out1(world,normal);return normal;
    }
};
}
