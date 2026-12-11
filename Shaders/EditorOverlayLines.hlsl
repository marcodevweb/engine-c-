// Engine C# - 3D Editor Gizmos, Fog Volume Bounds & Creation Preview Lines (DirectX 12 SM 5.0)

cbuffer OverlayCB : register(b0)
{
    row_major float4x4 gOverlayViewProj;
};

struct VSInput
{
    float3 Position : POSITION;
    float4 Color    : COLOR0;
};

struct PSInput
{
    float4 PositionH : SV_POSITION;
    float4 Color     : COLOR0;
};

PSInput VSMain(VSInput input)
{
    PSInput o;
    o.PositionH = mul(float4(input.Position, 1.0f), gOverlayViewProj);
    o.Color = input.Color;
    return o;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    return input.Color;
}
