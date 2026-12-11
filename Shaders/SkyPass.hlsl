// Engine C# - Seamless Physical Sky, Mie Atmospheric Halo & Physically Based Solar Disk (0.53 deg)

#include "AtmosphereCommon.hlsli"

cbuffer SkyPassCB : register(b0)
{
    row_major float4x4 gInvViewProj;
    float3 gCameraPos;
    int    gAtmoEnabled;
    int    gSunEnabled;
    int    gDebugView; // 0=Lit, 25=SolarRadiance
    float  gSunHaloIntensity;
    float  gSunLimbDarkening;
};

Texture2D<float4> gTransmittanceLUT : register(t0);
Texture2D<float4> gSkyViewLUT       : register(t1);
SamplerState gLinearClamp           : register(s0);

struct PSInput
{
    float4 PositionH : SV_POSITION;
    float2 Uv        : TEXCOORD0;
};

PSInput VSMain(uint vid : SV_VertexID)
{
    PSInput o;
    float2 pos = float2((vid << 1) & 2, vid & 2);
    o.PositionH = float4(pos * float2(2.0f, -2.0f) + float2(-1.0f, 1.0f), 1.0f, 1.0f);
    o.Uv = pos;
    return o;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    // Pass-through solid background for surface-only or HaloOnly debug views
    if (gDebugView == 38) // AtmosphericHaloOnly
    {
        if (gAtmoEnabled == 0 || gSunEnabled == 0) return float4(0.0f, 0.0f, 0.0f, 1.0f);
        float4 ndcHalo = float4(input.Uv.x * 2.0f - 1.0f, (1.0f - input.Uv.y) * 2.0f - 1.0f, 1.0f, 1.0f);
        float4 worldFarHalo = mul(ndcHalo, gInvViewProj);
        float3 rdHalo = normalize((worldFarHalo.xyz / max(worldFarHalo.w, 1e-6f)) - gCameraPos);
        float3 sunDirHalo = normalize(gSunDirToSky);
        float topRadiusH = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);
        float rH = PLANET_RADIUS_KM + max(gCameraPos.y * 0.001f, 0.05f);
        float3 transH = gTransmittanceLUT.SampleLevel(gLinearClamp, TransmittanceParamsToUv(rH, max(rdHalo.y, -0.05f), topRadiusH), 0).rgb;
        float cosH = clamp(dot(rdHalo, sunDirHalo), -1.0f, 1.0f);
        float angH = acos(cosH);
        float coreH = MiePhaseHG(cosH, clamp(gMieAnisotropy, 0.55f, 0.94f));
        float softH = exp(-angH * 18.0f) * 0.022f + exp(-angH * 64.0f) * 0.11f;
        float horH = smoothstep(-0.04f, 0.03f, rdHalo.y);
        float3 radH = gSunIlluminance * transH * (coreH * 0.032f + softH * 0.22f) * gSunHaloIntensity * horH;
        return float4(radH, 1.0f);
    }

    if ((gDebugView != 0 && gDebugView != 1 && gDebugView != 13 && gDebugView < 14) || gDebugView >= 56)
    {
        return float4(0.015f, 0.018f, 0.024f, 1.0f);
    }

    if (gAtmoEnabled == 0)
    {
        return float4(0.02f, 0.024f, 0.032f, 1.0f);
    }

    // Reconstruct world-space view ray from NDC at far plane (camera-independent sky!)
    float4 ndc = float4(input.Uv.x * 2.0f - 1.0f, (1.0f - input.Uv.y) * 2.0f - 1.0f, 1.0f, 1.0f);
    float4 worldFar = mul(ndc, gInvViewProj);
    float3 rd = normalize((worldFar.xyz / max(worldFar.w, 1e-6f)) - gCameraPos);

    float3 sunDir = normalize(gSunDirToSky);
    float2 skyUv = SkyViewDirToUv(rd, sunDir);
    float3 skyColor = gSkyViewLUT.SampleLevel(gLinearClamp, skyUv, 0).rgb;

    if (gSunEnabled != 0 && (gDebugView == 0 || gDebugView == 13 || gDebugView == 18 || gDebugView == 19 || gDebugView == 23 || gDebugView == 25))
    {
        float topRadius = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);
        float r = PLANET_RADIUS_KM + max(gCameraPos.y * 0.001f, 0.05f);
        float2 transUv = TransmittanceParamsToUv(r, max(rd.y, -0.05f), topRadius);
        float3 trans = gTransmittanceLUT.SampleLevel(gLinearClamp, transUv, 0).rgb;

        float cosTheta = clamp(dot(rd, sunDir), -1.0f, 1.0f);
        float angle = acos(cosTheta);

        // Controlled physical Mie solar aureole so the 0.53 deg disk & God Rays stand out without broad white washout
        if (gSunHaloIntensity > 0.001f && rd.y > -0.05f)
        {
            float haloCore = MiePhaseHG(cosTheta, clamp(gMieAnisotropy, 0.55f, 0.94f));
            float haloSoft = exp(-angle * 18.0f) * 0.022f + exp(-angle * 64.0f) * 0.11f;
            float horizonFade = smoothstep(-0.04f, 0.03f, rd.y);
            float3 haloRad = gSunIlluminance * trans * (haloCore * 0.032f + haloSoft * 0.22f) * gSunHaloIntensity * horizonFade;
            skyColor += haloRad;
        }

        // Physical 0.53 deg Solar Disk with subpixel AA & wavelength-dependent Limb Darkening
        float sunHalfAngle = max(gSunAngularDiameterRad * 0.5f, 0.0005f);
        float fw = max(fwidth(angle), 0.00025f);
        float edgeMask = 1.0f - smoothstep(sunHalfAngle - fw * 0.85f, sunHalfAngle + fw * 0.85f, angle);

        if (edgeMask > 0.0001f)
        {
            float muDisk = sqrt(saturate(1.0f - (angle / sunHalfAngle) * (angle / sunHalfAngle)));
            // Spectrally realistic solar limb darkening (blue drops faster toward edge -> warm golden rim, bright white-gold core)
            float ld = clamp(gSunLimbDarkening, 0.0f, 1.0f);
            float3 limbProfile = float3(
                lerp(1.0f, pow(muDisk, 0.32f), ld),
                lerp(1.0f, pow(muDisk, 0.48f), ld),
                lerp(1.0f, pow(muDisk, 0.68f), ld)
            );
            // Physical disk radiance calibrated for daylight Sunny-16 EV100 & gentle bloom
            float3 diskRadiance = gSunIlluminance * trans * limbProfile * (12.0f * edgeMask);
            skyColor += diskRadiance;
        }
    }

    return float4(skyColor, 1.0f);
}
