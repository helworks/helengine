#include "vulkan_runtime_model.hpp"
#include "vulkan_render_manager_3d.hpp"

namespace helengine::vulkan {
bool VulkanRuntimeModel::TryUpdateSkinnedVertices(::ModelAsset* pose) {
    return Owner && Owner->TryUpdateSkinnedModel(*this,pose);
}
void VulkanRuntimeModel::Dispose() {
    Owner=nullptr;PoseVertices.clear();
    ::RuntimeModel::Dispose();
}
}
