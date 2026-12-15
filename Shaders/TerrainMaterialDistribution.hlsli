#ifndef ENGINE_TERRAIN_MATERIAL_DISTRIBUTION_HLSLI
#define ENGINE_TERRAIN_MATERIAL_DISTRIBUTION_HLSLI

// World-space geological distribution functions aligned with TerrainMaterialDistribution.cs.
// Verified vertical axis in Engine.Terrain / D3D12Renderer: +Y up.

float ComputeTerrainSlope01(float3 geometricNormal)
{
    return 1.0f - saturate(dot(normalize(geometricNormal), float3(0.0f, 1.0f, 0.0f)));
}

float ComputeTerrainSlopeDegrees(float3 geometricNormal)
{
    float cosTheta = saturate(dot(normalize(geometricNormal), float3(0.0f, 1.0f, 0.0f)));
    return degrees(acos(cosTheta));
}

float ComputeNormalizedAltitude01(float worldY, float2 terrainHeightRange)
{
    return saturate((worldY - terrainHeightRange.x) / max(terrainHeightRange.y - terrainHeightRange.x, 1.0f));
}

float DistHash1(float2 p)
{
    return frac(sin(dot(p, float2(127.1f, 311.7f))) * 43758.5453123f);
}

float DistValueNoise2D(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0f - 2.0f * f);
    float a = DistHash1(i);
    float b = DistHash1(i + float2(1.0f, 0.0f));
    float c = DistHash1(i + float2(0.0f, 1.0f));
    float d = DistHash1(i + float2(1.0f, 1.0f));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float DistFbmWarped2D(float2 p, float seed, float warpStrength)
{
    float2 sOff = float2(seed * 0.137f, seed * 0.293f);
    float2 warp = float2(
        DistValueNoise2D(p * 0.60f + float2(3.1f, 7.4f) + sOff) - 0.5f,
        DistValueNoise2D(p * 0.60f + float2(9.2f, 2.8f) + sOff) - 0.5f
    ) * (warpStrength * 2.2f);
    float2 q = p + warp + sOff * 0.5f;
    float sum = 0.0f;
    float amp = 0.5f;
    [unroll]
    for (int i = 0; i < 3; ++i)
    {
        sum += amp * DistValueNoise2D(q);
        q = mul(float2x2(1.6f, -1.2f, 1.2f, 1.6f), q) + float2(1.7f, 9.2f);
        amp *= 0.5f;
    }
    return saturate(sum / 0.875f);
}

void SampleWorldCurvatureAndBasins(
    Texture2D<float4> curvatureTex,
    SamplerState linearClamp,
    float2 terrainUv,
    bool curvatureTexValid,
    float3 geometricNormal,
    float2 worldXZ,
    float worldY,
    float2 heightRange,
    out float outSignedCurv,
    out float outConcavity,
    out float outRidge,
    out float outFlow)
{
    float slope = ComputeTerrainSlope01(geometricNormal);
    float alt = ComputeNormalizedAltitude01(worldY, heightRange);
    outSignedCurv = 0.0f;
    outConcavity = 0.0f;
    outRidge = 0.0f;
    outFlow = 0.0f;

    if (curvatureTexValid)
    {
        float4 c = curvatureTex.SampleLevel(linearClamp, saturate(terrainUv), 0);
        outSignedCurv = c.r * 2.0f - 1.0f;
        outConcavity = c.g;
        outRidge = c.b;
        outFlow = c.a;
        return;
    }

    // Fallback when no heightfield curvature texture was uploaded: pure world-space proxy (never screen ddx/ddy)
    float macroNoise = DistFbmWarped2D(worldXZ * 0.014f, 41.0f, 0.35f);
    outSignedCurv = clamp((macroNoise - 0.5f) * 1.4f + slope * 0.35f - (1.0f - alt) * 0.25f, -1.0f, 1.0f);
    outConcavity = saturate(-outSignedCurv * 1.35f);
    outRidge = saturate(outSignedCurv * 1.35f);
    outFlow = saturate(outConcavity * 0.65f + (1.0f - slope) * 0.35f * (1.0f - alt));
}

// Evaluates geological suitability score [0..1] in world space for one terrain layer.
float EvaluateTerrainLayerAutoMask(
    float3 worldPos,
    float slopeDeg,
    float signedCurvature,
    float concavity,
    float ridge,
    float flow,
    float4 paramsB, // slopeMinDeg, slopeMaxDeg, altMinM, altMaxM
    float4 paramsC, // curvatureInfluence, regionalVarStrength, manualPriority, intensity
    int4 flags,     // bitmask, antiQuality, priority, seed
    float transitionWidthDegrees,
    float regionalNoiseScale)
{
    bool enabled = (flags.x & 1) != 0;
    bool autoDist = (flags.x & 2) != 0;
    if (!enabled || !autoDist || paramsC.w <= 0.001f)
        return 0.0f;

    float slopeFade = clamp(transitionWidthDegrees, 1.0f, 30.0f);
    float slopeIn = smoothstep(paramsB.x - slopeFade, paramsB.x + slopeFade, slopeDeg);
    float slopeOut = (paramsB.y >= 89.5f) ? 1.0f : (1.0f - smoothstep(paramsB.y - slopeFade, paramsB.y + slopeFade, slopeDeg));
    float slopeMask = slopeIn * slopeOut;

    float altSpan = max((paramsB.w - paramsB.z) * 0.15f, 8.0f);
    float altIn = smoothstep(paramsB.z - altSpan, paramsB.z + altSpan, worldPos.y);
    float altOut = 1.0f - smoothstep(paramsB.w - altSpan, paramsB.w + altSpan, worldPos.y);
    float altMask = altIn * altOut;

    float curvInf = paramsC.x;
    float curvMask = 1.0f;
    if (abs(curvInf) > 0.01f)
    {
        float target = (curvInf > 0.0f) ? saturate(ridge * 0.85f + signedCurvature * 0.35f + 0.25f)
                                        : saturate(concavity * 0.70f + flow * 0.45f + 0.20f);
        curvMask = lerp(1.0f, target, saturate(abs(curvInf)));
    }

    float regional = DistFbmWarped2D(worldPos.xz * max(regionalNoiseScale, 0.0001f), (float)flags.w, 0.35f);
    float regFactor = 1.0f + (regional - 0.5f) * 1.35f * saturate(paramsC.y);

    return saturate(slopeMask * altMask * curvMask * regFactor * paramsC.w);
}

// Combines painted weight map with automatic geological rules, honoring user-configurable paint priority.
float CombineManualAndAutoLayerWeight(float manualWeight, float autoWeight, float manualPriority)
{
    float p = saturate(manualPriority);
    float blended = lerp(max(manualWeight, autoWeight), manualWeight + autoWeight * (1.0f - manualWeight) * 0.45f, 1.0f - p);
    return saturate(max(manualWeight * p, blended));
}

#endif
