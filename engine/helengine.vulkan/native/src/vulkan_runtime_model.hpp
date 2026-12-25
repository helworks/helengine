#pragma once
#include "RuntimeModel.hpp"
#include <cstddef>
#include "vulkan_mesh_batcher.hpp"

namespace helengine::vulkan {
class VulkanRenderManager3D;
/// <summary>Associates generated model bounds and copied submesh metadata with one native indexed mesh owned by the Linux renderer.</summary>
class VulkanRuntimeModel final : public ::RuntimeModel {
public:
    /// <summary>Constructs the generated runtime model and records its validated uploaded mesh handle.</summary>
    VulkanRuntimeModel(VulkanRenderManager3D& owner,size_t mesh,size_t vertexCount) : Mesh(mesh),Owner(&owner),VertexCount(vertexCount) { }
    /// <summary>Updates complete position/normal/UV attributes through the owning renderer without rebuilding indices, submeshes or materials.</summary>
    bool TryUpdateSkinnedVertices(::ModelAsset* pose) override;
    /// <summary>Revokes future updates and releases pose staging before the generated model-owned metadata.</summary>
    void Dispose() override;
    /// <summary>Identifies the renderer-owned mesh; the wrapper never deletes GPU resources independently.</summary>
    size_t Mesh;
    /// <summary>Retains immutable source vertices/indices only when a configured batching mode can consume them.</summary>
    std::shared_ptr<const VulkanMeshBatcher::Geometry> BatchSource;
private:
    /// <summary>Lets the renderer validate and update its model without exposing mutable staging to consumers.</summary>
    friend class VulkanRenderManager3D;
    /// <summary>Borrows the model owner, which disposes every model before its native buffers retire.</summary>
    VulkanRenderManager3D* Owner;
    /// <summary>Preserves the initial indexed source's exact vertex count.</summary>
    size_t VertexCount;
    /// <summary>Allocates complete GPU32 pose staging only when this model first animates.</summary>
    std::vector<VulkanMeshRenderer::Vertex> PoseVertices;
    /// <summary>Retires immutable batching aliases once before accepting mutable source geometry.</summary>
    bool Mutable=false;
};
}
