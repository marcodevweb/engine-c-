// Engine C# - Histogram-Based Auto Exposure Metering (Compute Shader)

Texture2D<float4> gHdrScene : register(t0);
RWStructuredBuffer<float4> gOutMetering : register(u0); // x = avgLum, y = targetEv100

groupshared uint gHist[64];

[numthreads(8, 8, 1)]
void CS_LuminanceMeter(uint3 gid : SV_GroupThreadID, uint gidx : SV_GroupIndex)
{
    gHist[gidx] = 0;
    GroupMemoryBarrierWithGroupSync();

    uint w, h;
    gHdrScene.GetDimensions(w, h);

    // Sample an 8x8 grid of 4x4 sub-samples (1024 samples total across viewport)
    for (uint sy = 0; sy < 4; sy++)
    {
        for (uint sx = 0; sx < 4; sx++)
        {
            uint px = min(w - 1, (uint)(((gid.x * 4 + sx + 0.5f) / 32.0f) * w));
            uint py = min(h - 1, (uint)(((gid.y * 4 + sy + 0.5f) / 32.0f) * h));
            float3 hdr = gHdrScene.Load(int3(px, py, 0)).rgb;
            float lum = max(dot(hdr, float3(0.2126f, 0.7152f, 0.0722f)), 1e-4f);
            float logLum = clamp((log2(lum) + 4.0f) / 14.0f, 0.0f, 0.999f);
            uint bin = (uint)(logLum * 63.0f);
            InterlockedAdd(gHist[bin], 1);
        }
    }

    GroupMemoryBarrierWithGroupSync();

    if (gidx == 0)
    {
        // Trim bottom 10% and top 10% (prevents sun disk from blowing out auto-exposure)
        uint total = 1024;
        uint lowCut = total / 10;
        uint highCut = total - (total / 10);
        uint accum = 0;
        float weightedLogSum = 0.0f;
        uint counted = 0;

        for (uint b = 0; b < 64; b++)
        {
            uint c = gHist[b];
            uint nextAccum = accum + c;
            if (nextAccum > lowCut && accum < highCut && c > 0)
            {
                uint start = max(accum, lowCut);
                uint end = min(nextAccum, highCut);
                uint used = end - start;
                float binLog = ((b + 0.5f) / 63.0f) * 14.0f - 4.0f;
                weightedLogSum += binLog * used;
                counted += used;
            }
            accum = nextAccum;
        }

        float avgLogLum = (counted > 0) ? (weightedLogSum / counted) : 0.0f;
        float avgLum = exp2(avgLogLum);
        // Convert physical luminance (1 HDR unit = 1000 cd/m^2) to EV100: EV100 = log2(L_nits * 100 / 12.5)
        float lumNits = max(avgLum * 1000.0f, 0.1f);
        float targetEv100 = log2(lumNits * (100.0f / 12.5f));
        gOutMetering[0] = float4(avgLum, targetEv100, 0.0f, 1.0f);
    }
}
