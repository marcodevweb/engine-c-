// Engine C# - HDR Exposure, White Balance, ACES Filmic Tone Mapping & sRGB Output

cbuffer ToneMapCB : register(b0)
{
    int   gExposureMode;      // 0=Manual, 1=Auto
    float gManualEv100;
    float gAutoExposureEv100; // computed on CPU/GPU from HDR luminance
    int   gToneMapper;        // 0=ACES Filmic, 1=Neutral Filmic
    float3 gWhiteBalanceGain; // linear RGB gain from Kelvin + Tint
    float  gBloomIntensity;
    int    gToneDebugView;    // 39 = BloomOnly
};

Texture2D<float4> gHdrScene : register(t0);
Texture2D<float4> gBloomTex : register(t1);
SamplerState gLinearClamp   : register(s0);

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

// ACES Filmic (Narkowicz fit, calibrated for sRGB display)
float3 AcesFilmic(float3 x)
{
    const float a = 2.51f;
    const float b = 0.03f;
    const float c = 2.43f;
    const float d = 0.59f;
    const float e = 0.14f;
    return saturate((x * (a * x + b)) / (x * (c * x + d) + e));
}

// Khronos PBR Neutral tone mapper
float3 NeutralFilmic(float3 color)
{
    const float startCompression = 0.8f - 0.04f;
    const float desaturation = 0.15f;

    float x = min(color.r, min(color.g, color.b));
    float offset = x < 0.08f ? x - 6.25f * x * x : 0.04f;
    color -= offset;

    float peak = max(color.r, max(color.g, color.b));
    if (peak < startCompression) return saturate(color);

    const float d = 1.0f - startCompression;
    float newPeak = 1.0f - d * d / (peak + d - startCompression);
    color *= newPeak / max(peak, 1e-5f);

    float g = 1.0f - 1.0f / (desaturation * (peak - newPeak) + 1.0f);
    return saturate(lerp(color, newPeak.xxx, g));
}

float3 LinearToSrgb(float3 c)
{
    c = max(c, 0.0f);
    float3 lo = c * 12.92f;
    float3 hi = 1.055f * pow(c, 1.0f / 2.4f) - 0.055f;
    return lerp(lo, hi, step(0.0031308f, c));
}

float4 PSMain(PSInput input) : SV_TARGET
{
    if (gToneDebugView == 39) // BloomOnly
    {
        float3 bloomVis = gBloomTex.SampleLevel(gLinearClamp, input.Uv, 0).rgb * max(gBloomIntensity, 0.18f) * 4.5f;
        float evOnly = 1000.0f / (1.2f * pow(2.0f, (gExposureMode == 1) ? gAutoExposureEv100 : gManualEv100));
        return float4(LinearToSrgb(AcesFilmic(bloomVis * evOnly)), 1.0f);
    }

    float3 hdr = gHdrScene.SampleLevel(gLinearClamp, input.Uv, 0).rgb;
    if (gBloomIntensity > 0.0001f)
    {
        float3 bloom = gBloomTex.SampleLevel(gLinearClamp, input.Uv, 0).rgb;
        hdr += bloom * gBloomIntensity;
    }

    float ev100 = (gExposureMode == 1) ? gAutoExposureEv100 : gManualEv100;
    // Calibrated for 1 HDR unit = 1000 lux/cd/m^2
    float exposure = 1000.0f / (1.2f * pow(2.0f, ev100));

    float3 exposed = hdr * exposure * gWhiteBalanceGain;
    float3 mapped = (gToneMapper == 0) ? AcesFilmic(exposed) : NeutralFilmic(exposed);
    float3 srgb = LinearToSrgb(mapped);

    return float4(srgb, 1.0f);
}
