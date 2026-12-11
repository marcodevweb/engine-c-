// Engine C# - Unified Froxel Volumetric Injection (God Rays + Global/Ground/Local Fog Volumes + Shadows + Temporal)

#include "VolumetricCommon.hlsli"
#include "FogVolumes.hlsli"

Texture2DArray<float>        gShadowCascades      : register(t0);
Texture2D<float>             gCloudShadowMap      : register(t1);
Texture2D<float4>            gTransmittanceLUT    : register(t2);
StructuredBuffer<float4>     gSkySH               : register(t3);
Texture3D<float4>            gBaseShapeNoise      : register(t4);
Texture2D<float4>            gBlueNoise           : register(t5);
Texture3D<float4>            gPrevFroxelScat      : register(t6);
StructuredBuffer<GpuFogVolume> gFogVolumes        : register(t7);
Texture2D<float>             gTerrainHeightfield  : register(t8);

SamplerState           gLinearClamp      : register(s0);
SamplerState           gLinearWrap       : register(s1);
SamplerComparisonState gShadowCmpSampler : register(s2);

RWTexture3D<float4> gOutFroxelScat  : register(u0); // rgb = in-scattered radiance/m, a = extinction (1/m)
RWTexture3D<float4> gOutFroxelDebug : register(u1); // r = density, g = cloudVis, b = objVis, a = rejection

float3 EvalVolSkyAmbient(float3 n)
{
    float4 sh[9];
    [unroll]
    for (int i = 0; i < 9; i++) sh[i] = gSkySH[i];

    float3 res =
        sh[0].rgb * 0.282095f * 3.141593f +
        (sh[1].rgb * (0.488603f * n.y) + sh[2].rgb * (0.488603f * n.z) + sh[3].rgb * (0.488603f * n.x)) * 2.094395f +
        (sh[4].rgb * (1.092548f * n.x * n.y) + sh[5].rgb * (1.092548f * n.y * n.z) +
         sh[6].rgb * (0.315392f * (3.0f * n.z * n.z - 1.0f)) +
         sh[7].rgb * (1.092548f * n.x * n.z) +
         sh[8].rgb * (0.546274f * (n.x * n.x - n.y * n.y))) * 0.785398f;
    return max(res, 0.0f) * (1.0f / PI);
}

[numthreads(8, 8, 1)]
void CS_VolumetricInjectAndLight(uint3 tid : SV_DispatchThreadID)
{
    uint3 dims = (uint3)gVolFroxelDims;
    if (any(tid >= dims)) return;

    if (gVolEnabled < 0.5f && gVolFogVolumeCount == 0)
    {
        gOutFroxelScat[tid] = float4(0.0f, 0.0f, 0.0f, 0.0f);
        gOutFroxelDebug[tid] = float4(0.0f, 1.0f, 1.0f, 0.0f);
        return;
    }

    // Spatially-stratified static Blue Noise in Z (breaks slice banding across adjacent froxels with 11-tap 3D filter, zero frame oscillation)
    uint2 bnCoord2 = (tid.xy + uint2(41u + tid.z * 11u, 23u + tid.z * 29u)) & 63u;
    float bnZ = gBlueNoise.Load(int3(bnCoord2, 0)).r;

    float3 jitter3 = (gVolJitterEnabled != 0)
        ? float3(0.0f, 0.0f, (bnZ - 0.5f) * 0.32f)
        : float3(0.0f, 0.0f, 0.0f);

    float2 centerUv = (tid.xy + 0.5f) / float2(dims.xy);
    float2 uv = saturate((tid.xy + 0.5f + jitter3.xy) / float2(dims.xy));
    float sliceNorm = saturate((tid.z + 0.5f + jitter3.z) / (float)dims.z);
    float linearDepth = SliceToLinearDepth(sliceNorm, gVolNearZ, gVolFarZ);

    float3 rayDir;
    float3 worldPos = ReconstructFroxelWorldPos(uv, linearDepth, gVolCameraPos, gVolInvViewProj, rayDir);

    // 1. Base Atmospheric / Height Fog Density (only when VolumetricLighting is enabled)
    float baseDensity = 0.0f;
    if (gVolEnabled >= 0.5f)
    {
        if (gVolHeightFogEnabled != 0 && linearDepth <= gVolMaxFogDist)
        {
            float heightAboveBase = max(worldPos.y - gVolBaseHeight, 0.0f);
            float heightFactor = exp(-heightAboveBase * max(gVolHeightFalloff, 0.0001f));
            float distFade = 1.0f - smoothstep(gVolMaxFogDist * 0.78f, gVolMaxFogDist, linearDepth);
            baseDensity = gVolFogDensity * heightFactor * distFade;
        }
        else if (gVolGodRaysEnabled != 0)
        {
            float altFade = exp(-max(worldPos.y, 0.0f) * 0.0008f);
            baseDensity = 0.00045f * altFade;
        }

        if (gVolDensityNoiseEnabled != 0 && baseDensity > 1e-6f)
        {
            float3 windVec = float3(cos(gVolWindDirRad), 0.08f, sin(gVolWindDirRad)) * (gVolTime * gVolNoiseSpeed * 4.0f);
            float3 noiseUvw = (worldPos - windVec) * max(gVolNoiseScale, 0.0005f);
            float n = gBaseShapeNoise.SampleLevel(gLinearWrap, noiseUvw, 0).r;
            baseDensity *= lerp(1.0f, 0.55f + n * 0.90f, saturate(gVolNoiseStrength));
        }
    }

    float baseSigmaS = baseDensity * max(gVolScatteringIntensity, 0.0f);
    float baseSigmaA = baseDensity * max(gVolAbsorption, 0.0f);
    float baseSigmaE = (baseSigmaS + baseSigmaA) * max(gVolExtinction, 0.01f);

    // 2. Active Volumetric Fog Volumes (Global, Ground, Local Box/Sphere/Ellipsoid/Cylinder/Capsule, Height, Layered)
    float sampledTerrainY = gVolTerrainBaseY;
    if (gVolHasTerrainHeightfield != 0)
    {
        float2 tUv = float2(
            (worldPos.x - gVolTerrainHeightBoundsXZ.x) * gVolTerrainHeightBoundsXZ.z,
            (worldPos.z - gVolTerrainHeightBoundsXZ.y) * gVolTerrainHeightBoundsXZ.w);
        if (all(tUv >= 0.0f) && all(tUv <= 1.0f))
        {
            sampledTerrainY = gTerrainHeightfield.SampleLevel(gLinearClamp, tUv, 0);
        }
    }

    FogEvalResult fogRes = EvaluateAllFogVolumes(
        worldPos, sampledTerrainY, linearDepth,
        gFogVolumes, gVolFogVolumeCount, gBaseShapeNoise, gLinearWrap, gVolTime, gVolNoise3DRes);

    float totalSigmaS = baseSigmaS + fogRes.SigmaS;
    float totalSigmaE = baseSigmaE + fogRes.SigmaE;

    if (totalSigmaS <= 1e-6f && fogRes.Emissive.x + fogRes.Emissive.y + fogRes.Emissive.z <= 1e-6f)
    {
        gOutFroxelScat[tid] = float4(0.0f, 0.0f, 0.0f, 0.0f);
        gOutFroxelDebug[tid] = float4(0.0f, 1.0f, 1.0f, 0.0f);
        return;
    }

    // 3. Solar Visibility: Object Occlusion (CSM) + Cloud Occlusion + Transmittance LUT
    float3 sunDir = normalize(gVolSunDir);
    float objVis = 1.0f;
    float cloudVis = 1.0f;

    bool evaluateShadows = (gVolGodRaysEnabled != 0) || (fogRes.ObjShadowWeight > 0.01f) || (fogRes.CloudShadowWeight > 0.01f);
    if (evaluateShadows)
    {
        if (gVolObjectShadowsEnabled != 0)
        {
            objVis = SampleVolumetricObjectShadow(worldPos, linearDepth, gVolCascadeCount, gVolSunShadowDist, gShadowCascades, gShadowCmpSampler);
            objVis = lerp(1.0f, objVis, saturate(gVolShadowStrength));
        }
        if (gVolCloudShadowsEnabled != 0)
        {
            cloudVis = SampleVolumetricCloudShadow(
                worldPos, gVolCameraPos, sunDir, gVolCloudShadowDist,
                gVolCloudBaseAlt, gVolCloudTopAlt, gVolCloudShadowContrast,
                gVolShadowFiltering, gCloudShadowMap, gLinearClamp);
            cloudVis = lerp(1.0f, cloudVis, saturate(gVolShadowStrength));
        }
    }

    float topRadius = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);
    float rKm = PLANET_RADIUS_KM + clamp(worldPos.y * 0.001f, 0.0f, 80.0f);
    float2 transUv = TransmittanceParamsToUv(rKm, max(sunDir.y, -0.05f), topRadius);
    float3 atmoTrans = gTransmittanceLUT.SampleLevel(gLinearClamp, transUv, 0).rgb;

    float cosTheta = dot(rayDir, sunDir);
    float3 skyAmbientBase = EvalVolSkyAmbient(float3(0.0f, 1.0f, 0.0f));

    // Base atmospheric / God Ray contribution (if enabled)
    float3 totalScatRadiance = 0.0f;
    if (baseSigmaS > 1e-6f)
    {
        float baseVis = (gVolGodRaysEnabled != 0) ? (objVis * cloudVis) : 1.0f;
        float basePhase = (gVolGodRaysEnabled != 0)
            ? DualPhaseVolumetric(cosTheta, gVolAnisotropy) * 0.22f
            : (1.0f / (4.0f * PI)) * 0.16f;
        float3 baseDir = gVolSunColor * atmoTrans * basePhase * baseVis * ((gVolGodRaysEnabled != 0) ? 1.0f : 0.25f);
        float3 baseMulti = gVolSunColor * atmoTrans * (0.008f * saturate(gVolMultiScatter)) * lerp(0.06f, 1.0f, baseVis);
        float3 baseAmb = skyAmbientBase * max(gVolAmbientContrib, 0.0f) * 0.45f;
        totalScatRadiance += (baseDir + baseMulti + baseAmb) * gVolScatteringAlbedo * baseSigmaS;
    }

    // Physical Fog Volumes contribution (shares solar lighting + God Ray directional shafts + CSM & cloud shadows!)
    // Combines EveryRay (isotropic + HG phase), Frostbite multi-scattering octave, and self-attenuation gradient.
    if (fogRes.SigmaS > 1e-6f)
    {
        float fObjVis = lerp(1.0f, objVis, fogRes.ObjShadowWeight);
        float fCloudVis = lerp(1.0f, cloudVis, fogRes.CloudShadowWeight);
        float fogSolarVis = fObjVis * fCloudVis;

        // Height-based solar self-transmittance inside dense fog cores so lit tops glow and lower shaded cores keep depth
        float sunElevFactor = saturate(sunDir.y * 1.4f + 0.18f);
        float solarSelfTrans = exp(-fogRes.LocalOpticalHint * (0.65f / max(sunElevFactor, 0.25f)));
        float visAtten = fogSolarVis * lerp(0.38f, 1.0f, solarSelfTrans);

        float useGodRayPhase = (gVolGodRaysEnabled != 0 && fogRes.AffectGodRaysWeight > 0.05f) ? fogRes.AffectGodRaysWeight : 0.0f;
        float fogPhaseIso = 1.0f / (4.0f * PI);
        float fogPhaseForward = DualPhaseVolumetric(cosTheta, fogRes.AnisotropyWeighted);
        float fogPhaseSoft = lerp(fogPhaseIso * 1.35f, fogPhaseForward * 0.72f, 0.65f);
        float fogPhase = lerp(fogPhaseSoft, fogPhaseForward * 0.85f, useGodRayPhase);

        float3 fogSun = gVolSunColor * atmoTrans * fogPhase * visAtten * fogRes.SunReceiveWeight * 1.55f;
        // Multi-scattering isotropic approximation (Frostbite / Horizon style: warm lit mist stays soft inside shadow transitions)
        float msPhase = VolHenyeyGreenstein(cosTheta, 0.22f);
        float3 fogMulti = gVolSunColor * atmoTrans * msPhase * (0.28f * saturate(fogRes.MultiScatterWeighted)) * lerp(0.18f, 1.0f, fogSolarVis) * fogRes.SunReceiveWeight;
        float3 fogSky = skyAmbientBase * (0.78f * fogRes.SkyReceiveWeight);

        totalScatRadiance += (fogSun + fogMulti + fogSky) * fogRes.AlbedoWeighted * fogRes.SigmaS;
    }

    totalScatRadiance += fogRes.Emissive;

    float4 currentVoxel = float4(totalScatRadiance, totalSigmaE);

    // 4. Motion-Compensated Temporal Reprojection (NVIDIA STBN / Frostbite stable history accumulation)
    float rejection = 0.0f;
    float frameDiff = 0.0f;
    if (gVolTemporalEnabled != 0 && gVolHistoryValid > 0.5f)
    {
        float centerSlice = (tid.z + 0.5f) / (float)dims.z;
        float centerDepth = SliceToLinearDepth(centerSlice, gVolNearZ, gVolFarZ);
        float3 tmpRay;
        float3 unjitteredPos = ReconstructFroxelWorldPos(centerUv, centerDepth, gVolCameraPos, gVolInvViewProj, tmpRay);

        // Compensate both camera movement and dominant fog wind advection
        float3 prevWorldPos = unjitteredPos - gVolDominantFogVel * (clamp(gVolDeltaTime, 0.0f, 0.1f) * 0.55f);
        float4 prevClip = mul(float4(prevWorldPos, 1.0f), gVolPrevViewProj);
        float4 prevViewPos = mul(float4(prevWorldPos, 1.0f), gVolPrevView);
        float prevDepth = -prevViewPos.z;

        if (prevClip.w > 0.001f && prevDepth >= gVolNearZ && prevDepth <= gVolFarZ)
        {
            float2 prevNdc = prevClip.xy / prevClip.w;
            float2 prevUv = float2(prevNdc.x * 0.5f + 0.5f, 0.5f - prevNdc.y * 0.5f);
            float prevSlice = LinearDepthToSlice(prevDepth, gVolNearZ, gVolFarZ);

            if (all(prevUv >= 0.0f) && all(prevUv <= 1.0f))
            {
                float4 history = gPrevFroxelScat.SampleLevel(gLinearClamp, float3(prevUv, prevSlice), 0);
                if (any(isnan(history)) || any(isinf(history))) history = currentVoxel;

                float curLuma = dot(currentVoxel.rgb, float3(0.2126f, 0.7152f, 0.0722f));
                float prevLuma = dot(history.rgb, float3(0.2126f, 0.7152f, 0.0722f));
                frameDiff = abs(curLuma - prevLuma);

                // Smoothly reject only genuine density/lighting divergence (never oscillate from sub-froxel Halton jitter)
                float densityDelta = abs(history.a - currentVoxel.a) / max(max(history.a, currentVoxel.a), 0.0040f);
                float motionRejection = smoothstep(0.35f, 1.35f, densityDelta);

                float4 minClamp = currentVoxel * 0.55f;
                float4 maxClamp = currentVoxel * 1.65f + float4(0.0020f, 0.0020f, 0.0020f, 0.0005f);
                float4 clamped = clamp(history, minClamp, maxClamp);
                float clampRejection = smoothstep(0.15f, 1.25f, length(history.rgb - clamped.rgb) / max(length(currentVoxel.rgb) + 0.008f, 0.008f));

                rejection = saturate(max(clampRejection, motionRejection));
                float blend = lerp(clamp(gVolTemporalBlend, 0.0f, 0.85f), 0.18f, rejection);
                currentVoxel = lerp(currentVoxel, clamped, blend);
            }
            else
            {
                rejection = 1.0f;
            }
        }
        else
        {
            rejection = 1.0f;
        }
    }

    if (any(isnan(currentVoxel)) || any(isinf(currentVoxel)))
    {
        currentVoxel = float4(0.0f, 0.0f, 0.0f, 0.0f);
    }
    currentVoxel = clamp(currentVoxel, 0.0f, 65000.0f);

    gOutFroxelScat[tid] = currentVoxel;
    float dbgAlpha = (gVolDebugView == 55) ? saturate(frameDiff * 80.0f) : rejection;
    gOutFroxelDebug[tid] = float4(saturate((baseDensity + fogRes.SigmaS) * 30.0f), cloudVis, objVis, dbgAlpha);
}
