// Engine C# - Volumetric Cloud Ray Marching Compute Shader (SM 5.0)
// Implements analytical shell intersection, empty-space skipping, adaptive step size, blue-noise jitter,
// cone-sampled self-shadowing, dual-lobe Henyey-Greenstein + multiple scattering + sky ambient + aerial perspective.

#include "CloudCommon.hlsli"

Texture3D<float4>        gBaseShapeNoise  : register(t0);
Texture3D<float4>        gDetailNoise     : register(t1);
Texture2D<float4>        gWeatherMap      : register(t2);
Texture2D<float4>        gCurlNoise       : register(t3);
Texture2D<float4>        gBlueNoise       : register(t4);
Texture2D<float4>        gTransmittanceLUT: register(t5);
Texture2D<float4>        gSkyViewLUT      : register(t6);
StructuredBuffer<float4> gSkySH           : register(t7);
Texture2D<float>         gPrepassDepth    : register(t8);

SamplerState gLinearClamp : register(s0);
SamplerState gLinearWrap  : register(s1);
SamplerState gPointClamp  : register(s2);

RWTexture2D<float4> gOutCloudRaw   : register(u0); // rgb = in-scattered HDR radiance, a = transmittance
RWTexture2D<float4> gOutCloudDebug : register(u1); // r = avgDensity, g = stepsRatio, b = directScatter, a = selfShadowAvg

float3 EvalSkyAmbient(float3 n)
{
    float4 sh[9];
    [unroll]
    for (int i = 0; i < 9; i++) sh[i] = gSkySH[i];

    float3 res =
        sh[0].rgb * 0.282095f * 3.141593f +
        (sh[1].rgb * (0.488603f * n.y) + sh[2].rgb * (0.488603f * n.z) + sh[3].rgb * (0.488603f * n.x)) * 2.094395f +
        (sh[4].rgb * (1.092548f * n.x * n.y) + sh[5].rgb * (1.092548f * n.y * n.z) +
         sh[6].rgb * (0.315392f * (3.0f * n.z * n.z - 1.0f)) +
         sh[7].rgb * (1.092548f * n.x * n.z) +
         sh[8].rgb * (0.546274f * (n.x * n.x - n.y * n.y))) * 0.785398f;
    return max(res, 0.0f) * (1.0f / PI);
}

// Secondary light marching toward the sun (self-shadowing)
float MarchLightRay(float3 pos, float3 sunDir, float lightStepDist)
{
    if (gCloudSelfShadow == 0) return 0.0f;

    // 6-tap directional cone offsets (Nubis style)
    static const float3 kNoiseKernel[6] = {
        float3( 0.30f,  0.15f, -0.20f),
        float3(-0.25f,  0.35f,  0.15f),
        float3( 0.15f, -0.25f,  0.30f),
        float3(-0.30f, -0.10f, -0.25f),
        float3( 0.10f,  0.25f,  0.25f),
        float3(-0.15f, -0.30f,  0.10f)
    };

    float opticalDepth = 0.0f;
    int lightSteps = clamp(gCloudLightSteps, 2, 16);
    float3 samplePos = pos;

    [loop]
    for (int s = 0; s < lightSteps; s++)
    {
        float stepMul = (s == lightSteps - 1) ? 2.8f : (1.0f + s * 0.35f);
        float ds = lightStepDist * stepMul;
        samplePos += (sunDir + kNoiseKernel[s % 6] * 0.22f * ((s + 1.0f) / lightSteps)) * ds;

        float hNorm;
        float4 weather;
        float dens = SampleCloudDensityCoarse(samplePos, gBaseShapeNoise, gWeatherMap, gLinearWrap, hNorm, weather);
        if (s < 2 && dens > 0.0005f)
        {
            dens = RefineDensity(samplePos,1,gDetailNoise,gCurlNoise,gLinearWrap,hNorm,dens);
        }

        opticalDepth += dens * ds;
        if (opticalDepth > 12.0f) break;
    }

    return opticalDepth;
}

// Reconstruct linear scene distance from hardware depth buffer
float GetSceneMaxRayDist(float2 uv, float3 rd)
{
    float hwDepth = gPrepassDepth.SampleLevel(gPointClamp, uv, 0);
    if (hwDepth >= 0.9999f) return gCloudMaxDist;

    float4 ndc = float4(uv.x * 2.0f - 1.0f, (1.0f - uv.y) * 2.0f - 1.0f, hwDepth, 1.0f);
    float4 worldPos = mul(ndc, gCloudInvViewProj);
    worldPos.xyz /= max(worldPos.w, 1e-6f);
    return length(worldPos.xyz - gCloudCameraPos);
}

[numthreads(8, 8, 1)]
void CS_VolumetricClouds(uint3 tid : SV_DispatchThreadID)
{
    uint w = (uint)gCloudRenderSize.x;
    uint h = (uint)gCloudRenderSize.y;
    if (tid.x >= w || tid.y >= h) return;

    if (gCloudEnabled < 0.5f || gCloudCoverage <= 0.001f || gCloudDensity <= 0.0001f)
    {
        gOutCloudRaw[tid.xy] = float4(0.0f, 0.0f, 0.0f, 1.0f);
        gOutCloudDebug[tid.xy] = float4(0.0f, 0.0f, 0.0f, 1.0f);
        return;
    }

    // Sub-pixel jitter for temporal convergence without spatial artifacts
    uint2 bnCoord = (tid.xy + uint2((uint)gCloudFrameIndex * 17u, (uint)gCloudFrameIndex * 31u)) & 63u;
    float blueNoise = gBlueNoise.Load(int3(bnCoord, 0)).r;

    float2 uv = (tid.xy + 0.5f) / float2(w, h);
    float4 ndc = float4(uv.x * 2.0f - 1.0f, (1.0f - uv.y) * 2.0f - 1.0f, 1.0f, 1.0f);
    float4 worldFar = mul(ndc, gCloudInvViewProj);
    float3 rd = normalize((worldFar.xyz / max(worldFar.w, 1e-6f)) - gCloudCameraPos);

    // Preserve valid sky history behind moving silhouettes. Composite uses full-resolution depth.
    float sceneDist = gCloudTemporalEnabled!=0 && gCloudDebugView==0 && gCloudCameraPos.y<gCloudBaseAlt
        ? gCloudMaxDist : GetSceneMaxRayDist(uv, rd);

    float tEnter, tExit;
    if (!IntersectCloudShell(gCloudCameraPos, rd, gCloudBaseAlt, gCloudTopAlt, min(gCloudMaxDist, sceneDist), tEnter, tExit))
    {
        gOutCloudRaw[tid.xy] = float4(0.0f, 0.0f, 0.0f, 1.0f);
        gOutCloudDebug[tid.xy] = float4(0.0f, 0.0f, 0.0f, 1.0f);
        return;
    }

    // Rotate full-resolution workgroups. Always march uncovered edges and camera cuts.
    if(gCloudTemporalEnabled!=0 && gCloudHistoryValid>.5 && gCloudDebugView==0 &&
        ((tid.x/8 + 2*(tid.y/8) + (uint)gCloudFrameIndex)%5)!=0){
        float4 prior=mul(float4(gCloudCameraPos+rd*max(gCloudBaseAlt*2,4000),1),gCloudPrevViewProj);
        if(prior.w>0 && all(abs(prior.xy)<prior.w*.995)){
            gOutCloudRaw[tid.xy]=float4(0,0,0,-1);
            gOutCloudDebug[tid.xy]=0;
            return;
        }
    }
    float rayLen = tExit - tEnter;
    int maxSteps = clamp(gCloudPrimarySteps, 16, 160);
    float baseStep = rayLen / (float)maxSteps;
    baseStep = clamp(baseStep, 22.0f, 650.0f);

    float3 sunDir = normalize(gCloudSunDir);
    float cosTheta = dot(rd, sunDir);
    float phase = DualLobePhase(cosTheta, gCloudForwardG, gCloudBackG, gCloudSilverLining);

    // Sun transmittance from top of atmosphere to cloud layer height
    float topRadius = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);
    float cloudCenterRadius = PLANET_RADIUS_KM + (gCloudBaseAlt + gCloudTopAlt) * 0.0005f;
    float2 sunTransUv = TransmittanceParamsToUv(cloudCenterRadius, max(sunDir.y, -0.05f), topRadius);
    float3 sunTransAtCloud = gTransmittanceLUT.SampleLevel(gLinearClamp, sunTransUv, 0).rgb;
    float3 directSunColor = gCloudSunColor * sunTransAtCloud;

    // Sky ambient fill (modulated gently by sky SH)
    float3 skyTopAmb = EvalSkyAmbient(float3(0.0f, 1.0f, 0.0f));
    float3 skyHorizonAmb = EvalSkyAmbient(normalize(float3(rd.x, 0.15f, rd.z)));

    float3 lightEnergy = 0.0f;
    float transmittance = 1.0f;

    float lightStepDist = max((gCloudTopAlt - gCloudBaseAlt) * 0.045f, 45.0f);
    float t = tEnter + blueNoise * baseStep;

    int stepsTaken = 0;
    int zeroDensityStreak = 0;
    float densityAccum = 0.0f;
    float selfShadowAccum = 0.0f;
    int litSamples = 0;

    [loop]
    for (int stepIdx = 0; stepIdx < maxSteps && t < tExit; stepIdx++)
    {
        stepsTaken++;
        float stepScale = (gCloudAdaptiveSample != 0) ? (1.0f + saturate((t - tEnter) / 28000.0f) * 1.4f) : 1.0f;
        float dt = baseStep * stepScale;
        if (zeroDensityStreak > 2 && gCloudEmptySpaceSkip != 0)
        {
            dt *= 2.0f; // Empty space skipping stride
        }

        float3 samplePos = gCloudCameraPos + rd * t;
        float mip = clamp((t - tEnter) / 14000.0f, 0.0f, 3.0f);

        float hn;
        float4 weatherTmp;
        float coarseCheck=SampleCloudDensityCoarse(samplePos,gBaseShapeNoise,gWeatherMap,gLinearWrap,hn,weatherTmp);
        if (gCloudEmptySpaceSkip==0 || coarseCheck>0.00015f)
        {
            float hNorm=hn;
            float density=RefineDensity(samplePos,mip,gDetailNoise,gCurlNoise,gLinearWrap,hNorm,coarseCheck);

            if (density > 0.0002f)
            {
                // If we jumped via empty-space skipping, step half back to avoid slicing into cloud edges
                if (zeroDensityStreak > 2 && gCloudEmptySpaceSkip != 0)
                {
                    t -= dt * 0.5f;
                    samplePos = gCloudCameraPos + rd * t;
                    density = SampleCloudDensityFull(samplePos, mip, gBaseShapeNoise, gDetailNoise, gWeatherMap, gCurlNoise, gLinearWrap, hNorm);
                }
                zeroDensityStreak = 0;

                float sigmaE = density * max(gCloudExtinction + gCloudAbsorption, 0.05f);
                float sampleTrans = exp(-sigmaE * dt);

                // Self-shadow optical depth toward sun
                float lightOpticalDepth = MarchLightRay(samplePos, sunDir, lightStepDist);
                float primaryAtten = exp(-lightOpticalDepth * max(gCloudExtinction, 0.1f));

                // Dual-octave multiple scattering approximation (fluffy bright interiors + crisp self-shadow contrast)
                float msOctave1 = exp(-lightOpticalDepth * max(gCloudExtinction, 0.1f) * 0.24f) * 0.62f;
                float msOctave2 = exp(-lightOpticalDepth * max(gCloudExtinction, 0.1f) * 0.045f) * 0.34f;
                float totalLightAtten = lerp(primaryAtten, primaryAtten + (msOctave1 + msOctave2), saturate(gCloudMultiScatter));

                // Beer-Powder sugar-icing edge response
                float powder = 1.0f - exp(-density * 38.0f);
                float powderFactor = lerp(1.0f, clamp(powder * 1.95f, 0.50f, 1.45f), 0.52f);

                // Boost sky indirect bounce on shadowed cloud undersides for natural daytime cumulus whiteness & blue-slate shadows
                float sunElevAmbientBoost = saturate(sunDir.y * 1.6f + 0.25f);
                float3 directScatter = directSunColor * totalLightAtten * phase * powderFactor * gCloudScattering;
                float3 skyFill = lerp(skyHorizonAmb * 0.85f, skyTopAmb * 1.25f, hNorm);
                float3 ambientTerm = skyFill * gCloudAmbient * (1.35f + 1.15f * hNorm) * sunElevAmbientBoost;

                float3 S = (directScatter + ambientTerm) * density;
                // Analytical energy-conserving integration over step (Sebastien Hillaire)
                float3 integ = (S - S * sampleTrans) / max(sigmaE, 1e-5f);
                lightEnergy += transmittance * integ;

                transmittance *= sampleTrans;
                densityAccum += density * dt;
                selfShadowAccum += primaryAtten;
                litSamples++;

                if (transmittance < 0.01f)
                {
                    transmittance = 0.0f;
                    break;
                }
            }
            else
            {
                zeroDensityStreak++;
            }
        }
        else
        {
            zeroDensityStreak++;
        }

        t += dt;
    }

    // Distance atmospheric aerial perspective blending over cloud mass (no double counting!)
    if (transmittance < 0.999f && gAerialPerspective > 0.001f)
    {
        float meanDistKm = clamp((tEnter + rayLen * 0.25f) * 0.001f, 0.0f, 60.0f);
        float2 skyUv = SkyViewDirToUv(rd, sunDir);
        float3 atmoInScatter = gSkyViewLUT.SampleLevel(gLinearClamp, skyUv, 0).rgb;
        float fogAmount = (1.0f - exp(-meanDistKm * 0.018f * gAerialPerspective)) * 0.62f;
        float cloudAlpha = 1.0f - transmittance;
        lightEnergy = lerp(lightEnergy, atmoInScatter * cloudAlpha, saturate(fogAmount));
    }

    gOutCloudRaw[tid.xy] = float4(lightEnergy, transmittance);
    float avgShadow = (litSamples > 0) ? (selfShadowAccum / litSamples) : 1.0f;
    gOutCloudDebug[tid.xy] = float4(
        saturate(densityAccum * 0.025f),
        saturate((float)stepsTaken / (float)maxSteps),
        saturate(dot(lightEnergy, float3(0.2126f, 0.7152f, 0.0722f)) * 0.05f),
        avgShadow);
}
