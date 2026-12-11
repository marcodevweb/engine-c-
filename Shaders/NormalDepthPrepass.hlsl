// Engine C# - Normal & Roughness Prepass Shader (for SSAO, GTAO, SSGI)

cbuffer FrameCB : register(b0)
{
    row_major float4x4 gViewProj;
};

cbuffer ObjectCB : register(b1)
{
    row_major float4x4 gWorld;
    float4 gRoughnessPad; // x = roughness
    float4 gNormalMatrixRow0;
    float4 gNormalMatrixRow1;
    float4 gNormalMatrixRow2;
};

struct VSInput
{
    float3 Position   : POSITION;
    float3 Normal     : NORMAL;
    float2 TexCoord   : TEXCOORD0;
    float2 LightmapUv : TEXCOORD1;
    float4 Tangent    : TANGENT;
};

struct PSInput
{
    float4 PositionH   : SV_POSITION;
    float3 WorldNormal : TEXCOORD0;
};

PSInput VSMain(VSInput input)
{
    PSInput output;
    float4 worldPos = mul(float4(input.Position, 1.0f), gWorld);
    output.PositionH = mul(worldPos, gViewProj);
    float3x3 normalMat = float3x3(gNormalMatrixRow0.xyz, gNormalMatrixRow1.xyz, gNormalMatrixRow2.xyz);
    output.WorldNormal = normalize(mul(input.Normal, normalMat));
    return output;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    float3 n = normalize(input.WorldNormal);
    return float4(n * 0.5f + 0.5f, gRoughnessPad.x);
}
