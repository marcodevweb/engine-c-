// Engine C# - Energy-Conserving HDR Bloom (Prefilter, 13-tap Downsample, 3x3 Tent Upsample)

cbuffer BloomCB : register(b0)
{
    float2 gSrcTexelSize;
    float2 gDstTexelSize;
    float  gBloomThreshold;
    float  gBloomRadius;
    float  gBloomSoftKnee;
    float  _padBloom;
};

Texture2D<float4>   gSrcTex : register(t0);
Texture2D<float4>   gAddTex : register(t1);
RWTexture2D<float4> gDstTex : register(u0);
SamplerState        gLinearClamp : register(s0);

float3 SafeClampHdr(float3 c)
{
    // Clamp extreme solar spikes slightly to avoid unstable fireflies while preserving natural sun halo
    return clamp(c, 0.0f, 35.0f);
}

[numthreads(8, 8, 1)]
void CS_BloomPrefilter(uint3 tid : SV_DispatchThreadID)
{
    uint w, h;
    gDstTex.GetDimensions(w, h);
    if (tid.x >= w || tid.y >= h) return;

    float2 uv = (tid.xy + 0.5f) * gDstTexelSize;
    // 4-tap box prefilter
    float3 c =
        SafeClampHdr(gSrcTex.SampleLevel(gLinearClamp, uv + float2(-0.5f, -0.5f) * gSrcTexelSize, 0).rgb) +
        SafeClampHdr(gSrcTex.SampleLevel(gLinearClamp, uv + float2( 0.5f, -0.5f) * gSrcTexelSize, 0).rgb) +
        SafeClampHdr(gSrcTex.SampleLevel(gLinearClamp, uv + float2(-0.5f,  0.5f) * gSrcTexelSize, 0).rgb) +
        SafeClampHdr(gSrcTex.SampleLevel(gLinearClamp, uv + float2( 0.5f,  0.5f) * gSrcTexelSize, 0).rgb);
    c *= 0.25f;

    float lum = max(c.r, max(c.g, c.b));
    float knee = gBloomThreshold * gBloomSoftKnee;
    float soft = clamp(lum - gBloomThreshold + knee, 0.0f, 2.0f * knee);
    soft = (soft * soft) / max(4.0f * knee, 1e-5f);
    float contrib = max(soft, lum - gBloomThreshold) / max(lum, 1e-4f);

    gDstTex[tid.xy] = float4(c * saturate(contrib), 1.0f);
}

[numthreads(8, 8, 1)]
void CS_BloomDownsample(uint3 tid : SV_DispatchThreadID)
{
    uint w, h;
    gDstTex.GetDimensions(w, h);
    if (tid.x >= w || tid.y >= h) return;

    float2 uv = (tid.xy + 0.5f) * gDstTexelSize;
    float2 ts = gSrcTexelSize;

    // 13-tap Jimenez downsample
    float3 a = gSrcTex.SampleLevel(gLinearClamp, uv + float2(-2.0f, -2.0f) * ts, 0).rgb;
    float3 b = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 0.0f, -2.0f) * ts, 0).rgb;
    float3 c = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 2.0f, -2.0f) * ts, 0).rgb;
    float3 d = gSrcTex.SampleLevel(gLinearClamp, uv + float2(-1.0f, -1.0f) * ts, 0).rgb;
    float3 e = gSrcTex.SampleLevel(gLinearClamp, uv, 0).rgb;
    float3 f = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 1.0f, -1.0f) * ts, 0).rgb;
    float3 g = gSrcTex.SampleLevel(gLinearClamp, uv + float2(-2.0f,  0.0f) * ts, 0).rgb;
    float3 hCol = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 2.0f,  0.0f) * ts, 0).rgb;
    float3 i = gSrcTex.SampleLevel(gLinearClamp, uv + float2(-1.0f,  1.0f) * ts, 0).rgb;
    float3 j = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 1.0f,  1.0f) * ts, 0).rgb;
    float3 k = gSrcTex.SampleLevel(gLinearClamp, uv + float2(-2.0f,  2.0f) * ts, 0).rgb;
    float3 l = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 0.0f,  2.0f) * ts, 0).rgb;
    float3 m = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 2.0f,  2.0f) * ts, 0).rgb;

    float3 sum = e * 0.125f;
    sum += (a + c + k + m) * 0.03125f;
    sum += (b + g + hCol + l) * 0.0625f;
    sum += (d + f + i + j) * 0.125f;
    gDstTex[tid.xy] = float4(max(sum, 0.0f), 1.0f);
}

[numthreads(8, 8, 1)]
void CS_BloomUpsample(uint3 tid : SV_DispatchThreadID)
{
    uint w, h;
    gDstTex.GetDimensions(w, h);
    if (tid.x >= w || tid.y >= h) return;

    float2 uv = (tid.xy + 0.5f) * gDstTexelSize;
    float2 ts = gSrcTexelSize * max(gBloomRadius, 0.25f);

    // 9-tap tent filter
    float3 s00 = gSrcTex.SampleLevel(gLinearClamp, uv + float2(-ts.x, -ts.y), 0).rgb;
    float3 s10 = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 0.0f, -ts.y), 0).rgb;
    float3 s20 = gSrcTex.SampleLevel(gLinearClamp, uv + float2( ts.x, -ts.y), 0).rgb;
    float3 s01 = gSrcTex.SampleLevel(gLinearClamp, uv + float2(-ts.x,  0.0f), 0).rgb;
    float3 s11 = gSrcTex.SampleLevel(gLinearClamp, uv, 0).rgb;
    float3 s21 = gSrcTex.SampleLevel(gLinearClamp, uv + float2( ts.x,  0.0f), 0).rgb;
    float3 s02 = gSrcTex.SampleLevel(gLinearClamp, uv + float2(-ts.x,  ts.y), 0).rgb;
    float3 s12 = gSrcTex.SampleLevel(gLinearClamp, uv + float2( 0.0f,  ts.y), 0).rgb;
    float3 s22 = gSrcTex.SampleLevel(gLinearClamp, uv + float2( ts.x,  ts.y), 0).rgb;

    float3 tent = (s00 + s20 + s02 + s22) * 1.0f + (s10 + s01 + s21 + s12) * 2.0f + s11 * 4.0f;
    tent /= 16.0f;

    float3 base = gAddTex.Load(int3(tid.xy, 0)).rgb;
    gDstTex[tid.xy] = float4(base + tent * 0.65f, 1.0f);
}
