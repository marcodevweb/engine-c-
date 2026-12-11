// Engine C# - Atmospheric Scattering Compute Shaders (Transmittance, MultiScatter, SkyView, SkyIrradiance SH)

#include "AtmosphereCommon.hlsli"

RWTexture2D<float4> gOutTransmittance : register(u0);
RWTexture2D<float4> gOutMultiScatter  : register(u1);
RWTexture2D<float4> gOutSkyView       : register(u2);
RWStructuredBuffer<float4> gOutSkySH  : register(u3);

Texture2D<float4> gInTransmittance : register(t0);
Texture2D<float4> gInMultiScatter  : register(t1);
Texture2D<float4> gInSkyView       : register(t2);
SamplerState gLinearClamp          : register(s0);

[numthreads(8, 8, 1)]
void CS_TransmittanceLUT(uint3 tid : SV_DispatchThreadID)
{
    uint w, h;
    gOutTransmittance.GetDimensions(w, h);
    if (tid.x >= w || tid.y >= h) return;

    float2 uv = (float2(tid.xy) + 0.5f) / float2(w, h);
    float topRadius = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);

    float r, mu;
    UvToTransmittanceParams(uv, topRadius, r, mu);

    float3 ro = float3(0.0f, r, 0.0f);
    float3 rd = float3(sqrt(max(0.0f, 1.0f - mu * mu)), mu, 0.0f);

    float2 hitAtmo = RaySphereIntersect(ro, rd, topRadius);
    float tMax = max(0.0f, hitAtmo.y);

    const int steps = 40;
    float dt = tMax / steps;
    float3 opticalDepth = 0.0f;

    for (int i = 0; i < steps; i++)
    {
        float t = (i + 0.5f) * dt;
        float3 p = ro + rd * t;
        float alt = length(p) - PLANET_RADIUS_KM;
        float3 sigmaS, sigmaT;
        GetAtmosphereMedium(alt, sigmaS, sigmaT);
        opticalDepth += sigmaT * dt;
    }

    float3 transmittance = exp(-opticalDepth);
    gOutTransmittance[tid.xy] = float4(transmittance, 1.0f);
}

float3 SampleTransmittance(float r, float mu, float topRadius)
{
    float2 uv = TransmittanceParamsToUv(r, mu, topRadius);
    return gInTransmittance.SampleLevel(gLinearClamp, uv, 0).rgb;
}

[numthreads(8, 8, 1)]
void CS_MultiScatterLUT(uint3 tid : SV_DispatchThreadID)
{
    uint w, h;
    gOutMultiScatter.GetDimensions(w, h);
    if (tid.x >= w || tid.y >= h) return;

    float2 uv = (float2(tid.xy) + 0.5f) / float2(w, h);
    float topRadius = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);

    float sunCosZenith = uv.x * 2.0f - 1.0f;
    float r = PLANET_RADIUS_KM + uv.y * max(gAtmosphereHeightKm, 10.0f);
    float3 ro = float3(0.0f, r, 0.0f);
    float3 sunDir = normalize(float3(sqrt(max(0.0f, 1.0f - sunCosZenith * sunCosZenith)), sunCosZenith, 0.0f));

    const int dirSamples = 16;
    const int raySteps = 16;
    float3 lumTotal = 0.0f;
    float3 fmsTotal = 0.0f;

    for (int d = 0; d < dirSamples; d++)
    {
        // Fibonacci sphere direction
        float fi = d + 0.5f;
        float z = 1.0f - 2.0f * fi / dirSamples;
        float phi = fi * 2.39996323f;
        float rHor = sqrt(max(0.0f, 1.0f - z * z));
        float3 rd = float3(rHor * cos(phi), z, rHor * sin(phi));

        float2 hitGround = RaySphereIntersect(ro, rd, PLANET_RADIUS_KM);
        float2 hitAtmo = RaySphereIntersect(ro, rd, topRadius);
        float tMax = (hitGround.x > 0.0f) ? hitGround.x : hitAtmo.y;
        float dt = tMax / raySteps;

        float3 throughput = 1.0f;
        float3 L = 0.0f;
        float3 fms = 0.0f;

        for (int s = 0; s < raySteps; s++)
        {
            float t = (s + 0.5f) * dt;
            float3 p = ro + rd * t;
            float pR = length(p);
            float alt = pR - PLANET_RADIUS_KM;

            float3 sigmaS, sigmaT;
            GetAtmosphereMedium(alt, sigmaS, sigmaT);

            float muS = dot(p / pR, sunDir);
            float2 groundShadow = RaySphereIntersect(p, sunDir, PLANET_RADIUS_KM);
            float3 transSun = (groundShadow.x > 0.0f) ? 0.0f : SampleTransmittance(pR, muS, topRadius);

            float3 stepTrans = exp(-sigmaT * dt);
            float3 S = sigmaS * transSun * (1.0f / (4.0f * PI));
            float3 Sint = (S - S * stepTrans) / max(sigmaT, 1e-6f);
            float3 msInt = (sigmaS - sigmaS * stepTrans) / max(sigmaT, 1e-6f);

            L += throughput * Sint;
            fms += throughput * msInt * (1.0f / (4.0f * PI));
            throughput *= stepTrans;
        }

        if (hitGround.x > 0.0f)
        {
            float3 pG = ro + rd * hitGround.x;
            float3 nG = normalize(pG);
            float ndl = saturate(dot(nG, sunDir));
            float3 transSunG = SampleTransmittance(PLANET_RADIUS_KM, dot(nG, sunDir), topRadius);
            L += throughput * gGroundAlbedo * (1.0f / PI) * ndl * transSunG;
        }

        lumTotal += L * (4.0f * PI / dirSamples);
        fmsTotal += fms * (4.0f * PI / dirSamples);
    }

    float3 psi = lumTotal / max(1.0f - fmsTotal, 0.05f);
    gOutMultiScatter[tid.xy] = float4(psi, 1.0f);
}

[numthreads(8, 8, 1)]
void CS_SkyViewLUT(uint3 tid : SV_DispatchThreadID)
{
    uint w, h;
    gOutSkyView.GetDimensions(w, h);
    if (tid.x >= w || tid.y >= h) return;

    float2 uv = (float2(tid.xy) + 0.5f) / float2(w, h);
    float topRadius = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);

    float3 sunDir = normalize(gSunDirToSky);
    float3 rd = SkyViewUvToDir(uv, sunDir);
    float r = PLANET_RADIUS_KM + 0.05f; // 50m above sea level
    float3 ro = float3(0.0f, r, 0.0f);

    float2 hitGround = RaySphereIntersect(ro, rd, PLANET_RADIUS_KM);
    float2 hitAtmo = RaySphereIntersect(ro, rd, topRadius);
    float tMax = (hitGround.x > 0.0f) ? hitGround.x : hitAtmo.y;

    int steps = (gAtmoQuality >= 3) ? 36 : ((gAtmoQuality == 2) ? 24 : 16);
    float dt = max(tMax, 0.01f) / steps;

    float cosTheta = dot(rd, sunDir);
    float phaseR = RayleighPhase(cosTheta);
    float phaseM = MiePhaseHG(cosTheta, clamp(gMieAnisotropy, -0.95f, 0.95f));

    float3 throughput = 1.0f;
    float3 L = 0.0f;

    for (int i = 0; i < steps; i++)
    {
        float t = (i + 0.5f) * dt;
        float3 p = ro + rd * t;
        float pR = length(p);
        float alt = pR - PLANET_RADIUS_KM;

        float3 rayS, mieS, sigmaT;
        GetAtmosphereMediumSplit(alt, rayS, mieS, sigmaT);

        float muS = dot(p / pR, sunDir);
        float2 hitPlanetShadow = RaySphereIntersect(p, sunDir, PLANET_RADIUS_KM);
        float3 transSun = (hitPlanetShadow.x > 0.0f) ? 0.0f : SampleTransmittance(pR, muS, topRadius);

        float2 msUv = float2(muS * 0.5f + 0.5f, saturate(alt / max(gAtmosphereHeightKm, 10.0f)));
        float3 psiMS = gInMultiScatter.SampleLevel(gLinearClamp, msUv, 0).rgb;

        float3 scatter = rayS * (transSun * phaseR + psiMS) + mieS * (transSun * phaseM + psiMS);
        float3 stepTrans = exp(-sigmaT * dt);
        float3 Sint = (scatter - scatter * stepTrans) / max(sigmaT, 1e-6f);

        L += throughput * Sint;
        throughput *= stepTrans;
    }

    if (hitGround.x > 0.0f)
    {
        float3 pG = ro + rd * hitGround.x;
        float3 nG = normalize(pG);
        float ndl = saturate(dot(nG, sunDir));
        float3 transG = SampleTransmittance(PLANET_RADIUS_KM, dot(nG, sunDir), topRadius);
        L += throughput * gGroundAlbedo * (1.0f / PI) * ndl * transG;
    }

    // Scale to physical sky luminance units (calibrated with Sunny-16 EV100 exposure)
    float3 skyColor = L * gSunIlluminance * gSkyIntensity;
    gOutSkyView[tid.xy] = float4(skyColor, 1.0f);
}

[numthreads(1, 1, 1)]
void CS_SkyIrradianceSH(uint3 tid : SV_DispatchThreadID)
{
    if (tid.x > 0 || tid.y > 0) return;

    float3 sh[9];
    [unroll]
    for (int k = 0; k < 9; k++) sh[k] = 0.0f;

    float3 sunDir = normalize(gSunDirToSky);
    const int samples = 64;
    float weight = (4.0f * PI) / samples;

    for (int i = 0; i < samples; i++)
    {
        float fi = i + 0.5f;
        float z = 1.0f - 2.0f * fi / samples;
        float phi = fi * 2.39996323f;
        float rHor = sqrt(max(0.0f, 1.0f - z * z));
        float3 d = float3(rHor * cos(phi), z, rHor * sin(phi));

        float2 uv = SkyViewDirToUv(d, sunDir);
        float3 skySample = gInSkyView.SampleLevel(gLinearClamp, uv, 0).rgb;
        // Ground bounce contribution on lower hemisphere + natural Earth sky-to-sun irradiance calibration
        float3 groundBounce = float3(0.26f, 0.21f, 0.16f) * saturate(-d.y * 1.3f) * max(sunDir.y, 0.15f) * 1.4f;
        float3 rad = lerp(skySample, groundBounce, saturate(-d.y * 2.5f)) * 2.2f * weight;

        sh[0] += rad * 0.282095f;
        sh[1] += rad * (0.488603f * d.y);
        sh[2] += rad * (0.488603f * d.z);
        sh[3] += rad * (0.488603f * d.x);
        sh[4] += rad * (1.092548f * d.x * d.y);
        sh[5] += rad * (1.092548f * d.y * d.z);
        sh[6] += rad * (0.315392f * (3.0f * d.z * d.z - 1.0f));
        sh[7] += rad * (1.092548f * d.x * d.z);
        sh[8] += rad * (0.546274f * (d.x * d.x - d.y * d.y));
    }

    [unroll]
    for (int j = 0; j < 9; j++)
    {
        gOutSkySH[j] = float4(sh[j], 0.0f);
    }
}
