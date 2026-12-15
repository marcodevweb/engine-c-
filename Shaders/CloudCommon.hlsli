// Engine C# - Volumetric Cloud Common Math, Density Modeling & Physically Based Lighting
// Inspired by Horizon Zero Dawn (Nubis / Schneider & Vos), Hillaire (2020), and SmartCore principles.

#ifndef CLOUD_COMMON_HLSLI
#define CLOUD_COMMON_HLSLI

#include "AtmosphereCommon.hlsli"

cbuffer CloudCB : register(b3)
{
    row_major float4x4 gCloudViewProj;
    row_major float4x4 gCloudInvViewProj;
    row_major float4x4 gCloudPrevViewProj;

    float3 gCloudCameraPos;
    float  gCloudTime;

    float3 gCloudSunDir;          // unit vector pointing toward sun
    float  gCloudEnabled;

    float3 gCloudSunColor;        // linear sun illuminance (1 unit = 1000 lux)
    float  gCloudSeed;

    float2 gCloudViewportSize;    // full viewport resolution
    float2 gCloudRenderSize;      // cloud buffer resolution (quarter/half/full)

    // Shape & Coverage
    float  gCloudCoverage;
    float  gCloudDensity;
    float  gCloudBaseScale;
    float  gCloudDetailScale;

    float  gCloudErosion;
    float  gCloudTurbulence;
    float  gCloudWeatherScale;
    int    gCloudType;            // 0=Cumulus, 1=Stratocumulus, 2=Stratus, 3=Cumulonimbus

    // Atmosphere & Layer
    float  gCloudBaseAlt;         // meters
    float  gCloudTopAlt;          // meters
    float  gCloudMaxDist;         // meters
    float  gCloudShadowDist;      // meters

    // Lighting
    float  gCloudScattering;
    float  gCloudAbsorption;
    float  gCloudExtinction;
    float  gCloudForwardG;

    float  gCloudBackG;
    float  gCloudMultiScatter;
    float  gCloudAmbient;
    float  gCloudSilverLining;

    // Wind
    float2 gCloudWindOffset;      // meters offset along XZ
    float  gCloudDetailWindSpeed;
    float  gCloudWeatherEvolSpeed;

    // Shadows & Performance
    int    gCloudSelfShadow;
    int    gCloudCastTerrainShadows;
    float  gCloudShadowIntensity;
    float  gCloudShadowSoftness;

    int    gCloudPrimarySteps;
    int    gCloudLightSteps;
    int    gCloudTemporalEnabled;
    int    gCloudEmptySpaceSkip;

    int    gCloudAdaptiveSample;
    int    gCloudDebugView;       // matches DebugViewMode enum
    int    gCloudFrameIndex;
    float  gCloudHistoryValid;    // 0 on reset / camera cut, 1 otherwise

    float  gCloudSunHalo;
    float  gCloudSunLimbDarkening;
    int    gCloudSunOcclusion;
    float  _padCloud0;
};

static const float PLANET_RADIUS_M = 6360000.0f;

float CloudRemap(float val, float origMin, float origMax, float newMin, float newMax)
{
    float denom = max(origMax - origMin, 1e-5f);
    return newMin + ((val - origMin) / denom) * (newMax - newMin);
}

// Dual-lobe Henyey-Greenstein phase function
float HenyeyGreenstein(float cosTheta, float g)
{
    float g2 = g * g;
    return (1.0f / (4.0f * PI)) * ((1.0f - g2) / pow(max(1.0f + g2 - 2.0f * g * cosTheta, 1e-4f), 1.5f));
}

float DualLobePhase(float cosTheta, float forwardG, float backG, float silverLining)
{
    float fwd = HenyeyGreenstein(cosTheta, clamp(forwardG, 0.05f, 0.92f));
    float bwd = HenyeyGreenstein(cosTheta, clamp(backG, -0.75f, -0.05f));
    // Strong forward silver-lining peak when looking toward sun
    float peak = pow(saturate(cosTheta), 6.0f) * silverLining * 0.65f;
    return lerp(bwd, fwd, 0.72f) + peak;
}

// Analytical intersection with spherical cloud shell centered at (0, -PLANET_RADIUS_M, 0)
bool IntersectCloudShell(float3 camPos, float3 rd, float baseAlt, float topAlt, float maxDist, out float tEnter, out float tExit)
{
    tEnter = 0.0f;
    tExit = 0.0f;

    float3 planetCenter = float3(0.0f, -PLANET_RADIUS_M, 0.0f);
    float3 ro = camPos - planetCenter;

    float rInner = PLANET_RADIUS_M + baseAlt;
    float rOuter = PLANET_RADIUS_M + topAlt;
    float camR = length(ro);

    float2 hitOuter = RaySphereIntersect(ro, rd, rOuter);
    float2 hitInner = RaySphereIntersect(ro, rd, rInner);

    if (hitOuter.y <= 0.0f) return false;

    if (camR < rInner)
    {
        // Camera below cloud base layer
        if (hitInner.y <= 0.0f) return false;
        // Looking downward into earth prevents seeing sky below horizon
        if (rd.y < -0.06f && camPos.y < baseAlt * 0.85f) return false;
        tEnter = max(0.0f, hitInner.y);
        tExit = min(maxDist, hitOuter.y);
    }
    else if (camR > rOuter)
    {
        // Camera above clouds
        tEnter = max(0.0f, hitOuter.x);
        tExit = (hitInner.x > 0.0f) ? min(hitInner.x, hitOuter.y) : hitOuter.y;
        tExit = min(maxDist, tExit);
    }
    else
    {
        // Camera inside cloud layer
        tEnter = 0.0f;
        tExit = (hitInner.x > 0.0f) ? min(hitInner.x, hitOuter.y) : hitOuter.y;
        tExit = min(maxDist, tExit);
    }

    return tExit > tEnter + 1.0f;
}

float GetNormalizedCloudHeight(float3 worldPos, float baseAlt, float topAlt)
{
    float3 planetCenter = float3(0.0f, -PLANET_RADIUS_M, 0.0f);
    float alt = length(worldPos - planetCenter) - PLANET_RADIUS_M;
    return saturate((alt - baseAlt) / max(topAlt - baseAlt, 100.0f));
}

// Vertical height gradient shaping Cumulus, Stratocumulus, Stratus, Cumulonimbus
float SampleHeightGradient(float h, float cloudTypeMix)
{
    // 0.0: Stratus (low flat slab)
    // 0.35: Stratocumulus (broader deck)
    // 0.65: Cumulus (flat bottom, puffy cauliflower top)
    // 1.0: Cumulonimbus (tall anvil tower)
    float stratus = saturate(CloudRemap(h, 0.02f, 0.14f, 0.0f, 1.0f)) * saturate(CloudRemap(h, 0.25f, 0.42f, 1.0f, 0.0f));
    float stratocum = saturate(CloudRemap(h, 0.05f, 0.20f, 0.0f, 1.0f)) * saturate(CloudRemap(h, 0.45f, 0.72f, 1.0f, 0.0f));
    float cumulus = saturate(CloudRemap(h, 0.03f, 0.16f, 0.0f, 1.0f)) * saturate(CloudRemap(h, 0.62f, 0.96f, 1.0f, 0.0f));
    float cumulonimbus = saturate(CloudRemap(h, 0.02f, 0.12f, 0.0f, 1.0f)) * saturate(CloudRemap(h, 0.84f, 1.00f, 1.0f, 0.0f));

    if (cloudTypeMix < 0.35f)
        return lerp(stratus, stratocum, cloudTypeMix / 0.35f);
    if (cloudTypeMix < 0.68f)
        return lerp(stratocum, cumulus, (cloudTypeMix - 0.35f) / 0.33f);
    return lerp(cumulus, cumulonimbus, (cloudTypeMix - 0.68f) / 0.32f);
}

float ComputeTypePreference(int selectedType, float weatherType)
{
    if (selectedType == 0) return lerp(0.55f, 0.78f, weatherType);      // Cumulus dominant
    if (selectedType == 1) return lerp(0.28f, 0.48f, weatherType);      // Stratocumulus
    if (selectedType == 2) return lerp(0.05f, 0.22f, weatherType);      // Stratus
    return lerp(0.70f, 1.00f, weatherType);                             // Cumulonimbus
}

// Low-cost coarse density check for empty space skipping & primary cloud mass
float SampleCloudDensityCoarse(
    float3 worldPos,
    Texture3D<float4> baseNoiseTex,
    Texture2D<float4> weatherTex,
    SamplerState linearWrap,
    out float hNorm,
    out float4 weather)
{
    hNorm = GetNormalizedCloudHeight(worldPos, gCloudBaseAlt, gCloudTopAlt);
    float2 weatherUv = (worldPos.xz + gCloudWindOffset) * (0.000042f * max(gCloudWeatherScale, 0.1f));
    weather = weatherTex.SampleLevel(linearWrap, weatherUv, 0);

    float typeMix = ComputeTypePreference(gCloudType, weather.g);
    float hGrad = SampleHeightGradient(hNorm, typeMix);
    if (hGrad <= 0.001f) return 0.0f;

    float3 wind3D = float3(gCloudWindOffset.x, gCloudTime * 1.2f, gCloudWindOffset.y);
    float3 baseUvw = (worldPos + wind3D) * (0.00030f * max(gCloudBaseScale, 0.1f));
    // Slight anvil shear at top
    baseUvw.xz += float2(0.18f, 0.08f) * hNorm;

    float4 n = baseNoiseTex.SampleLevel(linearWrap, baseUvw, 0);
    float lowFreqFbm = n.g * 0.625f + n.b * 0.25f + n.a * 0.125f;
    float baseShape = CloudRemap(n.r, -(1.0f - lowFreqFbm) * 0.85f, 1.0f, 0.0f, 1.0f);
    baseShape = saturate(baseShape * hGrad);

    // Local coverage modulation from weather map + global coverage
    float localCoverage = saturate(lerp(weather.r, 1.0f, saturate((gCloudCoverage - 0.5f) * 1.35f)) * (gCloudCoverage * 1.65f));
    float baseWithCov = saturate(CloudRemap(baseShape, saturate(1.0f - localCoverage), 1.0f, 0.0f, 1.0f));
    baseWithCov *= localCoverage;

    return baseWithCov * gCloudDensity * lerp(0.65f, 1.35f, weather.b);
}

// Full-detail density sample with curl distortion & high-frequency Worley erosion
float RefineDensity(float3 worldPos,float mipLevel, Texture3D<float4> detailNoiseTex, Texture2D<float4> curlTex, SamplerState linearWrap,float hNorm,float coarse)
{
    if (coarse <= 0.0001f) return 0.0f;

    float2 curlUv = (worldPos.xz + gCloudWindOffset * 0.5f) * 0.00045f;
    float2 curlVec = (curlTex.SampleLevel(linearWrap, curlUv, 0).xy * 2.0f - 1.0f) * gCloudTurbulence;

    float3 detailWind = float3(
        gCloudWindOffset.x * gCloudDetailWindSpeed,
        gCloudTime * 4.5f,
        gCloudWindOffset.y * gCloudDetailWindSpeed);
    float3 detailPos = worldPos + detailWind + float3(curlVec.x, 0.0f, curlVec.y) * 160.0f * (1.0f - hNorm * 0.5f);
    float3 detailUvw = detailPos * (0.00145f * max(gCloudDetailScale, 0.1f));

    float3 d = detailNoiseTex.SampleLevel(linearWrap, detailUvw, mipLevel).rgb;
    float highFreqFbm = d.r * 0.625f + d.g * 0.25f + d.b * 0.125f;

    // Wispy bottom vs cauliflower tops (Nubis technique)
    float detailModifier = lerp(highFreqFbm, 1.0f - highFreqFbm, saturate(hNorm * 5.0f));
    float baseNorm = saturate(coarse / max(gCloudDensity, 1e-4f));
    float eroded = CloudRemap(baseNorm, detailModifier * clamp(gCloudErosion, 0.0f, 0.75f) * 0.55f, 1.0f, 0.0f, 1.0f);

    // Height density ramp (denser upper cores, crisp flat bases)
    float densHeight = lerp(0.55f, 1.35f, hNorm);
    return max(0.0f, eroded) * gCloudDensity * densHeight;
}
float SampleCloudDensityFull(
    float3 worldPos,
    float mipLevel,
    Texture3D<float4> baseNoiseTex,
    Texture3D<float4> detailNoiseTex,
    Texture2D<float4> weatherTex,
    Texture2D<float4> curlTex,
    SamplerState linearWrap,
    out float hNorm)
{
    float4 weather;
    float coarse = SampleCloudDensityCoarse(worldPos, baseNoiseTex, weatherTex, linearWrap, hNorm, weather);
    return RefineDensity(worldPos,mipLevel,detailNoiseTex,curlTex,linearWrap,hNorm,coarse);
}

#endif
