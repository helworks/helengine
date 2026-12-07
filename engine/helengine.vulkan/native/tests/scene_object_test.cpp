#include "vulkan_scene_object.hpp"
#include "vulkan_matrix_key.hpp"
#include <memory>
#include <stdexcept>
#include <iostream>
using namespace helengine::vulkan;
/// <summary>Reports object generation or configured-math ownership regressions.</summary>
static void Require(bool value,const char* message) {if(!value) throw std::runtime_error(message);}
/// <summary>Verifies immutable native object generations survive source replacement without capturing camera values.</summary>
int main() {
    auto world=::float4x4::get_Identity();
    auto original=std::make_shared<const VulkanSceneObject>(world,VulkanMatrixKey::Create(world),10,1);
    auto queued=original;
    Require(original->MatchesOwner(original->Key,10),"unchanged owner could not reuse native matrices");
    Require(!original->MatchesOwner(original->Key,11),"recycled drawable address and same world accepted a new entity owner");
    world.M41=Real(3);
    original=std::make_shared<const VulkanSceneObject>(world,VulkanMatrixKey::Create(world),10,2);
    Require(queued!=original && queued->Key!=original->Key && original->Generation>queued->Generation,"world mutation reused immutable generation");
    Require(queued->World.M41.ToSingle()==0 && original->World.M41.ToSingle()==3,"queued original world was overwritten");
    const auto identity=std::make_shared<const VulkanSceneObject>(::float4x4::get_Identity(),"identity",0,3);
    Require(VulkanSceneObject::SelectForDraw(original,identity,false)==original,"source geometry or single-source page lost its object transform");
    Require(VulkanSceneObject::SelectForDraw(original,identity,true)==identity,"baked geometry retained a source object transform");
    original.reset();
    Require(queued->Normal.M11.ToSingle()==1,"normal lifetime depended on current object owner");
    std::cout << "scene object contracts passed\n";
}
