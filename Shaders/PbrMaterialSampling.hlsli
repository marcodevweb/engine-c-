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

#endif