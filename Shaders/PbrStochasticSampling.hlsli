void SampleHexStochasticPBR_Quality(
    float2 uv,
    float2 ddxUv,
    float2 ddyUv,
    float contrastPreserve,
    bool enableRot,
    int qualityTier,
    float3 materialMean,
    float3 materialStdDev,
    out float3 outAlb,
    out float3 outNrmTS,
    out float3 outRaoH,
    out float3 outMetalCoat,
    out float3 outClearCoatRough,
    out float3 outEmissive,
    out float3 outCellColor)
{
    outAlb = SampleTerrainAnisoGrad(gLayer1Albedo, uv, ddxUv, ddyUv).rgb;
    outNrmTS = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, uv, ddxUv, ddyUv));
    outRaoH = SampleTerrainAnisoGrad(gLayer1PackedRaoH, uv, ddxUv, ddyUv).rgb;
    outMetalCoat = SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, uv, ddxUv, ddyUv).rgb;
    outClearCoatRough = SampleTerrainAnisoGrad(gLayer1ClearCoatRough, uv, ddxUv, ddyUv).rgb;
    outEmissive = SampleTerrainAnisoGrad(gLayer1Emissive, uv, ddxUv, ddyUv).rgb;
    outCellColor = float3(0.25f, 0.55f, 1.0f);
    if (qualityTier <= 0)
    {
        return;
    }

    const float2x2 gridToSkewed = float2x2(1.0f, 0.0f, -0.57735027f, 1.15470054f);
    float2 skewedCoord = mul(gridToSkewed, uv * 1.15470054f);
    float2 baseId = floor(skewedCoord);
    float3 temp = float3(frac(skewedCoord), 0.0f);
    temp.z = 1.0f - temp.x - temp.y;

    float2 v1, v2, v3;
    float w1, w2, w3;
    if (temp.z > 0.0f)
    {
        v1 = baseId; v2 = baseId + float2(1.0f, 0.0f); v3 = baseId + float2(0.0f, 1.0f);
        w1 = temp.z; w2 = temp.x; w3 = temp.y;
    }
    else
    {
        v1 = baseId + float2(1.0f, 1.0f); v2 = baseId + float2(1.0f, 0.0f); v3 = baseId + float2(0.0f, 1.0f);
        w1 = -temp.z; w2 = 1.0f - temp.y; w3 = 1.0f - temp.x;
    }

    // Quality tier 3 uses steeper contrast-preserving exponent to retain crisp pebble edges.
    float maxExp = (qualityTier >= 3) ? 3.5f : 2.8f;
    float power = lerp(1.1f, maxExp, saturate(contrastPreserve));
    w1 = pow(max(w1, 1e-4f), power);
    w2 = pow(max(w2, 1e-4f), power);
    w3 = pow(max(w3, 1e-4f), power);

    // Sort dominant two cells when qualityTier == 1 (Fast 2-tap mode saves 33% texture fetches)
    if (qualityTier == 1)
    {
        if (w3 > w1) { float2 tv = v1; v1 = v3; v3 = tv; float tw = w1; w1 = w3; w3 = tw; }
        if (w3 > w2) { float2 tv = v2; v2 = v3; v3 = tv; float tw = w2; w2 = w3; w3 = tw; }
        w3 = 0.0f;
    }

    float wSum = max(w1 + w2 + w3, 1e-5f);
    w1 /= wSum; w2 /= wSum; w3 /= wSum;

    float2 seedOffset = float2((float)gLayer1MaterialSeed * 0.0173f, (float)gLayer1MaterialSeed * 0.0317f);
    float2 h1 = TerrainHash2(v1 + seedOffset), h2 = TerrainHash2(v2 + seedOffset), h3 = TerrainHash2(v3 + seedOffset);
    float a1 = enableRot ? (h1.x - 0.5f) * 6.283185f : 0.0f;
    float a2 = enableRot ? (h2.x - 0.5f) * 6.283185f : 0.0f;
    float a3 = enableRot ? (h3.x - 0.5f) * 6.283185f : 0.0f;
    float c1 = cos(a1), s1 = sin(a1), c2 = cos(a2), s2 = sin(a2), c3 = cos(a3), s3 = sin(a3);
    float offsetEnabled = (gLayer1MaterialFlags & 4) != 0 ? 1.0f : 0.0f;
    float2 uv1 = Rotate2D(uv, c1, s1) + h1 * (1.37f * offsetEnabled);
    float2 uv2 = Rotate2D(uv, c2, s2) + h2 * (1.37f * offsetEnabled);
    float2 uv3 = Rotate2D(uv, c3, s3) + h3 * (1.37f * offsetEnabled);
    float2 dx1 = Rotate2D(ddxUv, c1, s1), dy1 = Rotate2D(ddyUv, c1, s1);
    float2 dx2 = Rotate2D(ddxUv, c2, s2), dy2 = Rotate2D(ddyUv, c2, s2);
    float2 dx3 = Rotate2D(ddxUv, c3, s3), dy3 = Rotate2D(ddyUv, c3, s3);

    float3 a = SampleTerrainAnisoGrad(gLayer1Albedo, uv1, dx1, dy1).rgb;
    float3 b = SampleTerrainAnisoGrad(gLayer1Albedo, uv2, dx2, dy2).rgb;
    float3 c = (qualityTier == 1) ? 0.0f.xxx : SampleTerrainAnisoGrad(gLayer1Albedo, uv3, dx3, dy3).rgb;
    float3 blended = a * w1 + b * w2 + c * w3;
    float varianceFactor = rsqrt(max(w1 * w1 + w2 * w2 + w3 * w3, 1e-4f));
    float3 restored = materialMean + (blended - materialMean) * varianceFactor;
    float sigmaClamp = (qualityTier >= 3) ? 2.65f : 2.45f;
    float3 lowerBound = max(materialMean - sigmaClamp * max(materialStdDev, 0.01f.xxx), 0.0f.xxx);
    float3 upperBound = min(materialMean + sigmaClamp * max(materialStdDev, 0.01f.xxx), 1.0f.xxx);
    restored = clamp(restored, lowerBound, upperBound);
    outAlb = lerp(blended, restored, saturate(contrastPreserve));

    float3 n1 = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, uv1, dx1, dy1));
    float3 n2 = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, uv2, dx2, dy2));
    float3 n3 = (qualityTier == 1) ? float3(0, 0, 1) : DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, uv3, dx3, dy3));
    n1.xy = Rotate2D(n1.xy, c1, -s1); n2.xy = Rotate2D(n2.xy, c2, -s2); n3.xy = Rotate2D(n3.xy, c3, -s3);
    float3 blendedNormal = n1 * w1 + n2 * w2 + n3 * w3;
    outNrmTS = dot(blendedNormal, blendedNormal) > 1e-5f ? normalize(blendedNormal) : float3(0.0f, 0.0f, 1.0f);

    float3 r1 = SampleTerrainAnisoGrad(gLayer1PackedRaoH, uv1, dx1, dy1).rgb;
    float3 r2 = SampleTerrainAnisoGrad(gLayer1PackedRaoH, uv2, dx2, dy2).rgb;
    float3 r3 = (qualityTier == 1) ? 0.0f.xxx : SampleTerrainAnisoGrad(gLayer1PackedRaoH, uv3, dx3, dy3).rgb;
    outRaoH = r1 * w1 + r2 * w2 + r3 * w3;
    float3 m1 = SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, uv1, dx1, dy1).rgb;
    float3 m2 = SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, uv2, dx2, dy2).rgb;
    float3 m3 = (qualityTier == 1) ? 0.0f.xxx : SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, uv3, dx3, dy3).rgb;
    outMetalCoat = m1 * w1 + m2 * w2 + m3 * w3;
    float3 cr1 = SampleTerrainAnisoGrad(gLayer1ClearCoatRough, uv1, dx1, dy1).rgb;
    float3 cr2 = SampleTerrainAnisoGrad(gLayer1ClearCoatRough, uv2, dx2, dy2).rgb;
    float3 cr3 = (qualityTier == 1) ? 0.0f.xxx : SampleTerrainAnisoGrad(gLayer1ClearCoatRough, uv3, dx3, dy3).rgb;
    outClearCoatRough = cr1 * w1 + cr2 * w2 + cr3 * w3;
    float3 e1 = SampleTerrainAnisoGrad(gLayer1Emissive, uv1, dx1, dy1).rgb;
    float3 e2 = SampleTerrainAnisoGrad(gLayer1Emissive, uv2, dx2, dy2).rgb;
    float3 e3 = (qualityTier == 1) ? 0.0f.xxx : SampleTerrainAnisoGrad(gLayer1Emissive, uv3, dx3, dy3).rgb;
    outEmissive = e1 * w1 + e2 * w2 + e3 * w3;
    outCellColor = float3(h1.x * w1 + h2.x * w2 + h3.x * w3, h1.y * w1 + h2.y * w2 + h3.y * w3, w1);
}

void SampleHexStochasticPBR(
    float2 uv,
    float2 ddxUv,
    float2 ddyUv,
    float contrastPreserve,
    bool enableRot,
    float3 materialMean,
    float3 materialStdDev,
    out float3 outAlb,
    out float3 outNrmTS,
    out float3 outRaoH,
    out float3 outMetalCoat,
    out float3 outClearCoatRough,
    out float3 outEmissive,
    out float3 outCellColor)
{
    SampleHexStochasticPBR_Quality(uv, ddxUv, ddyUv, contrastPreserve, enableRot, 2,
        materialMean, materialStdDev, outAlb, outNrmTS, outRaoH, outMetalCoat, outClearCoatRough, outEmissive, outCellColor);
}

float SampleHexStochasticHeight(float2 uv, float2 ddxUv, float2 ddyUv, float contrastPreserve, bool enableRot)
{
    const float2x2 gridToSkewed = float2x2(1.0f, 0.0f, -0.57735027f, 1.15470054f);
    float2 skewed = mul(gridToSkewed, uv * 1.15470054f);
    float2 baseId = floor(skewed);
    float3 temp = float3(frac(skewed), 0.0f);
    temp.z = 1.0f - temp.x - temp.y;
    float2 v1, v2, v3;
    float w1, w2, w3;
    if (temp.z > 0.0f)
    {
        v1 = baseId; v2 = baseId + float2(1.0f, 0.0f); v3 = baseId + float2(0.0f, 1.0f);
        w1 = temp.z; w2 = temp.x; w3 = temp.y;
    }
    else
    {
        v1 = baseId + float2(1.0f, 1.0f); v2 = baseId + float2(1.0f, 0.0f); v3 = baseId + float2(0.0f, 1.0f);
        w1 = -temp.z; w2 = 1.0f - temp.y; w3 = 1.0f - temp.x;
    }
    float power = lerp(1.1f, 2.8f, saturate(contrastPreserve));
    w1 = pow(max(w1, 1e-4f), power); w2 = pow(max(w2, 1e-4f), power); w3 = pow(max(w3, 1e-4f), power);
    float sum = max(w1 + w2 + w3, 1e-5f); w1 /= sum; w2 /= sum; w3 /= sum;
    float2 seedOffset = float2((float)gLayer1MaterialSeed * 0.0173f, (float)gLayer1MaterialSeed * 0.0317f);
    float2 h1 = TerrainHash2(v1 + seedOffset), h2 = TerrainHash2(v2 + seedOffset), h3 = TerrainHash2(v3 + seedOffset);
    float a1 = enableRot ? (h1.x - 0.5f) * 6.283185f : 0.0f;
    float a2 = enableRot ? (h2.x - 0.5f) * 6.283185f : 0.0f;
    float a3 = enableRot ? (h3.x - 0.5f) * 6.283185f : 0.0f;
    float c1 = cos(a1), s1 = sin(a1), c2 = cos(a2), s2 = sin(a2), c3 = cos(a3), s3 = sin(a3);
    float offsetEnabled = (gLayer1MaterialFlags & 4) != 0 ? 1.0f : 0.0f;
    float2 uv1 = Rotate2D(uv, c1, s1) + h1 * (1.37f * offsetEnabled);
    float2 uv2 = Rotate2D(uv, c2, s2) + h2 * (1.37f * offsetEnabled);
    float2 uv3 = Rotate2D(uv, c3, s3) + h3 * (1.37f * offsetEnabled);
    float2 dx1 = Rotate2D(ddxUv, c1, s1), dy1 = Rotate2D(ddyUv, c1, s1);
    float2 dx2 = Rotate2D(ddxUv, c2, s2), dy2 = Rotate2D(ddyUv, c2, s2);
    float2 dx3 = Rotate2D(ddxUv, c3, s3), dy3 = Rotate2D(ddyUv, c3, s3);
    float hA = SampleTerrainAnisoGrad(gLayer1PackedRaoH, uv1, dx1, dy1).b;
    float hB = SampleTerrainAnisoGrad(gLayer1PackedRaoH, uv2, dx2, dy2).b;
    float hC = SampleTerrainAnisoGrad(gLayer1PackedRaoH, uv3, dx3, dy3).b;
    return hA * w1 + hB * w2 + hC * w3;
}

// Generic per-layer Hex Stochastic PBR sampler (works on any independent layer's Albedo + Normal + PackedRaoH).
void SampleLayerHexStochasticPBR(
    Texture2D<float4> texAlb,
    Texture2D<float4> texNrm,
    Texture2D<float4> texRaoH,
    float2 uv,
    float2 ddxUv,
    float2 ddyUv,
    float contrastPreserve,
    bool allowRotation,
    int qualityTier,
    int layerSeed,
    bool normalIsOpenGL,
    out float3 outAlb,
    out float3 outNrmTS,
    out float3 outRaoH)
{
    outAlb = 0.0f.xxx;
    outNrmTS = float3(0.0f, 0.0f, 1.0f);
    outRaoH = float3(0.85f, 1.0f, 0.5f);
    if (qualityTier <= 0)
    {
        outAlb = SampleTerrainAnisoGrad(texAlb, uv, ddxUv, ddyUv).rgb;
        outNrmTS = DecodeBc5Normal(SampleTerrainAnisoGrad(texNrm, uv, ddxUv, ddyUv));
        if (normalIsOpenGL) outNrmTS.y = -outNrmTS.y;
        outRaoH = SampleTerrainAnisoGrad(texRaoH, uv, ddxUv, ddyUv).rgb;
        return;
    }

    const float2x2 gridToSkewed = float2x2(1.0f, 0.0f, -0.57735027f, 1.15470054f);
    float2 skewedCoord = mul(gridToSkewed, uv * 1.15470054f);
    float2 baseId = floor(skewedCoord);
    float3 temp = float3(frac(skewedCoord), 0.0f);
    temp.z = 1.0f - temp.x - temp.y;

    float2 v1, v2, v3;
    float w1, w2, w3;
    if (temp.z > 0.0f)
    {
        v1 = baseId; v2 = baseId + float2(1.0f, 0.0f); v3 = baseId + float2(0.0f, 1.0f);
        w1 = temp.z; w2 = temp.x; w3 = temp.y;
    }
    else
    {
        v1 = baseId + float2(1.0f, 1.0f); v2 = baseId + float2(1.0f, 0.0f); v3 = baseId + float2(0.0f, 1.0f);
        w1 = -temp.z; w2 = 1.0f - temp.y; w3 = 1.0f - temp.x;
    }

    float maxExp = (qualityTier >= 3) ? 3.5f : 2.8f;
    float power = lerp(1.1f, maxExp, saturate(contrastPreserve));
    w1 = pow(max(w1, 1e-4f), power);
    w2 = pow(max(w2, 1e-4f), power);
    w3 = pow(max(w3, 1e-4f), power);

    if (qualityTier == 1)
    {
        if (w3 > w1) { float2 tv = v1; v1 = v3; v3 = tv; float tw = w1; w1 = w3; w3 = tw; }
        if (w3 > w2) { float2 tv = v2; v2 = v3; v3 = tv; float tw = w2; w2 = w3; w3 = tw; }
        w3 = 0.0f;
    }

    float wSum = max(w1 + w2 + w3, 1e-5f);
    w1 /= wSum; w2 /= wSum; w3 /= wSum;

    float2 seedOffset = float2((float)layerSeed * 0.0239f, (float)layerSeed * 0.0413f);
    float2 h1 = TerrainHash2(v1 + seedOffset), h2 = TerrainHash2(v2 + seedOffset), h3 = TerrainHash2(v3 + seedOffset);
    float a1 = allowRotation ? (h1.x - 0.5f) * 6.283185f : 0.0f;
    float a2 = allowRotation ? (h2.x - 0.5f) * 6.283185f : 0.0f;
    float a3 = allowRotation ? (h3.x - 0.5f) * 6.283185f : 0.0f;
    float c1 = cos(a1), s1 = sin(a1), c2 = cos(a2), s2 = sin(a2), c3 = cos(a3), s3 = sin(a3);
    float2 uv1 = Rotate2D(uv, c1, s1) + h1 * 1.37f;
    float2 uv2 = Rotate2D(uv, c2, s2) + h2 * 1.37f;
    float2 uv3 = Rotate2D(uv, c3, s3) + h3 * 1.37f;
    float2 dx1 = Rotate2D(ddxUv, c1, s1), dy1 = Rotate2D(ddyUv, c1, s1);
    float2 dx2 = Rotate2D(ddxUv, c2, s2), dy2 = Rotate2D(ddyUv, c2, s2);
    float2 dx3 = Rotate2D(ddxUv, c3, s3), dy3 = Rotate2D(ddyUv, c3, s3);

    float3 a = SampleTerrainAnisoGrad(texAlb, uv1, dx1, dy1).rgb;
    float3 b = SampleTerrainAnisoGrad(texAlb, uv2, dx2, dy2).rgb;
    float3 c = (qualityTier == 1) ? 0.0f.xxx : SampleTerrainAnisoGrad(texAlb, uv3, dx3, dy3).rgb;
    outAlb = a * w1 + b * w2 + c * w3;

    float3 n1 = DecodeBc5Normal(SampleTerrainAnisoGrad(texNrm, uv1, dx1, dy1));
    float3 n2 = DecodeBc5Normal(SampleTerrainAnisoGrad(texNrm, uv2, dx2, dy2));
    float3 n3 = (qualityTier == 1) ? float3(0, 0, 1) : DecodeBc5Normal(SampleTerrainAnisoGrad(texNrm, uv3, dx3, dy3));
    if (normalIsOpenGL) { n1.y = -n1.y; n2.y = -n2.y; n3.y = -n3.y; }
    n1.xy = Rotate2D(n1.xy, c1, -s1);
    n2.xy = Rotate2D(n2.xy, c2, -s2);
    n3.xy = Rotate2D(n3.xy, c3, -s3);
    float3 nSum = n1 * w1 + n2 * w2 + n3 * w3;
    outNrmTS = dot(nSum, nSum) > 1e-5f ? normalize(nSum) : float3(0.0f, 0.0f, 1.0f);

    float3 r1 = SampleTerrainAnisoGrad(texRaoH, uv1, dx1, dy1).rgb;
    float3 r2 = SampleTerrainAnisoGrad(texRaoH, uv2, dx2, dy2).rgb;
    float3 r3 = (qualityTier == 1) ? 0.0f.xxx : SampleTerrainAnisoGrad(texRaoH, uv3, dx3, dy3).rgb;
    outRaoH = r1 * w1 + r2 * w2 + r3 * w3;
}
