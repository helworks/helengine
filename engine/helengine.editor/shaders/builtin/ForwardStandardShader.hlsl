#if defined(HEL_API_DX9) && HEL_API_DX9
struct TransformBufferSm3Data {
    float4x4 world;
    float4x4 worldViewProj;
    float4x4 normalMatrix;

    float4 cameraPosition;
    float4 materialFlags;

};
uniform TransformBufferSm3Data TransformBuffer : register(c0);
struct ForwardLightBufferSm3Data {
    float4 ambientLightColor;
    float4 lightMetadata;
    float4 light0ColorAndType;
    float4 light0DirectionAndShadow;
    float4 light0PositionAndRange;
    float4 light0SpotAngles;
    float4 light1ColorAndType;
    float4 light1DirectionAndShadow;
    float4 light1PositionAndRange;
    float4 light1SpotAngles;
    float4 light2ColorAndType;
    float4 light2DirectionAndShadow;
    float4 light2PositionAndRange;
    float4 light2SpotAngles;
    float4 light3ColorAndType;
    float4 light3DirectionAndShadow;
    float4 light3PositionAndRange;
    float4 light3SpotAngles;
};
uniform ForwardLightBufferSm3Data ForwardLightBuffer : register(c14);
struct ShadowBufferSm3Data {
    float4 shadowMetadata;
    float4 shadowLight0AtlasRect;
    float4 shadowLight0Metadata;
    float4x4 shadowLight0WorldToShadowClip;
    float4 shadowLight1AtlasRect;
    float4 shadowLight1Metadata;
    float4x4 shadowLight1WorldToShadowClip;
    float4 shadowLight2AtlasRect;
    float4 shadowLight2Metadata;
    float4x4 shadowLight2WorldToShadowClip;
    float4 shadowLight3AtlasRect;
    float4 shadowLight3Metadata;
    float4x4 shadowLight3WorldToShadowClip;
};
uniform ShadowBufferSm3Data ShadowBuffer : register(c32);
struct BaseColorBufferSm3Data {
    float4 baseColor;
};
uniform BaseColorBufferSm3Data BaseColorBuffer : register(c57);
struct RoughnessBufferSm3Data {
    float4 roughnessValue;
};
uniform RoughnessBufferSm3Data RoughnessBuffer : register(c58);
struct MetallicBufferSm3Data {
    float4 metallicValue;
};
uniform MetallicBufferSm3Data MetallicBuffer : register(c59);
struct SpecularBufferSm3Data {
    float4 specularValue;
};
uniform SpecularBufferSm3Data SpecularBuffer : register(c60);
struct EmissiveColorBufferSm3Data {
    float4 emissiveColorValue;
};
uniform EmissiveColorBufferSm3Data EmissiveColorBuffer : register(c61);
sampler2D shadowAtlasTexture : register(s1);
samplerCUBE pointShadowTexture0 : register(s2);
samplerCUBE pointShadowTexture1 : register(s3);
samplerCUBE pointShadowTexture2 : register(s4);
samplerCUBE pointShadowTexture3 : register(s5);
sampler2D DiffuseTexture : register(s0);
sampler2D EmissiveTexture : register(s7);
sampler2D RoughnessTexture : register(s6);
#define HEL_STANDARD_world TransformBuffer.world
#define HEL_STANDARD_worldViewProj TransformBuffer.worldViewProj
#define HEL_STANDARD_normalMatrix TransformBuffer.normalMatrix
#define HEL_STANDARD_cameraPosition TransformBuffer.cameraPosition
#define HEL_STANDARD_materialFlags TransformBuffer.materialFlags
#define HEL_STANDARD_ambientLightColor ForwardLightBuffer.ambientLightColor
#define HEL_STANDARD_lightMetadata ForwardLightBuffer.lightMetadata
#define HEL_STANDARD_light0ColorAndType ForwardLightBuffer.light0ColorAndType
#define HEL_STANDARD_light0DirectionAndShadow ForwardLightBuffer.light0DirectionAndShadow
#define HEL_STANDARD_light0PositionAndRange ForwardLightBuffer.light0PositionAndRange
#define HEL_STANDARD_light0SpotAngles ForwardLightBuffer.light0SpotAngles
#define HEL_STANDARD_light1ColorAndType ForwardLightBuffer.light1ColorAndType
#define HEL_STANDARD_light1DirectionAndShadow ForwardLightBuffer.light1DirectionAndShadow
#define HEL_STANDARD_light1PositionAndRange ForwardLightBuffer.light1PositionAndRange
#define HEL_STANDARD_light1SpotAngles ForwardLightBuffer.light1SpotAngles
#define HEL_STANDARD_light2ColorAndType ForwardLightBuffer.light2ColorAndType
#define HEL_STANDARD_light2DirectionAndShadow ForwardLightBuffer.light2DirectionAndShadow
#define HEL_STANDARD_light2PositionAndRange ForwardLightBuffer.light2PositionAndRange
#define HEL_STANDARD_light2SpotAngles ForwardLightBuffer.light2SpotAngles
#define HEL_STANDARD_light3ColorAndType ForwardLightBuffer.light3ColorAndType
#define HEL_STANDARD_light3DirectionAndShadow ForwardLightBuffer.light3DirectionAndShadow
#define HEL_STANDARD_light3PositionAndRange ForwardLightBuffer.light3PositionAndRange
#define HEL_STANDARD_light3SpotAngles ForwardLightBuffer.light3SpotAngles
#define HEL_STANDARD_shadowMetadata ShadowBuffer.shadowMetadata
#define HEL_STANDARD_shadowLight0AtlasRect ShadowBuffer.shadowLight0AtlasRect
#define HEL_STANDARD_shadowLight0Metadata ShadowBuffer.shadowLight0Metadata
#define HEL_STANDARD_shadowLight0WorldToShadowClip ShadowBuffer.shadowLight0WorldToShadowClip
#define HEL_STANDARD_shadowLight1AtlasRect ShadowBuffer.shadowLight1AtlasRect
#define HEL_STANDARD_shadowLight1Metadata ShadowBuffer.shadowLight1Metadata
#define HEL_STANDARD_shadowLight1WorldToShadowClip ShadowBuffer.shadowLight1WorldToShadowClip
#define HEL_STANDARD_shadowLight2AtlasRect ShadowBuffer.shadowLight2AtlasRect
#define HEL_STANDARD_shadowLight2Metadata ShadowBuffer.shadowLight2Metadata
#define HEL_STANDARD_shadowLight2WorldToShadowClip ShadowBuffer.shadowLight2WorldToShadowClip
#define HEL_STANDARD_shadowLight3AtlasRect ShadowBuffer.shadowLight3AtlasRect
#define HEL_STANDARD_shadowLight3Metadata ShadowBuffer.shadowLight3Metadata
#define HEL_STANDARD_shadowLight3WorldToShadowClip ShadowBuffer.shadowLight3WorldToShadowClip
#define HEL_STANDARD_baseColor BaseColorBuffer.baseColor
#define HEL_STANDARD_roughnessValue RoughnessBuffer.roughnessValue
#define HEL_STANDARD_metallicValue MetallicBuffer.metallicValue
#define HEL_STANDARD_specularValue SpecularBuffer.specularValue
#define HEL_STANDARD_emissiveColorValue EmissiveColorBuffer.emissiveColorValue
#define HEL_STANDARD_CLIP_POSITION POSITION
#define HEL_STANDARD_FRAGMENT_COLOR COLOR0
#define HEL_STANDARD_SAMPLE(texture, sampler, uv) tex2D(texture, uv)
#define HEL_STANDARD_SAMPLE_LEVEL(texture, sampler, uv, lod) tex2Dlod(texture, float4(uv, 0, lod))
#define HEL_STANDARD_CUBE_LEVEL(texture, sampler, direction, lod) texCUBElod(texture, float4(direction, lod))
#else
cbuffer TransformBuffer : register(b0)
{
    float4x4 world;
    float4x4 worldViewProj;
    float4x4 normalMatrix;
#if !defined(HELENGINE_VULKAN_SEPARATED_SCENE)
    float4 cameraPosition;
    float4 materialFlags;
#endif
};

#if defined(HELENGINE_VULKAN_SEPARATED_SCENE)
cbuffer SceneFrameBuffer : register(b8)
{
    float4 cameraPosition;
};

cbuffer SceneMaterialFlagsBuffer : register(b9)
{
    float4 materialFlags;
};
#endif

cbuffer ForwardLightBuffer : register(b1)
{
    float4 ambientLightColor;
    float4 lightMetadata;
    float4 light0ColorAndType;
    float4 light0DirectionAndShadow;
    float4 light0PositionAndRange;
    float4 light0SpotAngles;
    float4 light1ColorAndType;
    float4 light1DirectionAndShadow;
    float4 light1PositionAndRange;
    float4 light1SpotAngles;
    float4 light2ColorAndType;
    float4 light2DirectionAndShadow;
    float4 light2PositionAndRange;
    float4 light2SpotAngles;
    float4 light3ColorAndType;
    float4 light3DirectionAndShadow;
    float4 light3PositionAndRange;
    float4 light3SpotAngles;
};

cbuffer ShadowBuffer : register(b2)
{
    float4 shadowMetadata;
    float4 shadowLight0AtlasRect;
    float4 shadowLight0Metadata;
    float4x4 shadowLight0WorldToShadowClip;
    float4 shadowLight1AtlasRect;
    float4 shadowLight1Metadata;
    float4x4 shadowLight1WorldToShadowClip;
    float4 shadowLight2AtlasRect;
    float4 shadowLight2Metadata;
    float4x4 shadowLight2WorldToShadowClip;
    float4 shadowLight3AtlasRect;
    float4 shadowLight3Metadata;
    float4x4 shadowLight3WorldToShadowClip;
};

cbuffer BaseColorBuffer : register(b3)
{
    float4 baseColor;
};

cbuffer RoughnessBuffer : register(b4)
{
    float4 roughnessValue;
};

cbuffer MetallicBuffer : register(b5)
{
    float4 metallicValue;
};

cbuffer SpecularBuffer : register(b6)
{
    float4 specularValue;
};

cbuffer EmissiveColorBuffer : register(b7)
{
    float4 emissiveColorValue;
};

#if defined(HEL_API_WEBGPU) || defined(HEL_API_PS3)
Texture2D<float> shadowAtlasTexture : register(t1);
SamplerComparisonState shadowAtlasSampler : register(s1);
#else
Texture2D shadowAtlasTexture : register(t1);
SamplerState shadowAtlasSampler : register(s1);
#endif
#if !defined(HELENGINE_WIIU_DIRECTIONAL_SHADOWS_ONLY)
#if defined(HEL_API_WEBGPU)
TextureCube<float> pointShadowTexture0 : register(t2);
TextureCube<float> pointShadowTexture1 : register(t3);
TextureCube<float> pointShadowTexture2 : register(t4);
TextureCube<float> pointShadowTexture3 : register(t5);
SamplerComparisonState pointShadowSampler : register(s2);
#else
TextureCube pointShadowTexture0 : register(t2);
TextureCube pointShadowTexture1 : register(t3);
TextureCube pointShadowTexture2 : register(t4);
TextureCube pointShadowTexture3 : register(t5);
SamplerState pointShadowSampler : register(s2);
#endif
#endif
Texture2D DiffuseTexture : register(t0);
SamplerState DiffuseTextureSampler : register(s0);
Texture2D EmissiveTexture : register(t7);
SamplerState EmissiveTextureSampler : register(s7);
Texture2D RoughnessTexture : register(t6);
SamplerState RoughnessTextureSampler : register(s6);


#define HEL_STANDARD_CLIP_POSITION SV_POSITION
#define HEL_STANDARD_FRAGMENT_COLOR SV_Target
#define HEL_STANDARD_SAMPLE(texture, sampler, uv) texture.Sample(sampler, uv)
#define HEL_STANDARD_SAMPLE_LEVEL(texture, sampler, uv, lod) texture.SampleLevel(sampler, uv, lod)
#define HEL_STANDARD_CUBE_LEVEL(texture, sampler, direction, lod) texture.SampleLevel(sampler, direction, lod)
#define HEL_STANDARD_world world
#define HEL_STANDARD_worldViewProj worldViewProj
#define HEL_STANDARD_normalMatrix normalMatrix
#define HEL_STANDARD_cameraPosition cameraPosition
#define HEL_STANDARD_materialFlags materialFlags
#define HEL_STANDARD_ambientLightColor ambientLightColor
#define HEL_STANDARD_lightMetadata lightMetadata
#define HEL_STANDARD_light0ColorAndType light0ColorAndType
#define HEL_STANDARD_light0DirectionAndShadow light0DirectionAndShadow
#define HEL_STANDARD_light0PositionAndRange light0PositionAndRange
#define HEL_STANDARD_light0SpotAngles light0SpotAngles
#define HEL_STANDARD_light1ColorAndType light1ColorAndType
#define HEL_STANDARD_light1DirectionAndShadow light1DirectionAndShadow
#define HEL_STANDARD_light1PositionAndRange light1PositionAndRange
#define HEL_STANDARD_light1SpotAngles light1SpotAngles
#define HEL_STANDARD_light2ColorAndType light2ColorAndType
#define HEL_STANDARD_light2DirectionAndShadow light2DirectionAndShadow
#define HEL_STANDARD_light2PositionAndRange light2PositionAndRange
#define HEL_STANDARD_light2SpotAngles light2SpotAngles
#define HEL_STANDARD_light3ColorAndType light3ColorAndType
#define HEL_STANDARD_light3DirectionAndShadow light3DirectionAndShadow
#define HEL_STANDARD_light3PositionAndRange light3PositionAndRange
#define HEL_STANDARD_light3SpotAngles light3SpotAngles
#define HEL_STANDARD_shadowMetadata shadowMetadata
#define HEL_STANDARD_shadowLight0AtlasRect shadowLight0AtlasRect
#define HEL_STANDARD_shadowLight0Metadata shadowLight0Metadata
#define HEL_STANDARD_shadowLight0WorldToShadowClip shadowLight0WorldToShadowClip
#define HEL_STANDARD_shadowLight1AtlasRect shadowLight1AtlasRect
#define HEL_STANDARD_shadowLight1Metadata shadowLight1Metadata
#define HEL_STANDARD_shadowLight1WorldToShadowClip shadowLight1WorldToShadowClip
#define HEL_STANDARD_shadowLight2AtlasRect shadowLight2AtlasRect
#define HEL_STANDARD_shadowLight2Metadata shadowLight2Metadata
#define HEL_STANDARD_shadowLight2WorldToShadowClip shadowLight2WorldToShadowClip
#define HEL_STANDARD_shadowLight3AtlasRect shadowLight3AtlasRect
#define HEL_STANDARD_shadowLight3Metadata shadowLight3Metadata
#define HEL_STANDARD_shadowLight3WorldToShadowClip shadowLight3WorldToShadowClip
#define HEL_STANDARD_baseColor baseColor
#define HEL_STANDARD_roughnessValue roughnessValue
#define HEL_STANDARD_metallicValue metallicValue
#define HEL_STANDARD_specularValue specularValue
#define HEL_STANDARD_emissiveColorValue emissiveColorValue
#endif

struct VS_IN
{
    float3 pos : POSITION;
    float3 normal : NORMAL;
    float2 texCoord : TEXCOORD0;
};

struct PS_IN
{
    float4 pos : HEL_STANDARD_CLIP_POSITION;
    float3 worldPos : TEXCOORD0;
#if defined(HEL_API_DX9) && HEL_API_DX9
    float2 shadowClipDepth : TEXCOORD3;
#endif
    float3 normal : TEXCOORD1;
    float2 texCoord : TEXCOORD2;
};

PS_IN VS(VS_IN input)
{
    PS_IN output;
    float4 worldPosition = mul(float4(input.pos, 1.0f), HEL_STANDARD_world);
    output.pos = mul(float4(input.pos, 1.0f), HEL_STANDARD_worldViewProj);
    output.worldPos = worldPosition.xyz;
#if defined(HEL_API_DX9) && HEL_API_DX9
    output.shadowClipDepth = output.pos.zw;
#endif
    output.normal = mul(float4(input.normal, 0.0f), HEL_STANDARD_normalMatrix).xyz;
    output.texCoord = input.texCoord;
    return output;
}

#if !defined(HELENGINE_WIIU_DIRECTIONAL_SHADOWS_ONLY)
#if defined(HEL_API_WEBGPU)
float SamplePointShadowVisibility(int textureIndex, float3 sampleDirection, float referenceDepth)
{
    if (textureIndex == 0)
    {
        return pointShadowTexture0.SampleCmpLevelZero(pointShadowSampler, sampleDirection, referenceDepth);
    }
    if (textureIndex == 1)
    {
        return pointShadowTexture1.SampleCmpLevelZero(pointShadowSampler, sampleDirection, referenceDepth);
    }
    if (textureIndex == 2)
    {
        return pointShadowTexture2.SampleCmpLevelZero(pointShadowSampler, sampleDirection, referenceDepth);
    }
    return pointShadowTexture3.SampleCmpLevelZero(pointShadowSampler, sampleDirection, referenceDepth);
}
#else
float SamplePointShadowTexture(int textureIndex, float3 sampleDirection)
{
    if (textureIndex == 0)
    {
        return HEL_STANDARD_CUBE_LEVEL(pointShadowTexture0, pointShadowSampler, sampleDirection, 0.0f).r;
    }

    if (textureIndex == 1)
    {
        return HEL_STANDARD_CUBE_LEVEL(pointShadowTexture1, pointShadowSampler, sampleDirection, 0.0f).r;
    }

    if (textureIndex == 2)
    {
        return HEL_STANDARD_CUBE_LEVEL(pointShadowTexture2, pointShadowSampler, sampleDirection, 0.0f).r;
    }

    return HEL_STANDARD_CUBE_LEVEL(pointShadowTexture3, pointShadowSampler, sampleDirection, 0.0f).r;
}
#endif
#endif

float DistributionGgx(float3 normal, float3 halfVector, float roughness)
{
    float alpha = max(roughness * roughness, 0.001f);
    float alphaSquared = alpha * alpha;
    float normalDotHalf = saturate(dot(normal, halfVector));
    float normalDotHalfSquared = normalDotHalf * normalDotHalf;
    float denominator = (normalDotHalfSquared * (alphaSquared - 1.0f)) + 1.0f;
    return alphaSquared / max(3.14159265f * denominator * denominator, 0.0001f);
}

float GeometrySchlickGgx(float normalDotDirection, float roughness)
{
    float visibility = roughness + 1.0f;
    float k = (visibility * visibility) * 0.125f;
    return normalDotDirection / max((normalDotDirection * (1.0f - k)) + k, 0.0001f);
}

float GeometrySmith(float3 normal, float3 viewDirection, float3 lightDirection, float roughness)
{
    float normalDotView = saturate(dot(normal, viewDirection));
    float normalDotLight = saturate(dot(normal, lightDirection));
    return GeometrySchlickGgx(normalDotView, roughness) * GeometrySchlickGgx(normalDotLight, roughness);
}

float3 FresnelSchlick(float cosineTheta, float3 reflectanceAtNormalIncidence)
{
    return reflectanceAtNormalIncidence + (1.0f - reflectanceAtNormalIncidence) * pow(1.0f - cosineTheta, 5.0f);
}

float3 EvaluateForwardLight(
    float4 colorAndType,
    float4 directionAndShadow,
    float4 positionAndRange,
    float4 spotAngles,
    float4 shadowAtlasRect,
    float4 shadowSlotMetadata,
    float4x4 worldToShadowClip,
    float3 surfaceColor,
    float3 worldPos,
    float3 normal,
    float3 viewDirection,
    float roughness,
    float metallic,
    float specular)
{
    int lightType = (int)(colorAndType.w + 0.5f);
    float3 radiance = colorAndType.xyz;
    float3 lightDirection = float3(0.0f, 0.0f, 0.0f);
    float attenuation = 1.0f;

    if (lightType == 0)
    {
        lightDirection = normalize(-directionAndShadow.xyz);
    }
    else
    {
        float3 toLight = positionAndRange.xyz - worldPos;
        float distanceToLight = length(toLight);
        if (distanceToLight <= 0.0001f || positionAndRange.w <= 0.0f)
        {
            return float3(0.0f, 0.0f, 0.0f);
        }

        lightDirection = toLight / distanceToLight;
        float normalizedDistance = saturate(distanceToLight / positionAndRange.w);
        float rangeAttenuation = 1.0f - (normalizedDistance * normalizedDistance);
        attenuation = rangeAttenuation * rangeAttenuation;

        if (lightType == 2)
        {
            float3 lightForward = normalize(directionAndShadow.xyz);
            float3 lightToSurface = normalize(worldPos - positionAndRange.xyz);
            float cone = dot(lightForward, lightToSurface);
            float coneRange = max(spotAngles.x - spotAngles.y, 0.0001f);
            float spotAttenuation = saturate((cone - spotAngles.y) / coneRange);
            attenuation *= spotAttenuation * spotAttenuation;
        }
    }

    if (attenuation <= 0.0f)
    {
        return float3(0.0f, 0.0f, 0.0f);
    }

    if (HEL_STANDARD_materialFlags.x > 0.5f)
    {
        if (shadowSlotMetadata.x > 0.5f && shadowSlotMetadata.z < 1.5f && HEL_STANDARD_shadowMetadata.x > 0.5f)
        {
            float4 shadowClip = mul(float4(worldPos, 1.0f), worldToShadowClip);
            if (abs(shadowClip.w) > 0.0001f)
            {
                float3 shadowNdc = shadowClip.xyz / shadowClip.w;
                float2 shadowUv = float2((shadowNdc.x * 0.5f) + 0.5f, (-shadowNdc.y * 0.5f) + 0.5f);
                if (shadowUv.x >= 0.0f && shadowUv.x <= 1.0f && shadowUv.y >= 0.0f && shadowUv.y <= 1.0f && shadowNdc.z >= 0.0f && shadowNdc.z <= 1.0f)
                {
                    float2 atlasUv = shadowAtlasRect.xy + (shadowUv * shadowAtlasRect.zw);
                    float shadowBias = 0.0015f;
#if defined(HEL_API_WEBGPU) || defined(HEL_API_PS3)
                    float shadowVisibility = shadowAtlasTexture.SampleCmpLevelZero(shadowAtlasSampler, atlasUv, shadowNdc.z - shadowBias);
#else
                    float sampledDepth = HEL_STANDARD_SAMPLE_LEVEL(shadowAtlasTexture, shadowAtlasSampler, atlasUv, 0.0f).r;
                    float shadowVisibility = (shadowNdc.z - shadowBias) <= sampledDepth ? 1.0f : 0.0f;
#endif
                    attenuation *= lerp(1.0f, shadowVisibility, shadowSlotMetadata.y);
                }
            }
        }
#if !defined(HELENGINE_WIIU_DIRECTIONAL_SHADOWS_ONLY)
        else if (shadowSlotMetadata.x > 0.5f && shadowSlotMetadata.z > 1.5f && lightType == 1)
        {
            float3 lightToSurface = worldPos - positionAndRange.xyz;
            float distanceToSurface = length(lightToSurface);
            if (distanceToSurface > 0.0001f && positionAndRange.w > 0.0f)
            {
                int pointShadowTextureIndex = (int)(shadowSlotMetadata.w + 0.5f);
                float3 sampleDirection = lightToSurface / distanceToSurface;
                float currentDepth = saturate(distanceToSurface / positionAndRange.w);
                float shadowBias = 0.01f;
#if defined(HEL_API_WEBGPU)
                float shadowVisibility = SamplePointShadowVisibility(pointShadowTextureIndex, sampleDirection, currentDepth - shadowBias);
#else
                float sampledDepth = SamplePointShadowTexture(pointShadowTextureIndex, sampleDirection);
                float shadowVisibility = (currentDepth - shadowBias) <= sampledDepth ? 1.0f : 0.0f;
#endif
                attenuation *= lerp(1.0f, shadowVisibility, shadowSlotMetadata.y);
            }
        }
#endif
    }

    float diffuse = saturate(dot(normal, lightDirection));
    if (diffuse <= 0.0f)
    {
        return float3(0.0f, 0.0f, 0.0f);
    }

    float3 halfVector = normalize(lightDirection + viewDirection);
    float resolvedRoughness = max(roughness, 0.045f);
    float dielectricF0 = saturate(specular) * 0.08f;
    float3 dielectricReflectance = float3(dielectricF0, dielectricF0, dielectricF0);
    float3 reflectanceAtNormalIncidence = lerp(dielectricReflectance, surfaceColor, metallic);
    float3 fresnel = FresnelSchlick(saturate(dot(halfVector, viewDirection)), reflectanceAtNormalIncidence);
    float distribution = DistributionGgx(normal, halfVector, resolvedRoughness);
    float geometry = GeometrySmith(normal, viewDirection, lightDirection, resolvedRoughness);
    float normalDotView = saturate(dot(normal, viewDirection));
    float specularDenominator = max(4.0f * normalDotView * diffuse, 0.0001f);
    float3 specularColor = (distribution * geometry * fresnel / specularDenominator) * radiance * diffuse * attenuation;
    float3 diffuseWeight = (1.0f - fresnel) * (1.0f - metallic);
    float3 diffuseColor = (surfaceColor / 3.14159265f) * diffuseWeight * radiance * diffuse * attenuation;

    return diffuseColor + specularColor;
}

#if defined(HELENGINE_WIIU_DIRECTIONAL_SHADOWS_ONLY)
float3 EvaluateWiiUDirectionalLight(
    float4 colorAndType,
    float4 directionAndShadow,
    float4 shadowAtlasRect,
    float4 shadowSlotMetadata,
    float4x4 worldToShadowClip,
    float3 surfaceColor,
    float3 worldPos,
    float3 normal,
    float3 viewDirection,
    float roughness,
    float metallic,
    float specular)
{
    float3 radiance = colorAndType.xyz;
    float3 lightDirection = normalize(-directionAndShadow.xyz);
    float attenuation = 1.0f;

    if (HEL_STANDARD_materialFlags.x > 0.5f && shadowSlotMetadata.x > 0.5f && shadowSlotMetadata.z < 1.5f && HEL_STANDARD_shadowMetadata.x > 0.5f)
    {
        float4 shadowClip = mul(float4(worldPos, 1.0f), worldToShadowClip);
        if (abs(shadowClip.w) > 0.0001f)
        {
            float3 shadowNdc = shadowClip.xyz / shadowClip.w;
            float2 shadowUv = float2((shadowNdc.x * 0.5f) + 0.5f, (-shadowNdc.y * 0.5f) + 0.5f);
            if (shadowUv.x >= 0.0f && shadowUv.x <= 1.0f && shadowUv.y >= 0.0f && shadowUv.y <= 1.0f && shadowNdc.z >= 0.0f && shadowNdc.z <= 1.0f)
            {
                float2 atlasUv = shadowAtlasRect.xy + (shadowUv * shadowAtlasRect.zw);
                float sampledDepth = HEL_STANDARD_SAMPLE_LEVEL(shadowAtlasTexture, shadowAtlasSampler, atlasUv, 0.0f).r;
                float shadowBias = 0.0015f;
                float wiiuShadowReceiverDepth = (shadowNdc.z * 0.5f) + 0.5f;
                float shadowVisibility = (wiiuShadowReceiverDepth - shadowBias) <= sampledDepth ? 1.0f : 0.0f;
                attenuation *= lerp(1.0f, shadowVisibility, shadowSlotMetadata.y);
            }
        }
    }

    float diffuse = saturate(dot(normal, lightDirection));
    float3 halfVector = normalize(lightDirection + viewDirection);
    float resolvedRoughness = max(roughness, 0.045f);
    float dielectricF0 = saturate(specular) * 0.08f;
    float3 dielectricReflectance = float3(dielectricF0, dielectricF0, dielectricF0);
    float3 reflectanceAtNormalIncidence = lerp(dielectricReflectance, surfaceColor, metallic);
    float3 fresnel = FresnelSchlick(saturate(dot(halfVector, viewDirection)), reflectanceAtNormalIncidence);
    float distribution = DistributionGgx(normal, halfVector, resolvedRoughness);
    float geometry = GeometrySmith(normal, viewDirection, lightDirection, resolvedRoughness);
    float normalDotView = saturate(dot(normal, viewDirection));
    float specularDenominator = max(4.0f * normalDotView * diffuse, 0.0001f);
    float3 specularColor = (distribution * geometry * fresnel / specularDenominator) * radiance * diffuse * attenuation;
    float3 diffuseWeight = (1.0f - fresnel) * (1.0f - metallic);
    float3 diffuseColor = (surfaceColor / 3.14159265f) * diffuseWeight * radiance * diffuse * attenuation;

    return diffuseColor + specularColor;
}
#endif

float4 PS(PS_IN input) : HEL_STANDARD_FRAGMENT_COLOR
{
    float4 sampledDiffuseTexture = HEL_STANDARD_SAMPLE(DiffuseTexture, DiffuseTextureSampler, input.texCoord);
    float4 sampledBaseColor = sampledDiffuseTexture * HEL_STANDARD_baseColor;
    // Unlit surfaces display their own texture/tint at full strength, independent of scene lights.
    // Keep the normal alpha contract; adding emissive to the lit base would brighten UI twice.
    if (HEL_STANDARD_materialFlags.w == 1.0f) { return sampledBaseColor; }
#if defined(HELENGINE_WIIU_DIRECTIONAL_SHADOWS_ONLY) && !defined(HELENGINE_STANDARD_SHADOWED)
    if (HEL_STANDARD_materialFlags.w == -123456.0f)
    {
        float preservedRoughnessSample = HEL_STANDARD_SAMPLE(RoughnessTexture, RoughnessTextureSampler, input.texCoord).r;
        float preservedEmissiveSample = HEL_STANDARD_SAMPLE(EmissiveTexture, EmissiveTextureSampler, input.texCoord).r;
        return float4(
            preservedRoughnessSample + HEL_STANDARD_roughnessValue.x + HEL_STANDARD_metallicValue.x + HEL_STANDARD_light0ColorAndType.x,
            preservedEmissiveSample + HEL_STANDARD_specularValue.x + HEL_STANDARD_emissiveColorValue.x,
            HEL_STANDARD_shadowMetadata.x,
            1.0f);
    }
#endif
    float roughness = saturate(HEL_STANDARD_SAMPLE(RoughnessTexture, RoughnessTextureSampler, input.texCoord).r * HEL_STANDARD_roughnessValue.x);
    float metallic = saturate(HEL_STANDARD_metallicValue.x);
    float specular = saturate(HEL_STANDARD_specularValue.x);
    float3 surfaceColor = sampledBaseColor.rgb;
    float3 emissiveTextureSample = HEL_STANDARD_SAMPLE(EmissiveTexture, EmissiveTextureSampler, input.texCoord).rgb;
    float hasEmissiveTexture = HEL_STANDARD_materialFlags.y;
    float emissiveStrength = HEL_STANDARD_emissiveColorValue.a;
    float3 emissiveColor = hasEmissiveTexture > 0.5f
        ? emissiveTextureSample * (emissiveStrength > 0.0001f ? HEL_STANDARD_emissiveColorValue.rgb * emissiveStrength : float3(1.0f, 1.0f, 1.0f))
        : HEL_STANDARD_emissiveColorValue.rgb * emissiveStrength;
    float3 normal = normalize(input.normal);
    float3 viewDirection = normalize(HEL_STANDARD_cameraPosition.xyz - input.worldPos);
    float3 color = surfaceColor * HEL_STANDARD_ambientLightColor.rgb;
    int activeLightCount = (int)(HEL_STANDARD_lightMetadata.x + 0.5f);

#if defined(HELENGINE_WIIU_DIRECTIONAL_SHADOWS_ONLY)
    if (activeLightCount > 0)
    {
        color += EvaluateWiiUDirectionalLight(HEL_STANDARD_light0ColorAndType, HEL_STANDARD_light0DirectionAndShadow, HEL_STANDARD_shadowLight0AtlasRect, HEL_STANDARD_shadowLight0Metadata, HEL_STANDARD_shadowLight0WorldToShadowClip, surfaceColor, input.worldPos, normal, viewDirection, roughness, metallic, specular);
    }
#else
    if (activeLightCount > 0)
    {
        color += EvaluateForwardLight(HEL_STANDARD_light0ColorAndType, HEL_STANDARD_light0DirectionAndShadow, HEL_STANDARD_light0PositionAndRange, HEL_STANDARD_light0SpotAngles, HEL_STANDARD_shadowLight0AtlasRect, HEL_STANDARD_shadowLight0Metadata, HEL_STANDARD_shadowLight0WorldToShadowClip, surfaceColor, input.worldPos, normal, viewDirection, roughness, metallic, specular);
    }

    if (activeLightCount > 1)
    {
        color += EvaluateForwardLight(HEL_STANDARD_light1ColorAndType, HEL_STANDARD_light1DirectionAndShadow, HEL_STANDARD_light1PositionAndRange, HEL_STANDARD_light1SpotAngles, HEL_STANDARD_shadowLight1AtlasRect, HEL_STANDARD_shadowLight1Metadata, HEL_STANDARD_shadowLight1WorldToShadowClip, surfaceColor, input.worldPos, normal, viewDirection, roughness, metallic, specular);
    }

    if (activeLightCount > 2)
    {
        color += EvaluateForwardLight(HEL_STANDARD_light2ColorAndType, HEL_STANDARD_light2DirectionAndShadow, HEL_STANDARD_light2PositionAndRange, HEL_STANDARD_light2SpotAngles, HEL_STANDARD_shadowLight2AtlasRect, HEL_STANDARD_shadowLight2Metadata, HEL_STANDARD_shadowLight2WorldToShadowClip, surfaceColor, input.worldPos, normal, viewDirection, roughness, metallic, specular);
    }

    if (activeLightCount > 3)
    {
        color += EvaluateForwardLight(HEL_STANDARD_light3ColorAndType, HEL_STANDARD_light3DirectionAndShadow, HEL_STANDARD_light3PositionAndRange, HEL_STANDARD_light3SpotAngles, HEL_STANDARD_shadowLight3AtlasRect, HEL_STANDARD_shadowLight3Metadata, HEL_STANDARD_shadowLight3WorldToShadowClip, surfaceColor, input.worldPos, normal, viewDirection, roughness, metallic, specular);
    }
#endif

    color += emissiveColor;
    return float4(saturate(color), sampledBaseColor.a);
}

float4 ShadowDepthPS(PS_IN input) : HEL_STANDARD_FRAGMENT_COLOR
{
    #if defined(HEL_API_DX9) && HEL_API_DX9
    // SM3 cannot read clip POSITION in a pixel shader. Reconstruct the SV_POSITION depth pair from perspective-correct varyings.
    float2 screenDepth = float2(input.shadowClipDepth.x / input.shadowClipDepth.y, 1.0f / input.shadowClipDepth.y);
    float depth = screenDepth.x / max(screenDepth.y, 0.0001f);
#else
    float depth = input.pos.z / max(input.pos.w, 0.0001f);
#endif
    return float4(depth, depth, depth, 1.0f);
}
