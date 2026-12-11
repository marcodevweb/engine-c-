// Engine C# - Volumetric Cloud Upsampling, Atmospheric Composition & Cloud/Solar Debug Views

#include "CloudCommon.hlsli"

Texture2D<float4> gHdrPreCloudCopy  : register(t0);
Texture2D<float>  gSceneDepth       : register(t1);
Texture2D<float4> gCloudDebug       : register(t2);
Texture2D<float>  gCloudShadowMap   : register(t3);
Texture2D<float4> gWeatherMap       : register(t4);
Texture3D<float4> gBaseShapeNoise   : register(t5);
Texture3D<float4> gDetailNoise      : register(t6);
Texture2D<float>  gHistoryRejection : register(t7);
Texture2D<float4> gCloudHistoryTex  : register(t8);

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

float4 PSMain(PSInput input) : SV_TARGET
{
    float4 baseHdr = gHdrPreCloudCopy.SampleLevel(gPointClamp, input.Uv, 0);
    float sceneDepth = gSceneDepth.SampleLevel(gPointClamp, input.Uv, 0);
    float4 cloudSample = gCloudHistoryTex.SampleLevel(gLinearClamp, input.Uv, 0);
    float4 dbg = gCloudDebug.SampleLevel(gLinearClamp, input.Uv, 0);

    // Phase 3 Debug Views (enum values 14..25)
    // 14=CloudDensity, 15=BaseShapeNoise, 16=DetailNoise, 17=WeatherMap, 18=CloudTransmittance,
    // 19=CloudLighting, 20=CloudSelfShadows, 21=CloudShadowMap, 22=RayMarchStepCount,
    // 23=TemporalHistory, 24=HistoryRejection, 25=SolarRadiance
    if (gCloudDebugView == 14) // CloudDensity
        return float4(dbg.rrr * 8.0f, 1.0f);
    if (gCloudDebugView == 15) // BaseShapeNoise slice
    {
        float4 n = gBaseShapeNoise.SampleLevel(gLinearWrap, float3(input.Uv * 2.0f, frac(gCloudTime * 0.03f)), 0);
        return float4(n.rgb * 8.0f, 1.0f);
    }
    if (gCloudDebugView == 16) // DetailNoise slice
    {
        float4 n = gDetailNoise.SampleLevel(gLinearWrap, float3(input.Uv * 3.0f, frac(gCloudTime * 0.05f)), 0);
        return float4(n.rgb * 8.0f, 1.0f);
    }
    if (gCloudDebugView == 17) // WeatherMap
    {
        float4 w = gWeatherMap.SampleLevel(gLinearWrap, input.Uv, 0);
        return float4(w.rgb * 8.0f, 1.0f);
    }
    if (gCloudDebugView == 18) // CloudTransmittance
        return float4(cloudSample.aaa * 8.0f, 1.0f);
    if (gCloudDebugView == 19) // CloudLighting
        return float4(cloudSample.rgb, 1.0f);
    if (gCloudDebugView == 20) // CloudSelfShadows
        return float4(dbg.aaa * 8.0f, 1.0f);
    if (gCloudDebugView == 21) // CloudShadowMap
    {
        float cs = gCloudShadowMap.SampleLevel(gLinearClamp, input.Uv, 0);
        return float4(cs, cs, cs, 1.0f) * 8.0f;
    }
    if (gCloudDebugView == 22) // RayMarchStepCount
    {
        float3 heat = lerp(float3(0.1f, 0.6f, 0.2f), float3(0.95f, 0.2f, 0.1f), dbg.g);
        return float4(heat * 8.0f, 1.0f);
    }
    if (gCloudDebugView == 23) // TemporalHistory
        return float4(cloudSample.rgb + (1.0f - cloudSample.a) * 0.25f, 1.0f);
    if (gCloudDebugView == 24) // HistoryRejection
    {
        float rej = gHistoryRejection.SampleLevel(gLinearClamp, input.Uv, 0);
        return float4(rej * 8.0f, (1.0f - rej) * 4.0f, 0.2f, 1.0f);
    }
    if (gCloudDebugView == 25) // SolarRadiance
        return float4(baseHdr.rgb, 1.0f);

    // Standard Lit Composite mode (0) and Unlit bypass
    if (gCloudDebugView != 0 || gCloudEnabled < 0.5f)
    {
        return baseHdr;
    }

    // Reconstruct scene world distance to prevent distant clouds from bleeding over near terrain
    if (sceneDepth < 0.9999f)
    {
        float4 ndc = float4(input.Uv.x * 2.0f - 1.0f, (1.0f - input.Uv.y) * 2.0f - 1.0f, sceneDepth, 1.0f);
        float4 wp = mul(ndc, gCloudInvViewProj);
        wp.xyz /= max(wp.w, 1e-6f);
        if (wp.y < gCloudBaseAlt * 0.95f && gCloudCameraPos.y < gCloudBaseAlt)
        {
            return baseHdr;
        }
    }

    // Physical volumetric composition: scene * transmittance + in-scattered cloud radiance
    // Because HDR sun disk & sky are already in baseHdr, transmittance naturally occludes the sun continuously!
    float trans = cloudSample.a;
    if (gCloudSunOcclusion == 0)
    {
        float4 ndc = float4(input.Uv.x * 2.0f - 1.0f, (1.0f - input.Uv.y) * 2.0f - 1.0f, 1.0f, 1.0f);
        float4 worldFar = mul(ndc, gCloudInvViewProj);
        float3 rd = normalize((worldFar.xyz / max(worldFar.w, 1e-6f)) - gCloudCameraPos);
        if (dot(rd, normalize(gCloudSunDir)) > 0.9995f)
        {
            trans = 1.0f;
        }
    }
    float3 composed = baseHdr.rgb * trans + cloudSample.rgb;
    return float4(composed, 1.0f);
}
