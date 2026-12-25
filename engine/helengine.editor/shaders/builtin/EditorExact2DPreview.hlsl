#if defined(HEL_API_DX9) && HEL_API_DX9
struct PreviewTransformData { float4x4 worldViewProj; };
uniform PreviewTransformData TransformBuffer : register(c0);
sampler2D PreviewTexture : register(s0);
#define HEL_PREVIEW_TRANSFORM TransformBuffer.worldViewProj
#define HEL_PREVIEW_POSITION POSITION
#define HEL_PREVIEW_TARGET COLOR0
#define HEL_PREVIEW_SAMPLE(uv) tex2D(PreviewTexture, uv)
#else
cbuffer TransformBuffer : register(b0)
{
    float4x4 worldViewProj;
};

Texture2D PreviewTexture : register(t0);
SamplerState PreviewSampler : register(s0);
#define HEL_PREVIEW_TRANSFORM worldViewProj
#define HEL_PREVIEW_POSITION SV_POSITION
#define HEL_PREVIEW_TARGET SV_Target
#define HEL_PREVIEW_SAMPLE(uv) PreviewTexture.Sample(PreviewSampler, uv)
#endif

struct VS_IN
{
    float3 pos : POSITION;
    float3 normal : NORMAL;
    float2 texCoord : TEXCOORD0;
};

struct PS_IN
{
    float4 pos : HEL_PREVIEW_POSITION;
    float2 texCoord : TEXCOORD0;
};

PS_IN VS(VS_IN input)
{
    PS_IN output;
    output.pos = mul(float4(input.pos, 1.0f), HEL_PREVIEW_TRANSFORM);
    output.texCoord = input.texCoord;
    return output;
}

float4 PS(PS_IN input) : HEL_PREVIEW_TARGET
{
    float4 preview = HEL_PREVIEW_SAMPLE(input.texCoord);
    if (preview.a <= 0.0001f)
    {
        discard;
    }

    return preview;
}
