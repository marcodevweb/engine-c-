// Engine C# - Infinite-style Reference Grid & Axis Shader (HLSL SM 5.0)
// Renders a clean 3D editor reference grid on the Y=0 plane with X (red) and Z (blue) axes.

cbuffer FrameConstants : register(b0)
{
    row_major float4x4 gViewProj;
    float3 gCameraPos;
    float gTime;
    float3 gSunDir;
    float gFogDensity;
    float3 gSunColor;
    float gAmbientStrength;
};

struct VSInput
{
    float3 Position : POSITION;
    float4 Color    : COLOR0;
};

struct PSInput
{
    float4 PositionH : SV_POSITION;
    float3 WorldPos  : TEXCOORD0;
    float4 Color     : COLOR0;
};

PSInput VSMain(VSInput input)
{
    PSInput output;
    output.PositionH = mul(float4(input.Position, 1.0f), gViewProj);
    output.WorldPos = input.Position;
    output.Color = input.Color;
    return output;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    float dist = length(input.WorldPos.xz - gCameraPos.xz);
    float fade = saturate(1.0f - dist / 420.0f);
    return float4(input.Color.rgb, input.Color.a * fade * fade);
}
