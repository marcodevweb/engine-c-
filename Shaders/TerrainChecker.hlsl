// Engine C# - Procedural World-Space Checkerboard Terrain Shader (HLSL SM 5.0)
// Coordinate system: Right-Handed Y-Up, 1 unit = 1 meter.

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

cbuffer TerrainMaterialConstants : register(b1)
{
    row_major float4x4 gWorld;
    float3 gPrimaryColor;
    float gTileSizeMeters;
    float3 gSecondaryColor;
    float gLineIntensity;
};

struct VSInput
{
    float3 Position : POSITION;
    float3 Normal   : NORMAL;
    float2 TexCoord : TEXCOORD0;
};

struct PSInput
{
    float4 PositionH : SV_POSITION;
    float3 WorldPos  : TEXCOORD0;
    float3 WorldNormal : TEXCOORD1;
    float2 TexCoord  : TEXCOORD2;
};

PSInput VSMain(VSInput input)
{
    PSInput output;
    float4 worldPos = mul(float4(input.Position, 1.0f), gWorld);
    output.PositionH = mul(worldPos, gViewProj);
    output.WorldPos = worldPos.xyz;
    output.WorldNormal = normalize(mul(input.Normal, (float3x3)gWorld));
    output.TexCoord = input.TexCoord;
    return output;
}

float FilteredChecker(float2 p, float2 dpdx, float2 dpdy)
{
    float2 w = max(abs(dpdx), abs(dpdy)) + 0.0001f;
    float2 i = 2.0f * (abs(frac((p - 0.5f * w) * 0.5f) - 0.5f) - abs(frac((p + 0.5f * w) * 0.5f) - 0.5f)) / w;
    return 0.5f - 0.5f * i.x * i.y;
}

float GridLine(float2 coord, float2 dpdx, float2 dpdy, float thickness)
{
    float2 fw = max(abs(dpdx), abs(dpdy));
    float2 p = abs(frac(coord - 0.5f) - 0.5f) / max(fw, 0.0001f);
    float lineVal = min(p.x, p.y);
    return 1.0f - min(lineVal / max(thickness, 0.5f), 1.0f);
}

float4 PSMain(PSInput input) : SV_TARGET
{
    float tileSize = max(gTileSizeMeters, 0.25f);
    float2 worldXZ = input.WorldPos.xz / tileSize;
    float2 dpdx = ddx(worldXZ);
    float2 dpdy = ddy(worldXZ);

    // Anti-aliased procedural checkerboard in world space
    float checker = FilteredChecker(worldXZ, dpdx, dpdy);
    float3 baseAlbedo = lerp(gSecondaryColor, gPrimaryColor, checker);

    // Subtle 1-tile minor grid lines and 4-tile major grid lines
    float minorLine = GridLine(worldXZ, dpdx, dpdy, 1.0f);
    float2 majorXZ = worldXZ * 0.25f;
    float majorLine = GridLine(majorXZ, ddx(majorXZ), ddy(majorXZ), 1.35f);

    // Fade grid lines gracefully at steep grazing angles / far distance
    float dist = length(gCameraPos - input.WorldPos);
    float lineFade = saturate(1.0f - dist / 1800.0f);

    float3 lineColor = lerp(baseAlbedo, float3(0.14f, 0.16f, 0.20f), 0.75f);
    baseAlbedo = lerp(baseAlbedo, lineColor, saturate(minorLine * gLineIntensity * 0.55f * lineFade));
    baseAlbedo = lerp(baseAlbedo, float3(0.09f, 0.11f, 0.14f), saturate(majorLine * gLineIntensity * 0.85f * lineFade));

    // Directional sun + hemisphere ambient lighting for crisp 3D depth perception
    float3 N = normalize(input.WorldNormal);
    float3 L = normalize(-gSunDir);
    float NdotL = saturate(dot(N, L));

    float hemi = 0.5f + 0.5f * N.y;
    float3 skyAmbient = float3(0.24f, 0.29f, 0.37f);
    float3 groundAmbient = float3(0.10f, 0.11f, 0.13f);
    float3 ambient = lerp(groundAmbient, skyAmbient, hemi) * gAmbientStrength;

    float3 lit = baseAlbedo * (ambient + gSunColor * (NdotL * 0.85f));

    // Subtle atmospheric distance fog matching viewport horizon
    float fogFactor = 1.0f - exp(-dist * gFogDensity);
    float3 fogColor = float3(0.11f, 0.125f, 0.155f);
    float3 finalColor = lerp(lit, fogColor, saturate(fogFactor));

    return float4(finalColor, 1.0f);
}
