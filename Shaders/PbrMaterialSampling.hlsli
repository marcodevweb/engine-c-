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

PbrSurfaceSample BlendPbrSurface(PbrSurfaceSample a, PbrSurfaceSample b, float weight)
{
    float w = saturate(weight);
    PbrSurfaceSample r;
    r.BaseColor = lerp(a.BaseColor, b.BaseColor, w);
    r.NormalTS = normalize(lerp(a.NormalTS, b.NormalTS, w));
    r.Roughness = lerp(a.Roughness, b.Roughness, w);
    r.Metallic = lerp(a.Metallic, b.Metallic, w);
    r.AO = lerp(a.AO, b.AO, w);
    r.Height = lerp(a.Height, b.Height, w);
    r.Emissive = lerp(a.Emissive, b.Emissive, w);
    r.ClearCoat = lerp(a.ClearCoat, b.ClearCoat, w);
    r.ClearCoatRoughness = lerp(a.ClearCoatRoughness, b.ClearCoatRoughness, w);
    return r;
}

#endif
