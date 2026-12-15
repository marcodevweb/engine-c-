// Engine C# - Temporal Reprojection & Neighborhood-Clamped Reconstruction for Volumetric Clouds

#include "CloudCommon.hlsli"

Texture2D<float4> gCloudRaw         : register(t0);
Texture2D<float4> gPrevCloudHistory : register(t1);
SamplerState      gLinearClamp      : register(s0);
SamplerState      gPointClamp       : register(s1);

RWTexture2D<float4> gOutHistory   : register(u0);
RWTexture2D<float>  gOutRejection : register(u1);

[numthreads(8, 8, 1)]
void CS_CloudTemporalReproject(uint3 tid : SV_DispatchThreadID)
{
    uint w = (uint)gCloudRenderSize.x;
    uint h = (uint)gCloudRenderSize.y;
    if (tid.x >= w || tid.y >= h) return;

    float4 current = gCloudRaw.Load(int3(tid.xy, 0));

    if (gCloudTemporalEnabled == 0 || gCloudHistoryValid < 0.5f || gCloudEnabled < 0.5f)
    {
        gOutHistory[tid.xy] = current;
        gOutRejection[tid.xy] = 1.0f;
        return;
    }

    float2 uv = (tid.xy + 0.5f) / float2(w, h);
    float4 ndc = float4(uv.x * 2.0f - 1.0f, (1.0f - uv.y) * 2.0f - 1.0f, 1.0f, 1.0f);
    float4 worldFar = mul(ndc, gCloudInvViewProj);
    float3 rd = normalize((worldFar.xyz / max(worldFar.w, 1e-6f)) - gCloudCameraPos);

    // Project distant cloud shell anchor into previous frame clip space
    float avgCloudDist = max(gCloudBaseAlt * 2.0f, 4000.0f);
    float3 proxyPos = gCloudCameraPos + rd * avgCloudDist;
    float4 prevClip = mul(float4(proxyPos, 1.0f), gCloudPrevViewProj);

    if (prevClip.w <= 0.001f)
    {
        gOutHistory[tid.xy] = current;
        gOutRejection[tid.xy] = 1.0f;
        return;
    }

    float2 prevNdc = prevClip.xy / prevClip.w;
    float2 prevUv = float2(prevNdc.x * 0.5f + 0.5f, 0.5f - prevNdc.y * 0.5f);

    if (any(prevUv < 0.0f) || any(prevUv > 1.0f))
    {
        gOutHistory[tid.xy] = current;
        gOutRejection[tid.xy] = 1.0f;
        return;
    }

    if(current.a<0){
        gOutHistory[tid.xy]=gPrevCloudHistory.SampleLevel(gLinearClamp,prevUv,0);
        gOutRejection[tid.xy]=0;
        return;
    }
    // 3x3 spatial neighborhood min/max AABB clamping (anti-ghosting)
    float4 minBound = current;
    float4 maxBound = current;
    [unroll]
    for (int dy = -1; dy <= 1; dy++)
    {
        [unroll]
        for (int dx = -1; dx <= 1; dx++)
        {
            int2 sp = clamp(int2(tid.xy) + int2(dx, dy), int2(0, 0), int2(w - 1, h - 1));
            float4 n = gCloudRaw.Load(int3(sp, 0));
            if(n.a<0)continue;
            minBound = min(minBound, n);
            maxBound = max(maxBound, n);
        }
    }

    float4 history = gPrevCloudHistory.SampleLevel(gLinearClamp, prevUv, 0);
    float4 clampedHistory = clamp(history, minBound, maxBound);

    float diff = length(history - clampedHistory);
    float rejection = saturate(diff * 2.2f);
    // High blend factor on stationary camera, faster adaptation during rapid motion/disocclusion
    float historyWeight = lerp(0.84f, 0.25f, rejection);

    float4 resolved = lerp(current, clampedHistory, historyWeight);
    gOutHistory[tid.xy] = resolved;
    gOutRejection[tid.xy] = rejection;
}
