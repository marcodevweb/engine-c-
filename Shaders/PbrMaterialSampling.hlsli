#ifndef ENGINE_PBR_MATERIAL_SAMPLING_HLSLI
#define ENGINE_PBR_MATERIAL_SAMPLING_HLSLI

struct PbrSurfaceSample
{
    float3 BaseColor;
    float3 NormalTS;
    float Roughness;
    float Metallic;
    float AO;
    float Height;
    float3 Emissive;
    float ClearCoat;
    float ClearCoatRoughness;
};

// Texture filtering LOD is a footprint measurement, not a material-feature LOD.
// Pass explicit derivatives so callers can evaluate them before divergent branches.
float ComputeTextureFootprintLOD(float2 dx, float2 dy, float2 textureSize)
{
    float2 gx = dx * textureSize;
    float2 gy = dy * textureSize;
    float rho = max(length(gx), length(gy));
    return max(0.0f, log2(max(rho, 1e-6f)));
}

// Reoriented Normal Mapping (RNM) in tangent space: use this for detail/meso normal
// composition over an existing base normal (NOT normalized linear lerp).
float3 ComposeDetailNormal(float3 baseNormalTS, float3 detailNormalTS, float strength)
{
    float3 detailScaled = normalize(lerp(float3(0.0f, 0.0f, 1.0f), detailNormalTS, saturate(strength)));
    float3 t = baseNormalTS + float3(0.0f, 0.0f, 1.0f);
    float3 u = detailScaled * float3(-1.0f, -1.0f, 1.0f);
    float3 rnm = t * dot(t, u) - u * max(t.z, 1e-4f);
    return dot(rnm, rnm) > 1e-6f ? normalize(rnm) : baseNormalTS;
}

// Linear crossfade between two distinct materials sharing the same tangent-space basis.
PbrSurfaceSample BlendSurfaceCrossfade(PbrSurfaceSample a, PbrSurfaceSample b, float weight)
{
    float w = saturate(weight);
    PbrSurfaceSample r;
    r.BaseColor = lerp(a.BaseColor, b.BaseColor, w);
    float3 nBlend = lerp(a.NormalTS, b.NormalTS, w);
    r.NormalTS = dot(nBlend, nBlend) > 1e-6f ? normalize(nBlend) : float3(0.0f, 0.0f, 1.0f);
    r.Roughness = lerp(a.Roughness, b.Roughness, w);
    r.Metallic = lerp(a.Metallic, b.Metallic, w);
    r.AO = lerp(a.AO, b.AO, w);
    r.Height = lerp(a.Height, b.Height, w);
    r.Emissive = lerp(a.Emissive, b.Emissive, w);
    r.ClearCoat = lerp(a.ClearCoat, b.ClearCoat, w);
    r.ClearCoatRoughness = lerp(a.ClearCoatRoughness, b.ClearCoatRoughness, w);
    return r;
}

PbrSurfaceSample BlendPbrSurface(PbrSurfaceSample a, PbrSurfaceSample b, float weight)
{
    return BlendSurfaceCrossfade(a, b, weight);
}

// Height-modulated blend between layer A and layer B (height contrast controlled by blendContrast)
float HeightBlendWeight(float hA, float hB, float maskB, float blendContrast)
{
    float m = saturate(maskB);
    if (blendContrast <= 0.01f) return m;
    float depth = lerp(0.42f, 0.08f, saturate(blendContrast * 0.75f));
    float aScore = (1.0f - m) + hA * saturate(blendContrast);
    float bScore = m + hB * saturate(blendContrast);
    float maxScore = max(aScore, bScore) - depth;
    float wA = max(aScore - maxScore, 0.0f);
    float wB = max(bScore - maxScore, 0.0f);
    return wB / max(wA + wB, 1e-5f);
}

// Coherent 4-layer Height Blend with priority offset and explicit fallback to Layer 0 when total weight is zero.
float4 ComputeHeightBlendWeights4(
    float4 layerWeights,
    float4 layerHeights,
    float4 layerPriorities,
    float heightInfluence,
    float blendWidth)
{
    float totalW = dot(layerWeights, 1.0f.xxxx);
    if (totalW <= 1e-4f)
        return float4(1.0f, 0.0f, 0.0f, 0.0f);

    float bw = max(blendWidth, 0.02f);
    float hi = max(heightInfluence, 0.0f);
    float4 activeMask = step(0.0001f, layerWeights);
    float4 scores = layerWeights + layerHeights * hi + layerPriorities * 0.03f;
    scores = lerp(-10.0f.xxxx, scores, activeMask);

    float maxScore = max(max(scores.x, scores.y), max(scores.z, scores.w));
    float4 blend = max(scores - maxScore + bw, 0.0f) * activeMask;
    float sum = dot(blend, 1.0f.xxxx);
    if (sum <= 1e-5f)
        return float4(1.0f, 0.0f, 0.0f, 0.0f);
    return blend / sum;
}

// Extended 5-layer Height Blend (Base Layer 0 + 4 Secondary Independent Terrain Layers) with zero-sum fallback.
void ComputeHeightBlendWeights5(
    float w0, float w1, float w2, float w3, float w4,
    float h0, float h1, float h2, float h3, float h4,
    float p0, float p1, float p2, float p3, float p4,
    float heightInfluence,
    float blendWidth,
    out float o0, out float o1, out float o2, out float o3, out float o4)
{
    float total = max(w0, 0.0f) + max(w1, 0.0f) + max(w2, 0.0f) + max(w3, 0.0f) + max(w4, 0.0f);
    if (total <= 1e-4f)
    {
        o0 = 1.0f; o1 = 0.0f; o2 = 0.0f; o3 = 0.0f; o4 = 0.0f;
        return;
    }

    float bw = max(blendWidth, 0.02f);
    float hi = max(heightInfluence, 0.0f);

    float s0 = (w0 > 0.0001f) ? (w0 + h0 * hi + p0 * 0.03f) : -10.0f;
    float s1 = (w1 > 0.0001f) ? (w1 + h1 * hi + p1 * 0.03f) : -10.0f;
    float s2 = (w2 > 0.0001f) ? (w2 + h2 * hi + p2 * 0.03f) : -10.0f;
    float s3 = (w3 > 0.0001f) ? (w3 + h3 * hi + p3 * 0.03f) : -10.0f;
    float s4 = (w4 > 0.0001f) ? (w4 + h4 * hi + p4 * 0.03f) : -10.0f;

    float maxS = max(max(max(s0, s1), max(s2, s3)), s4);
    o0 = (w0 > 0.0001f) ? max(s0 - maxS + bw, 0.0f) : 0.0f;
    o1 = (w1 > 0.0001f) ? max(s1 - maxS + bw, 0.0f) : 0.0f;
    o2 = (w2 > 0.0001f) ? max(s2 - maxS + bw, 0.0f) : 0.0f;
    o3 = (w3 > 0.0001f) ? max(s3 - maxS + bw, 0.0f) : 0.0f;
    o4 = (w4 > 0.0001f) ? max(s4 - maxS + bw, 0.0f) : 0.0f;

    float bSum = o0 + o1 + o2 + o3 + o4;
    if (bSum <= 1e-5f)
    {
        o0 = 1.0f; o1 = 0.0f; o2 = 0.0f; o3 = 0.0f; o4 = 0.0f;
        return;
    }
    float inv = 1.0f / bSum;
    o0 *= inv; o1 *= inv; o2 *= inv; o3 *= inv; o4 *= inv;
}

// World-space normal blending for independent material layers converted into a common world basis
// (avoids adding tangent-space normals from different triplanar/planar projections directly).
float3 BlendWorldNormalsNormalized(float3 worldN0, float w0, float3 worldN1, float w1, float3 worldN2, float w2, float3 worldN3, float w3, float3 worldN4, float w4)
{
    float3 accum = worldN0 * w0 + worldN1 * w1 + worldN2 * w2 + worldN3 * w3 + worldN4 * w4;
    return dot(accum, accum) > 1e-6f ? normalize(accum) : normalize(worldN0);
}

// Lagarde/Filament Specular Occlusion: avoids dark specular leaks in occluded crevices without crushing glossy normals.
float ComputeSpecularOcclusion(float NdotV, float ao, float roughness)
{
    return saturate(pow(saturate(NdotV + ao), exp2(-16.0f * roughness - 1.0f)) - 1.0f + ao);
}

// Shared PBR sampling routine for both terrain layers and 3D object meshes.
PbrSurfaceSample SamplePbrSurfaceStandard(
    Texture2D<float4> texAlb,
    Texture2D<float4> texNrm,
    Texture2D<float4> texRaoH,
    Texture2D<float4> texMetalCoat,
    Texture2D<float4> texClearCoat,
    Texture2D<float4> texEmissive,
    SamplerState samp,
    float2 uv,
    float2 dx,
    float2 dy,
    float fallbackMetallic,
    bool hasMetallicMap)
{
    PbrSurfaceSample s;
    s.BaseColor = texAlb.SampleGrad(samp, uv, dx, dy).rgb;
    float2 nXY = texNrm.SampleGrad(samp, uv, dx, dy).xy * 2.0f - 1.0f;
    s.NormalTS = float3(nXY, sqrt(saturate(1.0f - dot(nXY, nXY))));
    float3 raoH = texRaoH.SampleGrad(samp, uv, dx, dy).rgb;
    s.Roughness = raoH.r;
    s.AO = raoH.g;
    s.Height = raoH.b;
    float3 metalCoat = texMetalCoat.SampleGrad(samp, uv, dx, dy).rgb;
    s.Metallic = hasMetallicMap ? saturate(metalCoat.r) : saturate(fallbackMetallic);
    s.ClearCoat = saturate(metalCoat.g);
    s.ClearCoatRoughness = clamp(texClearCoat.SampleGrad(samp, uv, dx, dy).r, 0.08f, 1.0f);
    s.Emissive = texEmissive.SampleGrad(samp, uv, dx, dy).rgb;
    return s;
}

#endif
