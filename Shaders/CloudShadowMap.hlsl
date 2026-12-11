// Engine C# - Volumetric Cloud Shadow Map Compute Shader
// Projects cloud transmittance along sun ray onto a camera-centered world area for soft terrain cloud shadows.

#include "CloudCommon.hlsli"

Texture3D<float4> gBaseShapeNoise : register(t0);
Texture2D<float4> gWeatherMap     : register(t1);
SamplerState      gLinearWrap     : register(s0);

RWTexture2D<float> gOutCloudShadowMap : register(u0);

[numthreads(8, 8, 1)]
void CS_CloudShadowMap(uint3 tid : SV_DispatchThreadID)
{
    uint w, h;
    gOutCloudShadowMap.GetDimensions(w, h);
    if (tid.x >= w || tid.y >= h) return;

    if (gCloudEnabled < 0.5f || gCloudCastTerrainShadows == 0)
    {
        gOutCloudShadowMap[tid.xy] = 1.0f;
        return;
    }

    float2 uv = (tid.xy + 0.5f) / float2(w, h);
    // Snap origin to prevent terrain shadow swimming during camera motion
    float2 snapOrigin = floor(gCloudCameraPos.xz / 16.0f) * 16.0f;
    float halfExtent = max(gCloudShadowDist, 200.0f);
    float2 worldXZ = snapOrigin + (uv * 2.0f - 1.0f) * halfExtent;

    float3 sunDir = normalize(float3(gCloudSunDir.x, max(gCloudSunDir.y, 0.12f), gCloudSunDir.z));
    float3 groundPos = float3(worldXZ.x, 0.0f, worldXZ.y);

    // Parametric height along sun ray from BaseAlt to TopAlt
    float invY = 1.0f / max(sunDir.y, 0.12f);
    float t0 = gCloudBaseAlt * invY;
    float t1 = gCloudTopAlt * invY;

    const int steps = 16;
    float dt = (t1 - t0) / steps;
    float opticalDepth = 0.0f;

    [loop]
    for (int i = 0; i < steps; i++)
    {
        float t = t0 + (i + 0.5f) * dt;
        float3 samplePos = groundPos + sunDir * t;
        float hNorm;
        float4 weather;
        float dens = SampleCloudDensityCoarse(samplePos, gBaseShapeNoise, gWeatherMap, gLinearWrap, hNorm, weather);
        opticalDepth += dens * dt;
    }

    // Store raw physical transmittance so terrain applies ShadowIntensity while God Rays retain full beam contrast
    float transmittance = exp(-opticalDepth * max(gCloudExtinction, 0.1f) * 1.48f);
    gOutCloudShadowMap[tid.xy] = saturate(transmittance);
}
