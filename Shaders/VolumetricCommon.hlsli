// Engine C# - Froxel Volumetric Lighting & Physical God Rays Common Functions (SM 5.0)
// Inspired by Frostbite (Hillaire 2015), Red Dead Redemption 2, SmartCore, and Horizon Zero Dawn.

#ifndef VOLUMETRIC_COMMON_HLSLI
#define VOLUMETRIC_COMMON_HLSLI

#include "AtmosphereCommon.hlsli"

cbuffer VolumetricCB : register(b4)
{
    row_major float4x4 gVolViewProj;
    row_major float4x4 gVolInvViewProj;
    row_major float4x4 gVolPrevViewProj;
    row_major float4x4 gVolView;
    row_major float4x4 gVolPrevView;
    row_major float4x4 gVolCascadeViewProj[4];
    float4 gVolCascadeSplits;

    float3 gVolCameraPos;
    float  gVolTime;

    float3 gVolSunDir;            // unit vector pointing toward sun
    float  gVolEnabled;

    float3 gVolSunColor;          // linear sun illuminance (1 unit = 1000 lux)
    int    gVolGodRaysEnabled;

    float3 gVolScatteringAlbedo;
    float  gVolScatteringIntensity;

    float  gVolAbsorption;
    float  gVolExtinction;
    float  gVolAnisotropy;
    float  gVolMultiScatter;

    float  gVolAmbientContrib;
    int    gVolHeightFogEnabled;
    float  gVolFogDensity;
    float  gVolBaseHeight;

    float  gVolHeightFalloff;
    float  gVolMaxFogDist;
    int    gVolCloudShadowsEnabled;
    int    gVolObjectShadowsEnabled;

    float  gVolShadowStrength;
    int    gVolShadowFiltering;
    int    gVolDensityNoiseEnabled;
    float  gVolNoiseScale;

    float  gVolNoiseStrength;
    float  gVolNoiseSpeed;
    float  gVolWindDirRad;
    float  gVolCloudShadowDist;

    float3 gVolFroxelDims;        // width, height, depthSlices
    float  gVolNearZ;

    float  gVolFarZ;              // max volumetric distance
    int    gVolCascadeCount;
    int    gVolTemporalEnabled;
    float  gVolTemporalBlend;

    int    gVolJitterEnabled;
    int    gVolHighQualityUpsample;
    int    gVolDebugView;         // matches DebugViewMode enum
    int    gVolFrameIndex;

    float2 gVolViewportSize;
    float  gVolHistoryValid;      // 0 on camera cut / resize / quality change
    float  gVolSunShadowDist;

    float  gVolNearFieldDist;
    float  gVolFarFieldDist;
    int    gVolFarFieldEnabled;
    float  gVolCloudShadowContrast;

    float  gVolCloudBaseAlt;
    float  gVolCloudTopAlt;
    float  gVolHaloIntensity;
    float  gVolBloomIntensity;

    int    gVolFogVolumeCount;
    float  gVolTerrainBaseY;
    float  gVolSpatialSmoothing;
    int    gVolInterpolationQuality;

    int    gVolIntegrationQuality;
    int    gVolNoise3DRes;
    float2 _padVolFog2;

    float3 gVolDominantFogVel;
    float  gVolDeltaTime;

    float4 gVolTerrainHeightBoundsXZ; // minX, minZ, invWidth, invLength
    int    gVolHasTerrainHeightfield;
    float3 _padVolTerrain;
};

float SliceToLinearDepth(float sliceNorm, float nearZ, float farZ)
{
    float n = max(nearZ, 0.25f);
    float f = max(farZ, n + 10.0f);
    return n * pow(f / n, saturate(sliceNorm));
}

float LinearDepthToSlice(float linearDepth, float nearZ, float farZ)
{
    float n = max(nearZ, 0.25f);
    float f = max(farZ, n + 10.0f);
    float d = clamp(linearDepth, n, f);
    return saturate(log2(d / n) / max(log2(f / n), 1e-4f));
}

float3 ReconstructFroxelWorldPos(float2 uv, float linearViewDepth, float3 camPos, row_major float4x4 invViewProj, out float3 rayDir)
{
    float4 ndc = float4(uv.x * 2.0f - 1.0f, (1.0f - uv.y) * 2.0f - 1.0f, 1.0f, 1.0f);
    float4 worldFar = mul(ndc, invViewProj);
    worldFar.xyz /= max(worldFar.w, 1e-6f);
    rayDir = normalize(worldFar.xyz - camPos);

    // Convert view-space Z depth to ray distance t along view ray:
    // Forward direction in view space is -Z; rayDir dot forward gives cos(angle)
    float4 centerNdc = float4(0.0f, 0.0f, 1.0f, 1.0f);
    float4 centerFar = mul(centerNdc, invViewProj);
    centerFar.xyz /= max(centerFar.w, 1e-6f);
    float3 camForward = normalize(centerFar.xyz - camPos);
    float cosView = max(dot(rayDir, camForward), 0.15f);
    return camPos + rayDir * (linearViewDepth / cosView);
}

float VolHenyeyGreenstein(float cosTheta, float g)
{
    float gClamped = clamp(g, -0.88f, 0.92f);
    float g2 = gClamped * gClamped;
    float denom = max(1.0f + g2 - 2.0f * gClamped * cosTheta, 1e-4f);
    return (1.0f / (4.0f * PI)) * ((1.0f - g2) / pow(denom, 1.5f));
}

float DualPhaseVolumetric(float cosTheta, float g)
{
    // Energy-conserving dual-lobe Henyey-Greenstein without unnormalized solar glow spike
    float fwd = VolHenyeyGreenstein(cosTheta, clamp(g, 0.0f, 0.86f));
    float back = VolHenyeyGreenstein(cosTheta, -0.22f);
    return lerp(back, fwd, 0.84f);
}

float SampleVolumetricCloudShadow(
    float3 worldPos,
    float3 camPos,
    float3 sunDir,
    float shadowDist,
    float cloudBaseAlt,
    float cloudTopAlt,
    float shadowContrast,
    int filtered,
    Texture2D<float> cloudShadowTex,
    SamplerState linearClamp)
{
    // Points completely above the cloud deck are never occluded by cloud shadows
    if (worldPos.y >= cloudTopAlt) return 1.0f;

    // Project 3D world position along -sunDir onto ground plane (y=0) for slanted 3D crepuscular shafts
    float3 sDir = normalize(float3(sunDir.x, max(sunDir.y, 0.12f), sunDir.z));
    float2 groundXZ = worldPos.xz - sDir.xz * (worldPos.y / sDir.y);

    float2 snapOrigin = floor(camPos.xz / 16.0f) * 16.0f;
    float halfExtent = max(shadowDist, 200.0f);
    float2 uv = ((groundXZ - snapOrigin) / (halfExtent * 2.0f)) + 0.5f;

    if (any(uv < 0.005f) || any(uv > 0.995f)) return 1.0f;

    float edge = max(abs(uv.x - 0.5f), abs(uv.y - 0.5f)) * 2.0f;
    float edgeFade = smoothstep(0.84f, 1.0f, edge);

    float val;
    if (filtered != 0)
    {
        uint w, h;
        cloudShadowTex.GetDimensions(w, h);
        float2 texel = 1.15f / float2(max(w, 1), max(h, 1));
        val = (cloudShadowTex.SampleLevel(linearClamp, uv, 0) * 2.0f +
               cloudShadowTex.SampleLevel(linearClamp, uv + float2(texel.x, 0.0f), 0) +
               cloudShadowTex.SampleLevel(linearClamp, uv - float2(texel.x, 0.0f), 0) +
               cloudShadowTex.SampleLevel(linearClamp, uv + float2(0.0f, texel.y), 0) +
               cloudShadowTex.SampleLevel(linearClamp, uv - float2(0.0f, texel.y), 0)) / 6.0f;
    }
    else
    {
        val = cloudShadowTex.SampleLevel(linearClamp, uv, 0);
    }

    // Attenuate occlusion smoothly for points inside the cloud layer between BaseAlt and TopAlt
    float altFrac = saturate((cloudTopAlt - worldPos.y) / max(cloudTopAlt - cloudBaseAlt, 100.0f));
    float contrasted = pow(saturate(val), clamp(shadowContrast, 0.35f, 3.5f));
    float rawVis = lerp(1.0f, contrasted, altFrac);
    return lerp(rawVis, 1.0f, edgeFade);
}

float SampleVolumetricObjectShadow(
    float3 worldPos,
    float viewDepth,
    int cascadeCount,
    float maxSunShadowDist,
    Texture2DArray<float> shadowCascades,
    SamplerComparisonState shadowCmpSampler)
{
    if (viewDepth > maxSunShadowDist) return 1.0f;

    float splits[4] = { gVolCascadeSplits.x, gVolCascadeSplits.y, gVolCascadeSplits.z, gVolCascadeSplits.w };
    int idx = max(cascadeCount - 1, 0);
    for (int i = 0; i < cascadeCount; i++)
    {
        if (viewDepth <= splits[i])
        {
            idx = i;
            break;
        }
    }

    float4 sp = mul(float4(worldPos, 1.0f), gVolCascadeViewProj[idx]);
    float3 proj = sp.xyz / max(sp.w, 1e-6f);
    float2 uv = float2(proj.x * 0.5f + 0.5f, 0.5f - proj.y * 0.5f);
    if (any(uv < 0.002f) || any(uv > 0.998f) || proj.z < 0.0f || proj.z > 1.0f) return 1.0f;

    float refD = proj.z - 0.0012f;
    float s = shadowCascades.SampleCmpLevelZero(shadowCmpSampler, float3(uv, idx), refD);
    float distFade = saturate((maxSunShadowDist - viewDepth) / max(maxSunShadowDist * 0.15f, 8.0f));
    return lerp(1.0f, s, distFade);
}

#endif
