// Engine C# - Volumetric Fog Volumes (Global, Ground, Local, Height, Layered)
// Adapted from open-source MIT references:
// - EveryRay Rendering Engine (github.com/steaklive/EveryRay-Rendering-Engine) [MIT]: Froxel Volumetric Fog & Wronski/Frostbite scattering integration
// - VolumeFog (github.com/wyzwzz/VolumeFog) [MIT]: Global/Local volumetric media separation & spatial attenuation
// - Godot Engine volumetric_fog.glsl (github.com/godotengine/godot) [MIT]: Continuous local SDF bounds & height falloff
// - godot-volume-fog (github.com/vladyna/godot-volume-fog) [MIT]: Procedural advection & organic density variation

#ifndef FOG_VOLUMES_HLSLI
#define FOG_VOLUMES_HLSLI

struct GpuFogVolume
{
    row_major float4x4 InvWorld;
    float3 WorldCenter;
    float  MaxDistance;
    float3 HalfExtents;
    float  Opacity; // 1.0 - TransparencyPercent / 100.0

    int    Kind;      // 0=Global, 1=Ground, 2=Local, 3=Height, 4=Layered
    int    Shape;     // 0=Box, 1=Sphere, 2=Ellipsoid, 3=Cylinder, 4=Capsule
    int    BlendMode; // 0=Additive, 1=Maximum, 2=Override
    float  Priority;

    float3 AlbedoLinear;
    float  Density;

    float3 EmissiveLinear;
    float  Intensity;

    float  Extinction;
    float  Absorption;
    float  EmissiveIntensity;
    float  Anisotropy;

    float  BaseHeight;
    float  HeightOffset;
    float  LayerThickness;
    float  HeightFalloff;

    float  MinAltitude;
    float  MaxAltitude;
    float  TerrainFollowing;
    float  TerrainReliefInfluence;

    float  EdgeSoftness;
    float  HorizontalFalloff;
    float  VerticalFalloff;
    float  RadialFalloff;

    float  BottomFade;
    float  TopFade;
    int    NoiseEnabled;
    float  NoiseScale;

    float  NoiseStrength;
    float  NoiseContrast;
    float  DetailScale;
    float  DetailStrength;

    float  Turbulence;
    float  NoiseSeed;
    int    AnimEnabled;
    int    MoveMode; // 0=InternalFlow, 1=VolumeDrift, 2=Combined

    float  WindSpeed;
    float  WindDirRad;
    float  VerticalMove;
    float  TurbSpeed;

    float  DetailAnimSpeed;
    float  MoveScale;
    float  TimeScale;
    float  Scattering;

    int    ReceiveSun;
    int    ReceiveSky;
    int    ReceiveObjShadows;
    int    ReceiveCloudShadows;

    int    AffectGodRays;
    float  MultiScatter;
    int    Selected;
    float  FadeDistance;
};

struct FogEvalResult
{
    float  SigmaS;
    float  SigmaA;
    float  SigmaE;
    float3 AlbedoWeighted;
    float3 Emissive;
    float  AnisotropyWeighted;
    float  MultiScatterWeighted;
    float  AffectGodRaysWeight;
    float  SunReceiveWeight;
    float  SkyReceiveWeight;
    float  ObjShadowWeight;
    float  CloudShadowWeight;
    float  RawNoise;
    float  VolumeMaskSum;
    float  OverlapCount;
    float  TerrainFollowMask;
    float  LocalOpticalHint;
};

float3 ComputeVolumeDriftOffset(GpuFogVolume vol, float timeSec)
{
    if (vol.AnimEnabled == 0 || vol.MoveMode == 0 || vol.Kind == 0 || vol.Kind == 3)
    {
        return 0.0f;
    }

    float t = timeSec * max(vol.TimeScale, 0.0f) * max(vol.MoveScale, 0.0f);
    float3 dir = float3(cos(vol.WindDirRad), vol.VerticalMove * 0.20f, sin(vol.WindDirRad));
    float maxRange = max(vol.FadeDistance * 3.0f, 18.0f);
    float dist = sin(t * max(vol.WindSpeed, 0.05f) * 0.12f) * min(maxRange, 26.0f);
    return dir * dist;
}

// Godot-inspired normalized SDF + continuous 3D Domain Warped noise erosion
float EvaluateOrganicSdfDistance(float3 localP, float3 he, int shape, float warpSdf)
{
    float3 q = localP / he;
    if (shape == 0) // Box (Inigo Quilez / Godot volumetric_fog.glsl style normalized round box)
    {
        float3 d = abs(q) - 1.0f;
        float outside = length(max(d, 0.0f));
        float inside = min(max(d.x, max(d.y, d.z)), 0.0f);
        return outside + inside + warpSdf;
    }
    if (shape == 1) // Sphere (radius mapped to min half extent)
    {
        float rad = min(he.x, min(he.y, he.z));
        return (length(localP) / max(rad, 0.25f)) - 1.0f + warpSdf;
    }
    if (shape == 2) // Ellipsoid (independent X/Y/Z radii)
    {
        float k0 = length(q);
        float3 invSq = localP / max(he * he, 0.01f);
        float k1 = max(length(invSq), 1e-4f);
        float approxDist = k0 * (k0 - 1.0f) / (k1 * min(he.x, min(he.y, he.z)));
        return clamp(approxDist, -1.0f, 1.0f) + warpSdf;
    }
    if (shape == 3) // Cylinder (vertical Y axis)
    {
        float2 d = float2(length(q.xz), abs(q.y)) - 1.0f;
        return min(max(d.x, d.y), 0.0f) + length(max(d, 0.0f)) + warpSdf;
    }
    // Capsule (vertical Y axis)
    float rad = min(he.x, he.z);
    float halfSeg = max(he.y - rad, 0.0f);
    float3 closest = float3(localP.x, clamp(abs(localP.y) - halfSeg, 0.0f, 1e6f), localP.z);
    return (length(closest) / max(rad, 0.25f)) - 1.0f + warpSdf;
}

float EvaluateFogVolumeMask(
    float3 worldPos,
    float terrainHeightY,
    float viewDist,
    GpuFogVolume vol,
    Texture3D<float4> baseShapeNoise,
    SamplerState linearWrap,
    float timeSec,
    int noise3DRes,
    out float rawNoiseOut,
    out float terrainMaskOut)
{
    rawNoiseOut = 1.0f;
    terrainMaskOut = 0.0f;

    if (vol.Opacity <= 0.001f || vol.Density <= 1e-6f) return 0.0f;

    float3 drift = ComputeVolumeDriftOffset(vol, timeSec);
    float3 relWorldPos = worldPos - drift;

    // Fast coarse distance cull for local volumes
    float camDist = length(worldPos - vol.WorldCenter);
    if (vol.Kind == 2 && camDist > max(vol.MaxDistance, length(vol.HalfExtents) + 85.0f))
    {
        return 0.0f;
    }

    // Smooth altitude envelope
    if (worldPos.y < vol.MinAltitude - 14.0f || worldPos.y > vol.MaxAltitude + 14.0f)
    {
        return 0.0f;
    }
    float altWindowMask =
        smoothstep(vol.MinAltitude - 8.0f, vol.MinAltitude + 3.0f, worldPos.y) *
        smoothstep(vol.MaxAltitude + 8.0f, vol.MaxAltitude - 3.0f, worldPos.y);
    if (altWindowMask <= 0.001f) return 0.0f;

    float3 localP = mul(float4(relWorldPos, 1.0f), vol.InvWorld).xyz;
    float3 he = max(vol.HalfExtents, float3(0.25f, 0.25f, 0.25f));
    float3 q = localP / he;

    // Expanded AABB bound to accommodate noise edge erosion cleanly
    if (any(abs(q) > 1.15f)) return 0.0f;

    // Pre-sample continuous world-space 3D Domain-Warped Smooth Noise (zero voxel snapping, Nyquist-safe at distance)
    float animActive = (vol.AnimEnabled != 0) ? 1.0f : 0.0f;
    float tMove = timeSec * animActive * max(vol.TimeScale, 0.0f) * max(vol.MoveScale, 0.0f);
    float3 windDir = normalize(float3(cos(vol.WindDirRad), vol.VerticalMove * 0.28f, sin(vol.WindDirRad) + 1e-5f));
    float flowSpeed = (vol.MoveMode != 1) ? vol.WindSpeed : (vol.WindSpeed * 0.22f);
    float3 flowOffset = windDir * (tMove * flowSpeed);
    float3 seedShift = float3(vol.NoiseSeed * 0.137f, vol.NoiseSeed * 0.293f, vol.NoiseSeed * 0.471f);

    // Anisotropic stretch for realistic horizontal ground fog sheets vs compact local pockets
    float3 stretchScale = (vol.Kind == 1 || vol.Kind == 3 || vol.Kind == 4)
        ? float3(0.55f, 1.35f, 0.55f)
        : float3(0.85f, 1.05f, 0.85f);

    float baseFreq = max(vol.NoiseScale, 0.0005f);
    float3 animatedWorld = worldPos - flowOffset + seedShift;
    float3 baseSamplePos = animatedWorld * stretchScale * baseFreq;

    // Band-limit high-frequency octaves cleanly against froxel & 64^3/128^3 resolution to eliminate Nyquist squares
    float distDetailAtten = saturate(1.0f - viewDist / 135.0f);
    float resFactor = (noise3DRes <= 64) ? 0.65f : 1.0f;
    float filterTap = ((noise3DRes <= 64) ? (1.0f / 64.0f) : (1.0f / 128.0f)) * (1.0f + viewDist * 0.012f);

    float fbm = 0.58f;
    float det = 0.5f;
    float warpAmt = 0.0f;
    if (vol.NoiseEnabled != 0)
    {
        // Step 1: Continuous 3D Domain Warp field (smooth low-frequency Perlin-Worley .r + filtered .g)
        float3 warpCoord = baseSamplePos * 0.38f - windDir * (tMove * 0.014f * max(vol.TurbSpeed, 0.2f));
        float3 warpVec = baseShapeNoise.SampleLevel(linearWrap, warpCoord, 0).rgb * 2.0f - 1.0f;
        float warpScale = (0.14f + saturate(vol.Turbulence) * 0.22f);

        // Step 2: Band-limited dual-tap trilinear Perlin-FBM (avoids bubbly Worley aliasing on coarse froxels)
        float3 uvwMain = baseSamplePos + warpVec * warpScale;
        float4 nA = baseShapeNoise.SampleLevel(linearWrap, uvwMain + float3(filterTap, 0.0f, 0.0f), 0);
        float4 nB = baseShapeNoise.SampleLevel(linearWrap, uvwMain - float3(filterTap, 0.0f, 0.0f), 0);
        float4 nLow = 0.5f * (nA + nB);

        float3 uvwMid = baseSamplePos * 1.75f + warpVec * (warpScale * 0.55f) + float3(0.31f, 0.17f, 0.53f);
        float4 nMid = baseShapeNoise.SampleLevel(linearWrap, uvwMid, 0);

        // Favor smooth .r (Perlin-Worley) and gently blend .g; suppress high-freq cellular .b/.a at distance
        float lowFbm = nLow.r * 0.72f + nLow.g * 0.28f;
        float midFbm = nMid.r * 0.65f + nMid.g * 0.35f;
        fbm = lerp(lowFbm, lowFbm * 0.66f + midFbm * 0.34f, 0.48f * resFactor);

        // Step 3: Distance-attenuated soft fine wisps (smoothly fades before froxel Nyquist limit)
        float detWeight = saturate(vol.DetailStrength) * distDetailAtten * resFactor * 0.55f;
        if (detWeight > 0.005f)
        {
            float3 detCoord = (worldPos - flowOffset * max(vol.DetailAnimSpeed, 0.35f) + seedShift * 1.9f) * min(max(vol.DetailScale, 0.002f), 0.12f);
            float d0 = baseShapeNoise.SampleLevel(linearWrap, detCoord + warpVec * 0.07f, 0).r;
            float d1 = baseShapeNoise.SampleLevel(linearWrap, detCoord + warpVec * 0.07f + float3(0.0f, filterTap, filterTap), 0).g;
            det = 0.65f * d0 + 0.35f * d1;
            fbm = lerp(fbm, fbm * 0.76f + det * 0.28f, detWeight);
        }

        warpAmt = (fbm - 0.5f);
    }

    // Smooth boundary erosion directly on the SDF distance (eliminates hard geometric boxes/spheres/cylinders)
    float softEdge = clamp(max(vol.EdgeSoftness, max(max(vol.HorizontalFalloff, vol.VerticalFalloff), vol.RadialFalloff)), 0.06f, 0.98f);
    float sdfErosion = warpAmt * softEdge * (vol.NoiseEnabled != 0 ? (0.48f * saturate(vol.NoiseStrength + 0.35f)) : 0.0f);
    float sdfDist = EvaluateOrganicSdfDistance(localP, he, vol.Shape, sdfErosion);

    // Axis-aware fade width: gentle smoothstep cubic-like falloff across entire edge margin
    float edgeBand = (vol.Shape == 0)
        ? clamp(max(vol.HorizontalFalloff, vol.EdgeSoftness) * 0.85f, 0.10f, 0.98f)
        : clamp(softEdge * 0.90f, 0.12f, 0.98f);

    float shapeMask = smoothstep(0.02f, -edgeBand, sdfDist);
    // Double-smooth curve creates dense organic core with whispering wispy fade at outer envelope
    shapeMask = shapeMask * shapeMask * (3.0f - 2.0f * shapeMask);
    if (shapeMask <= 0.0004f) return 0.0f;

    // Independent horizontal & vertical containment fades for Box/Cylinder/Ellipsoid
    float hFadeWidth = clamp(max(vol.HorizontalFalloff, vol.EdgeSoftness * 0.65f), 0.04f, 0.95f);
    float vFadeWidth = clamp(max(vol.VerticalFalloff, vol.EdgeSoftness * 0.65f), 0.04f, 0.95f);
    float hContain = smoothstep(1.04f, 1.04f - hFadeWidth, max(abs(q.x), abs(q.z)));
    float vContain = smoothstep(1.04f, 1.04f - vFadeWidth, abs(q.y));
    shapeMask *= hContain * vContain;

    // Directional Bottom & Top Fade inside normalized vertical extent [0..1]
    float y01 = saturate((localP.y + he.y) / (2.0f * he.y));
    float bottomMask = (vol.BottomFade > 0.005f) ? smoothstep(0.0f, clamp(vol.BottomFade, 0.01f, 0.95f), y01) : 1.0f;
    float topMask = (vol.TopFade > 0.005f) ? smoothstep(1.0f, 1.0f - clamp(vol.TopFade, 0.01f, 0.95f), y01) : 1.0f;
    shapeMask *= bottomMask * topMask * altWindowMask;

    // Terrain Following & Irregular Ground Fog Top Profile (no flat slab horizon line!)
    if (vol.TerrainFollowing > 0.5f || vol.Kind == 1 || vol.Kind == 3 || vol.Kind == 4)
    {
        float heightJitter = (vol.NoiseEnabled != 0) ? (warpAmt * 0.55f * max(vol.LayerThickness, 1.5f)) : 0.0f;
        float relGround = worldPos.y - (terrainHeightY + vol.BaseHeight + vol.HeightOffset);
        float hAbove = max(relGround, 0.0f);
        float belowCutoff = smoothstep(-1.2f, 0.25f, relGround);
        float effHeightFalloff = max(vol.HeightFalloff, 0.002f) * (1.0f - clamp(warpAmt * 0.35f, -0.35f, 0.35f));
        float expFall = exp(-hAbove * effHeightFalloff);

        float perturbedThickness = max(vol.LayerThickness + heightJitter, 0.6f);
        float layerCap = (vol.LayerThickness > 0.1f && (vol.Kind == 1 || vol.Kind == 4))
            ? (1.0f - smoothstep(perturbedThickness * 0.32f, perturbedThickness, hAbove))
            : 1.0f;

        float tMask = lerp(1.0f, belowCutoff * expFall * layerCap, saturate(vol.TerrainReliefInfluence));
        shapeMask *= tMask;
        terrainMaskOut = tMask;
    }

    if (shapeMask <= 0.0004f) return 0.0f;

    // Density sculpting with contrast & wispy clearings (like early morning field mist)
    if (vol.NoiseEnabled != 0 && vol.NoiseStrength > 0.001f)
    {
        float contrasted = saturate(pow(saturate(fbm * 1.18f), max(vol.NoiseContrast, 0.25f)));
        // Erode wispy low-density pockets near outer edges while preserving rich interior tendrils
        float wispErosion = smoothstep(0.08f, 0.88f, contrasted + shapeMask * 0.32f - 0.15f);
        float mod = lerp(1.0f, lerp(0.12f, 1.48f, wispErosion), saturate(vol.NoiseStrength));
        rawNoiseOut = contrasted;
        shapeMask *= mod;
    }

    return saturate(shapeMask);
}

FogEvalResult EvaluateAllFogVolumes(
    float3 worldPos,
    float terrainHeightY,
    float viewDist,
    StructuredBuffer<GpuFogVolume> volumes,
    int volumeCount,
    Texture3D<float4> baseShapeNoise,
    SamplerState linearWrap,
    float timeSec,
    int noise3DRes)
{
    FogEvalResult acc;
    acc.SigmaS = 0.0f;
    acc.SigmaA = 0.0f;
    acc.SigmaE = 0.0f;
    acc.AlbedoWeighted = 0.0f;
    acc.Emissive = 0.0f;
    acc.AnisotropyWeighted = 0.0f;
    acc.MultiScatterWeighted = 0.0f;
    acc.AffectGodRaysWeight = 0.0f;
    acc.SunReceiveWeight = 0.0f;
    acc.SkyReceiveWeight = 0.0f;
    acc.ObjShadowWeight = 0.0f;
    acc.CloudShadowWeight = 0.0f;
    acc.RawNoise = 0.0f;
    acc.VolumeMaskSum = 0.0f;
    acc.OverlapCount = 0.0f;
    acc.TerrainFollowMask = 0.0f;
    acc.LocalOpticalHint = 0.0f;

    float totalWeight = 0.0f;
    float bestOverridePriority = -1e6f;
    bool hasOverride = false;

    int count = min(volumeCount, 64);
    [loop]
    for (int i = 0; i < count; i++)
    {
        GpuFogVolume v = volumes[i];
        if (viewDist > v.MaxDistance) continue;

        float distFade = 1.0f - smoothstep(v.MaxDistance * 0.72f, v.MaxDistance, viewDist);
        float rn, tm;
        float mask = EvaluateFogVolumeMask(worldPos, terrainHeightY, viewDist, v, baseShapeNoise, linearWrap, timeSec, noise3DRes, rn, tm) * distFade;
        if (mask <= 0.0002f) continue;

        acc.OverlapCount += 1.0f;
        acc.VolumeMaskSum += mask;
        acc.TerrainFollowMask = max(acc.TerrainFollowMask, tm * mask);
        acc.RawNoise = max(acc.RawNoise, rn * mask);

        float volDens = v.Density * v.Opacity * mask;
        float s = volDens * max(v.Scattering, 0.0f) * max(v.Intensity, 0.0f);
        float a = volDens * max(v.Absorption, 0.0f);
        float e = (s + a) * max(v.Extinction, 0.01f);
        float3 em = v.EmissiveLinear * max(v.EmissiveIntensity, 0.0f) * volDens;
        float optHint = volDens * clamp(min(v.HalfExtents.y, 12.0f), 1.0f, 12.0f);

        if (v.BlendMode == 2) // Override by Priority
        {
            if (!hasOverride || v.Priority >= bestOverridePriority)
            {
                hasOverride = true;
                bestOverridePriority = v.Priority;
                acc.SigmaS = s;
                acc.SigmaA = a;
                acc.SigmaE = e;
                acc.Emissive = em;
                acc.AlbedoWeighted = v.AlbedoLinear * s;
                acc.AnisotropyWeighted = v.Anisotropy * s;
                acc.MultiScatterWeighted = v.MultiScatter * s;
                acc.AffectGodRaysWeight = (float)v.AffectGodRays * s;
                acc.SunReceiveWeight = (float)v.ReceiveSun * s;
                acc.SkyReceiveWeight = (float)v.ReceiveSky * s;
                acc.ObjShadowWeight = (float)v.ReceiveObjShadows * s;
                acc.CloudShadowWeight = (float)v.ReceiveCloudShadows * s;
                acc.LocalOpticalHint = optHint;
                totalWeight = s;
            }
            continue;
        }

        if (hasOverride) continue;

        if (v.BlendMode == 1) // Maximum
        {
            if (s > acc.SigmaS)
            {
                acc.SigmaS = s;
                acc.SigmaA = max(acc.SigmaA, a);
                acc.SigmaE = max(acc.SigmaE, e);
                acc.Emissive = max(acc.Emissive, em);
                acc.AlbedoWeighted = v.AlbedoLinear * s;
                acc.AnisotropyWeighted = v.Anisotropy * s;
                acc.MultiScatterWeighted = v.MultiScatter * s;
                acc.AffectGodRaysWeight = (float)v.AffectGodRays * s;
                acc.SunReceiveWeight = (float)v.ReceiveSun * s;
                acc.SkyReceiveWeight = (float)v.ReceiveSky * s;
                acc.ObjShadowWeight = (float)v.ReceiveObjShadows * s;
                acc.CloudShadowWeight = (float)v.ReceiveCloudShadows * s;
                acc.LocalOpticalHint = optHint;
                totalWeight = s;
            }
        }
        else // Physical Additive Participating Media Sum
        {
            acc.SigmaS += s;
            acc.SigmaA += a;
            acc.SigmaE += e;
            acc.Emissive += em;
            acc.AlbedoWeighted += v.AlbedoLinear * s;
            acc.AnisotropyWeighted += v.Anisotropy * s;
            acc.MultiScatterWeighted += v.MultiScatter * s;
            acc.AffectGodRaysWeight += (float)v.AffectGodRays * s;
            acc.SunReceiveWeight += (float)v.ReceiveSun * s;
            acc.SkyReceiveWeight += (float)v.ReceiveSky * s;
            acc.ObjShadowWeight += (float)v.ReceiveObjShadows * s;
            acc.CloudShadowWeight += (float)v.ReceiveCloudShadows * s;
            acc.LocalOpticalHint += optHint;
            totalWeight += s;
        }
    }

    if (totalWeight > 1e-6f)
    {
        float invW = 1.0f / totalWeight;
        acc.AlbedoWeighted *= invW;
        acc.AnisotropyWeighted *= invW;
        acc.MultiScatterWeighted *= invW;
        acc.AffectGodRaysWeight *= invW;
        acc.SunReceiveWeight *= invW;
        acc.SkyReceiveWeight *= invW;
        acc.ObjShadowWeight *= invW;
        acc.CloudShadowWeight *= invW;
    }

    return acc;
}

#endif
