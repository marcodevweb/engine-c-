#ifndef ENGINE_PBR_MULTISCALE_HLSLI
#define ENGINE_PBR_MULTISCALE_HLSLI

// Returns normalized near, meso, and regional representation weights.
// The transition is continuous; mip filtering remains controlled by SampleGrad.
float3 ComputeMaterialScaleWeights(float distanceMeters, float nearStart, float nearEnd, float farStart, float farEnd)
{
    float nearToMid = smoothstep(nearStart, max(nearEnd, nearStart + 1e-3f), distanceMeters);
    float midToFar = smoothstep(farStart, max(farEnd, farStart + 1e-3f), distanceMeters);
    float3 weights = float3(1.0f - nearToMid, nearToMid * (1.0f - midToFar), midToFar);
    return weights / max(dot(weights, float3(1.0f, 1.0f, 1.0f)), 1e-5f);
}

float3 DecodeNeutralModulation(float4 sampleValue, float amplitude)
{
    float3 centered = sampleValue.rgb * 2.0f - 1.0f;
    return clamp(1.0f.xxx + centered * saturate(amplitude), 0.75f.xxx, 1.25f.xxx);
}

#endif
