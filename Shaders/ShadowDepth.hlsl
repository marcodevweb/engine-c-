// Engine C# - Cascaded Shadow Map Depth-Only Shader

cbuffer ShadowFrameCB : register(b0)
{
    row_major float4x4 gLightViewProj;
    float3 gLightDir;
    float  gNormalBias;
};

cbuffer ObjectCB : register(b1)
{
    row_major float4x4 gWorld;
};

struct VSInput
{
    float3 Position   : POSITION;
    float3 Normal     : NORMAL;
    float2 TexCoord   : TEXCOORD0;
    float2 LightmapUv : TEXCOORD1;
};

float4 VSMain(VSInput input) : SV_POSITION
{
    float4 worldPos = mul(float4(input.Position, 1.0f), gWorld);
    float3 worldNormal = normalize(mul(input.Normal, (float3x3)gWorld));
    float NdotL = saturate(dot(worldNormal, -gLightDir));
    float normalOffset = gNormalBias * (1.0f - NdotL * 0.5f);
    worldPos.xyz += worldNormal * normalOffset;
    return mul(worldPos, gLightViewProj);
}
