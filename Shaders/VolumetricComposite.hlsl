// Engine C# - Dual-Range HDR Volumetric Composition (Near-Field Froxels + Far-Field Cloud Light Shafts) & Debug Views

#include "VolumetricCommon.hlsli"
#include "FogVolumes.hlsli"

Texture2D<float4> gHdrScene            : register(t0);
Texture2D<float>  gSceneDepth          : register(t1);
Texture3D<float4> gFroxelIntegrated    : register(t2);
Texture3D<float4> gFroxelDebug         : register(t3);
Texture3D<float4> gFroxelScattering    : register(t4);
Texture2D<float>  gCloudShadowMap      : register(t5);
Texture2D<float4> gTransmittanceLUT    : register(t6);
Texture2D<float4> gBlueNoise           : register(t7);
StructuredBuffer<GpuFogVolume> gFogVolumes : register(t8);
Texture3D<float4> gBaseShapeNoise      : register(t9);

SamplerState gLinearClamp : register(s0);
SamplerState gPointClamp  : register(s1);
SamplerState gLinearWrap  : register(s2);

struct PSInput
{
    float4 PositionH : SV_POSITION;
    float2 Uv        : TEXCOORD0;
};

PSInput VSMain(uint vid : SV_VertexID)
{
    PSInput o;
    float2 pos = float2((vid << 1) & 2, vid & 2);
    o.PositionH = float4(pos * float2(2.0f, -2.0f) + float2(-1.0f, 1.0f), 0.0f, 1.0f);
    o.Uv = pos;
    return o;
}

float LinearizeSceneDepth(float hwDepth, float2 uv)
{
    if (hwDepth >= 0.99999f) return gVolFarZ;
    float4 ndc = float4(uv.x * 2.0f - 1.0f, (1.0f - uv.y) * 2.0f - 1.0f, hwDepth, 1.0f);
    float4 wp = mul(ndc, gVolInvViewProj);
    wp.xyz /= max(wp.w, 1e-6f);
    float4 vp = mul(float4(wp.xyz, 1.0f), gVolView);
    return max(-vp.z, gVolNearZ);
}

float4 SampleFroxelBilateral(Texture3D<float4> tex, float2 uv, float sliceNorm, float centerLinearDepth, float2 pixelCoord)
{
    float sliceJitter = 0.0f;
    float2 bnShift = float2(0.0f, 0.0f);
    // Static spatial Blue Noise dither (zero gVolFrameIndex dependency -> zero post-TAA screen flicker!)
    if (gVolJitterEnabled != 0)
    {
        uint2 bnCoord = ((uint2)pixelCoord) & 63u;
        float bn0 = gBlueNoise.Load(int3(bnCoord, 0)).r - 0.5f;
        uint2 bnCoord2 = ((uint2)pixelCoord + uint2(17u, 31u)) & 63u;
        float bn1 = gBlueNoise.Load(int3(bnCoord2, 0)).r - 0.5f;
        sliceJitter = bn0 * (0.28f / max(gVolFroxelDims.z, 1.0f));
        bnShift = float2(bn0, bn1) * 0.20f;
    }

    float sNorm = saturate(sliceNorm + sliceJitter);
    if (gVolHighQualityUpsample == 0 || gVolInterpolationQuality == 0)
    {
        return tex.SampleLevel(gLinearClamp, float3(uv, sNorm), 0);
    }

    float2 invXY = 1.0f / max(gVolFroxelDims.xy, 1.0f);
    float4 center = tex.SampleLevel(gLinearClamp, float3(uv, sNorm), 0);

    if (gVolInterpolationQuality == 1)
    {
        float2 stepXY = invXY * 0.60f;
        float4 n0 = tex.SampleLevel(gLinearClamp, float3(uv + float2(stepXY.x, 0.0f), sNorm), 0);
        float4 n1 = tex.SampleLevel(gLinearClamp, float3(uv - float2(stepXY.x, 0.0f), sNorm), 0);
        float4 n2 = tex.SampleLevel(gLinearClamp, float3(uv + float2(0.0f, stepXY.y), sNorm), 0);
        float4 n3 = tex.SampleLevel(gLinearClamp, float3(uv - float2(0.0f, stepXY.y), sNorm), 0);
        return center * 0.44f + (n0 + n1 + n2 + n3) * 0.14f;
    }

    // Quality >= 2: 9-tap Depth-Aware Gaussian Bilateral Filter (breaks Mach bands / grid squares, avoids foreground bleed)
    float depthSigma = max(centerLinearDepth * 0.14f, 1.8f);
    float2 stepXY = invXY * 0.72f;
    static const float2 kOffsets[8] =
    {
        float2(-1.0f,  0.0f), float2( 1.0f,  0.0f), float2( 0.0f, -1.0f), float2( 0.0f,  1.0f),
        float2(-0.7071f, -0.7071f), float2( 0.7071f, -0.7071f), float2(-0.7071f,  0.7071f), float2( 0.7071f,  0.7071f)
    };
    static const float kSpatialWeights[8] = { 0.75f, 0.75f, 0.75f, 0.75f, 0.55f, 0.55f, 0.55f, 0.55f };

    float4 accum = center;
    float totalW = 1.0f;
    [unroll]
    for (int k = 0; k < 8; k++)
    {
        float2 tapUv = saturate(uv + (kOffsets[k] + bnShift) * stepXY);
        float tapHwDepth = gSceneDepth.SampleLevel(gPointClamp, tapUv, 0);
        float tapLinDepth = LinearizeSceneDepth(tapHwDepth, tapUv);
        float depthDiff = abs(tapLinDepth - centerLinearDepth);
        float bilateralW = exp(-depthDiff / depthSigma) * kSpatialWeights[k];

        float tapSlice = LinearDepthToSlice(min(tapLinDepth, gVolFarZ), gVolNearZ, gVolFarZ);
        float4 tapVal = tex.SampleLevel(gLinearClamp, float3(tapUv, saturate(lerp(sNorm, tapSlice, 0.5f))), 0);
        accum += tapVal * bilateralW;
        totalW += bilateralW;
    }
    return accum / max(totalW, 1e-4f);
}

// Far-field atmospheric light shafts integrated strictly beyond NearFieldDist [gVolNearFieldDist .. gVolFarFieldDist]
// Eliminates double-counting with Near-Field Froxels and connects sky cloud breaks down to horizon/terrain!
float4 EvaluateFarFieldLightShafts(float2 pixelCoord, float3 rayDir, float maxSceneDist, out float farAvgCloudVis)
{
    farAvgCloudVis = 1.0f;
    if (gVolEnabled < 0.5f || gVolGodRaysEnabled == 0 || gVolFarFieldEnabled == 0)
    {
        return float4(0.0f, 0.0f, 0.0f, 1.0f);
    }

    float tStart = max(gVolNearFieldDist, 60.0f);
    float tEnd = min(maxSceneDist, max(gVolFarFieldDist, tStart + 50.0f));
    if (tEnd <= tStart + 5.0f)
    {
        return float4(0.0f, 0.0f, 0.0f, 1.0f);
    }

    // Clamp top ray traversal if looking steeply upward above cloud layer
    if (rayDir.y > 0.01f && gVolCameraPos.y < gVolCloudTopAlt)
    {
        float tTop = (gVolCloudTopAlt - gVolCameraPos.y) / rayDir.y;
        tEnd = min(tEnd, tTop);
        if (tEnd <= tStart + 5.0f)
        {
            return float4(0.0f, 0.0f, 0.0f, 1.0f);
        }
    }

    const int steps = 20;
    uint2 bnCoord = ((uint2)pixelCoord) & 63u;
    float jitter = (gVolJitterEnabled != 0) ? (0.35f + gBlueNoise.Load(int3(bnCoord, 0)).r * 0.30f) : 0.5f;

    float3 sunDir = normalize(gVolSunDir);
    float cosTheta = dot(rayDir, sunDir);
    float phase = DualPhaseVolumetric(cosTheta, clamp(gVolAnisotropy, 0.60f, 0.86f)) * 0.88f;

    float topRadius = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);
    float baseDensity = clamp(max(gVolFogDensity, 0.0010f) * 0.042f, 0.000028f, 0.000110f) * max(gVolScatteringIntensity, 0.1f);

    float3 accumScatter = 0.0f;
    float accumTrans = 1.0f;
    float visSum = 0.0f;
    float prevT = tStart;

    [loop]
    for (int i = 0; i < steps; i++)
    {
        // Quadratic distance distribution puts higher precision nearer horizon clouds/mid-ground
        float uNext = (float)(i + 1) / (float)steps;
        float uMid = ((float)i + jitter) / (float)steps;
        float nextT = lerp(tStart, tEnd, uNext * uNext);
        float midT = lerp(tStart, tEnd, uMid * uMid);
        float ds = max(nextT - prevT, 1.0f);
        prevT = nextT;

        float3 worldPos = gVolCameraPos + rayDir * midT;
        if (worldPos.y < -4.0f || worldPos.y >= gVolCloudTopAlt) continue;

        float altFactor = exp(-max(worldPos.y - gVolBaseHeight, 0.0f) * 0.00075f);
        float sigmaS = baseDensity * altFactor;
        float sigmaE = sigmaS * max(1.0f + gVolAbsorption, 0.25f) * max(gVolExtinction, 0.25f);
        if (sigmaS <= 1e-7f) continue;

        float cloudVis = (gVolCloudShadowsEnabled != 0)
            ? SampleVolumetricCloudShadow(
                worldPos, gVolCameraPos, sunDir, gVolCloudShadowDist,
                gVolCloudBaseAlt, gVolCloudTopAlt, gVolCloudShadowContrast,
                gVolShadowFiltering, gCloudShadowMap, gLinearClamp)
            : 1.0f;
        cloudVis = lerp(1.0f, cloudVis, saturate(gVolShadowStrength));
        visSum += cloudVis;

        float rKm = PLANET_RADIUS_KM + clamp(worldPos.y * 0.001f, 0.0f, 80.0f);
        float2 transUv = TransmittanceParamsToUv(rKm, max(sunDir.y, -0.05f), topRadius);
        float3 atmoTrans = gTransmittanceLUT.SampleLevel(gLinearClamp, transUv, 0).rgb;

        float3 direct = gVolSunColor * atmoTrans * phase * cloudVis;
        float3 multi = gVolSunColor * atmoTrans * (0.008f * saturate(gVolMultiScatter)) * lerp(0.05f, 1.0f, cloudVis);
        float3 S = (direct + multi) * gVolScatteringAlbedo * sigmaS;

        float stepTrans = exp(-sigmaE * ds);
        float3 integ = (sigmaE > 1e-6f) ? ((S - S * stepTrans) / sigmaE) : (S * ds);
        accumScatter += accumTrans * integ;
        accumTrans *= stepTrans;
    }

    farAvgCloudVis = visSum / (float)steps;
    return float4(accumScatter, accumTrans);
}

float4 PSMain(PSInput input) : SV_TARGET
{
    float4 sceneHdr = gHdrScene.SampleLevel(gPointClamp, input.Uv, 0);
    float hwDepth = gSceneDepth.SampleLevel(gPointClamp, input.Uv, 0);
    bool isSky = (hwDepth >= 0.99999f);

    float4 farNdc = float4(input.Uv.x * 2.0f - 1.0f, (1.0f - input.Uv.y) * 2.0f - 1.0f, 1.0f, 1.0f);
    float4 worldFar = mul(farNdc, gVolInvViewProj);
    float3 rayDir = normalize((worldFar.xyz / max(worldFar.w, 1e-6f)) - gVolCameraPos);

    float linearViewDepth = gVolFarZ;
    float rayDistToScene = max(gVolFarFieldDist, gVolFarZ);
    if (!isSky)
    {
        float4 ndc = float4(input.Uv.x * 2.0f - 1.0f, (1.0f - input.Uv.y) * 2.0f - 1.0f, hwDepth, 1.0f);
        float4 wp = mul(ndc, gVolInvViewProj);
        wp.xyz /= max(wp.w, 1e-6f);
        float4 vp = mul(float4(wp.xyz, 1.0f), gVolView);
        linearViewDepth = max(-vp.z, gVolNearZ);
        rayDistToScene = length(wp.xyz - gVolCameraPos);
    }

    float sliceNorm = LinearDepthToSlice(min(linearViewDepth, gVolFarZ), gVolNearZ, gVolFarZ);
    float4 nearVol = SampleFroxelBilateral(gFroxelIntegrated, input.Uv, sliceNorm, linearViewDepth, input.PositionH.xy);
    float4 dbg = gFroxelDebug.SampleLevel(gLinearClamp, float3(input.Uv, max(sliceNorm * 0.55f, 0.05f)), 0);
    float4 scat = gFroxelScattering.SampleLevel(gLinearClamp, float3(input.Uv, max(sliceNorm * 0.55f, 0.05f)), 0);

    float farCloudVis = 1.0f;
    float4 farVol = EvaluateFarFieldLightShafts(input.PositionH.xy, rayDir, rayDistToScene, farCloudVis);

    float3 totalScatter = nearVol.rgb + nearVol.a * farVol.rgb;
    float totalTrans = nearVol.a * farVol.a;

    // Debug Views: 26..37 (Phase 4) + 40..51 (Phase 5 Fog Diagnostics)
    if (gVolDebugView == 26 || gVolDebugView == 40) // FroxelDensity / FogDensity
    {
        float optDepth = (gVolDebugView == 40) ? -log(max(nearVol.a, 1e-4f)) : dbg.r;
        float dVis = saturate(optDepth * 1.45f);
        float3 heat = lerp(float3(0.05f, 0.14f, 0.35f), float3(0.95f, 0.78f, 0.25f), dVis);
        return float4(heat * 6.0f, 1.0f);
    }
    if (gVolDebugView == 41) // FogExtinction
    {
        float extVis = saturate(1.0f - totalTrans);
        return float4(lerp(float3(0.04f, 0.08f, 0.18f), float3(1.0f, 0.45f, 0.15f), extVis) * 6.0f, 1.0f);
    }
    if (gVolDebugView == 42) // FogTransmittance
        return float4(totalTrans.xxx * 8.0f, 1.0f);
    if (gVolDebugView == 43) // FogScattering
        return float4(totalScatter * 2.4f, 1.0f);
    if (gVolDebugView >= 44 && gVolDebugView <= 51)
    {
        float maxRange = min(rayDistToScene, gVolFarZ * 0.85f);
        float3 sampleWorld = gVolCameraPos + rayDir * (maxRange * 0.55f);
        FogEvalResult diag = EvaluateAllFogVolumes(sampleWorld, gVolTerrainBaseY, maxRange * 0.55f, gFogVolumes, gVolFogVolumeCount, gBaseShapeNoise, gLinearWrap, gVolTime, gVolNoise3DRes);

        if (gVolDebugView == 44) return float4(diag.AlbedoWeighted * 6.0f, 1.0f); // FogAlbedo
        if (gVolDebugView == 49) // FogWindDirection
        {
            float2 wd = float2(cos(gVolWindDirRad), sin(gVolWindDirRad)) * 0.5f + 0.5f;
            return float4(wd.x * 5.0f, wd.y * 5.0f, 2.0f, 1.0f);
        }
        if (gVolDebugView == 50) // FroxelGridDebug
        {
            float2 cell = abs(frac(input.Uv * gVolFroxelDims.xy) - 0.5f);
            float grid = (cell.x > 0.44f || cell.y > 0.44f) ? 1.0f : 0.12f;
            return float4(float3(0.2f, 0.7f, 1.0f) * grid * 5.0f, 1.0f);
        }

        // Ray-accumulated multi-sample diagnostics for local volumes / overlap / terrain-follow / noise / tile count
        float maxMaskSum = 0.0f;
        float maxOverlap = 0.0f;
        float maxTerrainMask = 0.0f;
        float maxNoise = 0.0f;
        [unroll]
        for (int si = 1; si <= 8; si++)
        {
            float tRay = max(1.5f, maxRange * ((float)si / 8.5f));
            FogEvalResult sDiag = EvaluateAllFogVolumes(gVolCameraPos + rayDir * tRay, gVolTerrainBaseY, tRay, gFogVolumes, gVolFogVolumeCount, gBaseShapeNoise, gLinearWrap, gVolTime, gVolNoise3DRes);
            maxMaskSum = max(maxMaskSum, sDiag.VolumeMaskSum);
            maxOverlap = max(maxOverlap, sDiag.OverlapCount);
            maxTerrainMask = max(maxTerrainMask, sDiag.TerrainFollowMask);
            maxNoise = max(maxNoise, sDiag.RawNoise);
        }

        if (gVolDebugView == 45) return float4(saturate(maxMaskSum).xxx * 6.0f, 1.0f); // LocalVolumeBounds
        if (gVolDebugView == 46) // VolumeOverlap
        {
            float ov = saturate(maxOverlap / 4.0f);
            float3 ovCol = (maxOverlap > 1.5f) ? float3(1.0f, 0.25f, 0.15f) : (maxOverlap > 0.5f ? float3(0.2f, 0.85f, 0.45f) : float3(0.06f, 0.08f, 0.14f));
            return float4(ovCol * (2.5f + ov * 4.0f), 1.0f);
        }
        if (gVolDebugView == 47) return float4(maxTerrainMask.xxx * 6.0f, 1.0f); // TerrainFollowingDebug
        if (gVolDebugView == 48) return float4(maxNoise.xxx * 6.0f, 1.0f); // FogNoiseDensity
        if (gVolDebugView == 51) // VolumeCountPerTile
        {
            float cnt = saturate(maxOverlap / 4.0f);
            float3 heatCol = (maxOverlap < 0.5f) ? float3(0.04f, 0.09f, 0.18f) : lerp(float3(0.12f, 0.72f, 0.36f), float3(1.0f, 0.22f, 0.12f), cnt);
            return float4(heatCol * 5.0f, 1.0f);
        }
    }
    if (gVolDebugView == 27) // FroxelLighting
        return float4(scat.rgb * 1800.0f, 1.0f);
    if (gVolDebugView == 28) // VolumetricScattering
        return float4(totalScatter * 2.2f, 1.0f);
    if (gVolDebugView == 29) // VolumetricTransmittance
        return float4(totalTrans.xxx * 8.0f, 1.0f);
    if (gVolDebugView == 30) // CloudOcclusion
    {
        float combCloud = min(dbg.g, farCloudVis);
        return float4(combCloud.xxx * 8.0f, 1.0f);
    }
    if (gVolDebugView == 31) // ObjectOcclusion
        return float4(dbg.bbb * 8.0f, 1.0f);
    if (gVolDebugView == 32) // VolumetricShadows
    {
        float comb = min(dbg.g, farCloudVis) * dbg.b;
        return float4(comb.xxx * 8.0f, 1.0f);
    }
    if (gVolDebugView == 33) // VolumetricTemporalHistory
        return float4(nearVol.rgb * 2.5f + (1.0f - nearVol.a) * 0.25f, 1.0f);
    if (gVolDebugView == 34) // VolumetricHistoryRejection
        return float4(dbg.a * 8.0f, (1.0f - dbg.a) * 4.0f, 0.15f, 1.0f);
    if (gVolDebugView == 35) // GodRaysOnly
        return float4(totalScatter * 2.6f, 1.0f);
    if (gVolDebugView == 36) // NearFieldScattering
        return float4(nearVol.rgb * 2.8f, 1.0f);
    if (gVolDebugView == 37) // FarFieldScattering
        return float4(farVol.rgb * 2.8f, 1.0f);
    if (gVolDebugView == 52) // FogAnimatedNoise (continuous world-space advected 3D noise)
    {
        float maxRange = min(rayDistToScene, gVolFarZ * 0.75f);
        float3 sampleWorld = gVolCameraPos + rayDir * (maxRange * 0.45f);
        float3 wDir = normalize(float3(cos(gVolWindDirRad), 0.05f, sin(gVolWindDirRad) + 1e-5f));
        float3 animPos = (sampleWorld - wDir * (gVolTime * max(gVolNoiseSpeed, 0.8f) * 3.0f)) * max(gVolNoiseScale, 0.012f);
        float4 nA = gBaseShapeNoise.SampleLevel(gLinearWrap, animPos, 0);
        float4 nB = gBaseShapeNoise.SampleLevel(gLinearWrap, animPos * 1.65f + float3(0.23f, 0.41f, 0.17f), 0);
        float animN = saturate((nA.r * 0.65f + nB.r * 0.35f) * 1.15f);
        return float4(float3(animN * 0.75f, animN * 0.95f, animN * 1.15f) * 5.0f, 1.0f);
    }
    if (gVolDebugView == 53) // VolumetricUpsampling (filtered nearVol vs raw single-tap delta)
    {
        float4 rawTap = gFroxelIntegrated.SampleLevel(gPointClamp, float3(input.Uv, sliceNorm), 0);
        float delta = length(nearVol.rgb - rawTap.rgb) * 18.0f;
        return float4(nearVol.rgb * 2.2f + float3(delta * 0.8f, delta * 0.4f, 0.0f), 1.0f);
    }
    if (gVolDebugView == 54) // VolumetricHistoryWeight
    {
        float weight = lerp(clamp(gVolTemporalBlend, 0.0f, 0.85f), 0.18f, dbg.a);
        return float4(lerp(float3(0.9f, 0.2f, 0.1f), float3(0.15f, 0.85f, 0.35f), saturate(weight)) * 5.0f, 1.0f);
    }
    if (gVolDebugView == 55) // VolumetricFrameDifference
    {
        float diff = saturate(dbg.a);
        float3 col = lerp(float3(0.02f, 0.06f, 0.16f), float3(1.0f, 0.35f, 0.08f), diff);
        return float4(col * 6.0f, 1.0f);
    }

    if (gVolDebugView != 0 || (gVolEnabled < 0.5f && gVolFogVolumeCount == 0))
    {
        return sceneHdr;
    }

    // Dual-Range HDR Composition: continuous near-field Beer-Lambert across terrain & horizon sky, gentle far-field contrast preservation
    float effectiveTrans = isSky ? (nearVol.a * lerp(1.0f, farVol.a, 0.35f)) : totalTrans;
    float3 composed = sceneHdr.rgb * effectiveTrans + totalScatter;
    return float4(composed, 1.0f);
}
