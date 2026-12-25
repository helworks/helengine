#include "vulkan_render_manager_3d.hpp"
#include "vulkan_render_manager_2d.hpp"
#include "vulkan_renderer_2d.hpp"
#include "vulkan_runtime_model.hpp"
#include "ModelAsset.hpp"
#include "RuntimeSubmesh.hpp"
#include <iostream>
#include <limits>
#include <stdexcept>

using namespace helengine::vulkan;

/// <summary>Rejects failed generated-to-native contract checks without release-build assert dependence.</summary>
void RequireSkinnedModel(bool value,const char* message) { if(!value) throw std::runtime_error(message); }

/// <summary>Uses actual generated ModelAsset/RuntimeModel types and the ordinary renderer with both batching modes enabled.</summary>
int main() {
    try {
        VulkanContext context({},true,VK_API_VERSION_1_2);
        {
            VulkanRenderer2D target(context,32,32);VulkanRenderManager2D ui(target);VulkanRenderManager3D scene(target,ui);
            VulkanMeshBatchingSettings settings;settings.StaticEnabled=true;settings.StaticBudgetBytes=1024*1024;settings.DynamicEnabled=true;settings.DynamicMaxVertices=1024;settings.DynamicBudgetBytes=1024*1024;scene.ConfigureMeshBatching(settings);
            ::ModelAsset pose;pose.set_Id("synthetic:skinned-model");
            Array<::float3> positions(3),normals(3),shortNormals(1);Array<::float2> uv(3);Array<uint16_t> indices(3);
            positions[0]=::float3(-.5f,-.5f,.5f);positions[1]=::float3(.5f,-.5f,.5f);positions[2]=::float3(0,.5f,.5f);
            for(int32_t index=0;index<3;++index) {normals[index]=::float3(.1f,.2f,.9f);uv[index]=::float2(.25f,.75f);indices[index]=index;}
            pose.Positions=&positions;pose.Normals=&normals;pose.TexCoords=&uv;pose.Indices16=&indices;pose.BoundsMin=::float3(-.5f,-.5f,.5f);pose.BoundsMax=::float3(.5f,.5f,.5f);
            auto* model=dynamic_cast<VulkanRuntimeModel*>(scene.BuildModelFromRaw(&pose));auto* peer=dynamic_cast<VulkanRuntimeModel*>(scene.BuildModelFromRaw(&pose));
            RequireSkinnedModel(model && peer && model->BatchSource && peer->BatchSource,"Batched source setup failed.");
            const size_t identity=model->Mesh;auto* parts=model->get_Submeshes();auto* first=(*parts)[0];const auto retainedPeer=peer->BatchSource;
            RequireSkinnedModel(!model->TryUpdateSkinnedVertices(nullptr),"Null pose accepted.");
            pose.Normals=&shortNormals;RequireSkinnedModel(!model->TryUpdateSkinnedVertices(&pose),"Mismatched normals accepted.");pose.Normals=&normals;
            pose.TexCoords=nullptr;RequireSkinnedModel(!model->TryUpdateSkinnedVertices(&pose),"Missing UV attributes accepted.");pose.TexCoords=&uv;
            normals[1].Y=std::numeric_limits<float>::quiet_NaN();RequireSkinnedModel(!model->TryUpdateSkinnedVertices(&pose),"NaN generated normal accepted.");normals[1].Y=.2f;
            RequireSkinnedModel(model->BatchSource && model->Mesh==identity && model->get_Submeshes()==parts,"Rejected pose changed source ownership.");
            // A pose's index channel is deliberately unusable: the resident model must never consume it.
            indices[0]=UINT16_MAX;
            for(int32_t frame=0;frame<12;++frame) {
                positions[0].X=-.5f+.01f*frame;pose.BoundsMin.X=positions[0].X;
                RequireSkinnedModel(model->TryUpdateSkinnedVertices(&pose),"Valid complete generated pose was rejected.");
                RequireSkinnedModel(model->Mesh==identity && model->get_Submeshes()==parts && (*parts)[0]==first && first->get_IndexCount()==3 && first->get_IndexStart()==0,"Update replaced resident model or submesh/index metadata.");
                RequireSkinnedModel(!model->BatchSource && peer->BatchSource==retainedPeer,"Mutable source retired unrelated immutable CPU geometry.");
                RequireSkinnedModel(model->get_BoundsMin().X.ToSingle()==positions[0].X.ToSingle(),"Successful update did not publish new bounds.");
            }
            model->Dispose();RequireSkinnedModel(!model->TryUpdateSkinnedVertices(&pose),"Disposed wrapper accepted an update.");scene.ReleaseModel(model);
            scene.ReleaseModel(peer);scene.Dispose();ui.Dispose();
        }
        RequireSkinnedModel(context.GetValidationErrorCount()==0,"Generated wrapper update/release produced validation errors.");
        std::cout<<"PASS generated_skinned_model poses=12 rejected=5 resident_identity=preserved index_submesh=preserved batching_source=retired_once peer_source=preserved validation_errors=0\n";return 0;
    } catch(const std::exception& error) {std::cerr<<"FAIL generated_skinned_model "<<error.what()<<'\n';return 1;}
      catch(const std::exception* error) {std::cerr<<"FAIL generated_skinned_model "<<(error?error->what():"null")<<'\n';delete error;return 1;}
}
