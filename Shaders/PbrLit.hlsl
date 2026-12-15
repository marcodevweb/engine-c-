// Engine C# - Physically Based Rendering + Cascaded Shadow Maps + Sky IBL + Probes + Lightmaps + SSGI + 14 Debug Views

#include "AtmosphereCommon.hlsli"

struct ProbeGpuItem
{
    float4 PositionAndRadius; // xyz = pos, w = radius
    float4 Sh[9];
};

cbuffer LitFrameCB : register(b0)
{
    row_major float4x4 gViewProj;
    row_major float4x4 gView;
    row_major float4x4 gProj;
    row_major float4x4 gInvProj;
    row_major float4x4 gCascadeViewProj[4];
    float4 gCascadeSplits; // camera-space far distances for 4 cascades
    float3 gCameraPos;
    float  gTime;
    float3 gLitSunDirToSky;
    int    gSunEnabled;
    float3 gSunColorIntensity; // linear sun illuminance (1 unit = 1000 lux)
    int    gCastShadows;
    float  gShadowBias;
    float  gNormalBias;
    float  gShadowStrength;
    float  gShadowSoftness;
    float  gShadowDistance;
    int    gCascadeCount;
    int    gShadowFilter; // 0=PCF, 1=PCSS
    int    gLightingMode; // 0=Realtime, 1=Baked, 2=Mixed
    int    gGiMode;       // 0=Off, 1=SkyIrradiance, 2=BakedProbes, 3=SSGI, 4=Hybrid
    int    gDebugView;    // 0..13
    int    gProbeCount;
    int    gHasLightmap;
    float2 gViewportSize;
    float  gIndirectIntensity;
    float  gSkyIrradianceIntensity;
    float  gSsgiIntensity;
    float  gSsgiDistance;
    float  gBounceIntensity;
    int    gAtmoEnabled;
    float  gCloudShadowDist;
    float  gCloudCoverage;
    float  gCloudShadowIntensity;
    int    gTerrainBrushHitValid;
    float3 gTerrainBrushWorldPos;
    float  gTerrainBrushRadius;
    float4 gTerrainWorldRectXZ;      // minX, minZ, maxX, maxZ
    float4 gTerrainDirtyWorldRectXZ; // minX, minZ, maxX, maxZ
    float2 gTerrainHeightRange;      // minY, maxY
    int    gHasPaintedPbrLayer;
    float  gLayer1BaseColorStrength;
    float3 gLayer1Tint;
    float  gLayer1RoughnessScale;
    float  gLayer1Metallic;
    float  gLayer1AoStrength;
    float  gLayer1NormalStrength;
    float  gLayer1HeightStrength;
    float  gLayer1ParallaxStrength;
    float  gLayer1PhysicalSizeMeters;
    float  gLayer1ScaleX;
    float  gLayer1ScaleY;
    float  gLayer1RotationRad;
    float  gLayer1OffsetX;
    float  gLayer1OffsetY;
    int    gLayer1TriplanarEnabled;
    float  gLayer1TriplanarSharpness;
    int    gLayer1AntiTilingEnabled;
    float  gLayer1AntiTilingIntensity;
    float  gLayer1StochasticBlend;
    int    gLayer1RandomRotation;
    int    gLayer1MacroEnabled;
    float  gLayer1MacroStrength;
    float  gLayer1MacroScaleMeters;
    float  gLayer1MicroStrength;
    int    gLayer1PomSamples;
    float  gLayer1PomMaxDistMeters;
    float  gLayer1Saturation;
    float  gLayer1Contrast;
    float  gLayer1MicroScaleMeters;
    float  gLayer1MediumScaleMeters;
    float  gLayer1MicroMaxDist;
    float  gLayer1NearFadeEnd;
    float  gLayer1MediumFadeEnd;
    float  gLayer1DetailNormalStrength;
    float  gLayer1ContrastPreservation;
    float  gLayer1DomainWarpStrength;
    float  gLayer1SlopeVariation;
    float  gLayer1MipBias;
    int    gLayer1AnisotropicLevel;
    int    gLayer1PomSelfShadow;
    float  gLayer1MacroMaterialStrength;
    float  gLayer1MacroColorContrast;
    float  gLayer1MacroNormalStrength;
    float  gLayer1SedimentVariation;
    float  gLayer1ErosionVariation;
    float  gLayer1MediumDetailStrength;
    float  gLayer1DistContrastPreservation;
    float  gLayer1RoughnessMin;
    float  gLayer1RoughnessMax;
    float  gLayer1SpecularStrength;
    float  gLayer1NormalVariance;
    float  gLayer1MaterialLodBias;
    float  gLayer1MesoNormalMaxDist;
    float  gLayer1MesoAlbedoAmplitude;
    float  gLayer1RegionalAlbedoAmplitude;
    float3 gLayer1MaterialMeanBaseColor;
    float  gLayer1PhysicalTextureSize;
    float3 gLayer1MaterialBaseColorStdDev;
    float  gLayer1TextureResolutionWidth;
    float  gLayer1TextureResolutionHeight;
    int    gLayer1MaterialSeed;
    int    gLayer1MaterialCategory;
    int    gLayer1MaterialFlags;
    float  gLayer1HeightBlendStrength;
    float  gLayer1MultiLayerStrength;
    float  gLayer1SlopeDistributionStrength;
    float  gLayer1AltitudeDistributionStrength;
    int    gLayer1AntiTilingQuality;
    int    gLayer1PomQuality;
    float4 gLampLeft, gLampRight, gBeam;
};

// Derived Layer1 parameters (mapped onto the C# LitFrameCbData layout)
#define gLayer1Enabled            ((float)gHasPaintedPbrLayer)
#define gLayer1Tiling             max(gLayer1PhysicalSizeMeters, 0.05f)
#define gLayer1UvOffset           float2(gLayer1OffsetX, gLayer1OffsetY)
#define gLayer1RoughnessMult      gLayer1RoughnessScale
#define gLayer1HeightContrast     gLayer1HeightStrength
#define gLayer1DisplacementScale  gLayer1ParallaxStrength
#define gLayer1PomEnabled         (gLayer1PomSamples > 0 ? 1.0f : 0.0f)
#define gLayer1PomSteps           ((float)gLayer1PomSamples)
#define gLayer1PomMaxDist         gLayer1PomMaxDistMeters
#define gLayer1SlopeStart         0.25f
#define gLayer1SlopeEnd           0.65f
#define gLayer1UvJitter           (gLayer1RandomRotation != 0 ? 0.35f * gLayer1AntiTilingIntensity : 0.0f)
#define gLayer1MacroVariation     (gLayer1MacroEnabled != 0 ? gLayer1MacroStrength : 0.0f)
#define gLayer1MacroScale         gLayer1MacroScaleMeters
#define gLayer1MicroVariation     gLayer1MicroStrength
#define gLayer1MicroScale         4.0f
#define gLayer1NoiseEdgeBlend     0.45f

cbuffer LitObjectCB : register(b1)
{
    row_major float4x4 gWorld;
    float3 gBaseColor;
    float  gMetallic;
    float  gRoughness;
    float  gAoFactor;
    float  gTileSizeMeters;
    float  gLineIntensity;
    float3 gEmissiveColor;
    int    gIsCheckerboard;
    float3 gCheckerPrimary;
    int    gIsStatic;
    float3 gCheckerSecondary;
    int    gCastObjectShadows;
    float4 gLightmapScaleOffset; // xy = scale, zw = offset
    int    gIsTerrainChunk;
    int    gTerrainChunkX;
    int    gTerrainChunkZ;
    int    gTerrainChunkLod;
    int    gTriplanarCheckerboard;
    int    gUseSharedPbrMaterial;
    int    gObjectMaterialMode;
    float  gWorldScaleSign;
    float4 gNormalMatrixRow0;
    float4 gNormalMatrixRow1;
    float4 gNormalMatrixRow2;
    int    gObjectHasMetallicMap;
    int    gObjectNormalFlipY;
    float  gObjectNormalStrength;
    float  gObjectUvScale;
    float4 plants[512];
};

cbuffer TerrainLayersCB : register(b3)
{
    float4 gLayerParamsA[5]; // x=PhysicalScaleMeters, y=NormalStrength, z=RoughnessScale, w=HeightInfluence
    float4 gLayerParamsB[5]; // x=SlopeMinDeg, y=SlopeMaxDeg, z=AltitudeMinM, w=AltitudeMaxM
    float4 gLayerParamsC[5]; // x=CurvatureInfluence, y=RegionalVariationStrength, z=ManualPaintPriority, w=Intensity
    int4   gLayerFlags[5];   // x=Bitmask(1=Enabled,2=Auto,4=AntiTiling,8=Triplanar,16=Directional,32=NormalGL,64=HasTex), y=AntiQuality, z=Priority, w=Seed
    float4 gGlobalBlendParams; // x=HeightBlendWidth, y=HeightInfluence, z=ManualPaintPriority, w=DistanceCullingMeters
    float4 gGlobalScaleParams; // x=MinLayerContribution, y=MesoScaleMeters, z=MacroScaleMeters, w=ActiveLayerCount
    int4   gGlobalLayerFlags;  // x=MultiLayerIndependentEnabled, y=CurvatureMapEnabled, z=CurvatureTexSize, w=Reserved
    float4 gAutoLandscapeParams; // x=Slope transition width in degrees, y=world-space regional noise scale
};

Texture2DArray<float>        gShadowCascades   : register(t0);
Texture2D<float>             gAoTex            : register(t1);
Texture2D<float4>            gSkyViewLUT       : register(t2);
Texture2D<float4>            gTransmittanceLUT : register(t3);
StructuredBuffer<float4>     gSkySH            : register(t4);
Texture2D<float4>            gLightmapAtlas    : register(t5);
StructuredBuffer<ProbeGpuItem> gProbes         : register(t6);
Texture2D<float4>            gPrevHdrColor     : register(t7);
Texture2D<float>             gPrepassDepth     : register(t8);
Texture2D<float>             gCloudShadowMap   : register(t9);
Texture2D<float4>            gTerrainWeightMap : register(t10);
Texture2D<float4>            gLayer1Albedo     : register(t11);
Texture2D<float4>            gLayer1Normal     : register(t12);
Texture2D<float4>            gLayer1PackedRaoH : register(t13);
Texture2D<float4>            gLayer1PackedMetalCoat : register(t14);
Texture2D<float4>            gLayer1ClearCoatRough : register(t15);
Texture2D<float4>            gLayer1Emissive : register(t16);
Texture2D<float4>            gLayer1MesoModulation : register(t17);
Texture2D<float4>            gLayer1RegionalModulation : register(t18);
Texture2D<float4>            gLayer1MacroModulation : register(t19);
Texture2D<float4>            gLayer1MesoNormal : register(t20);
Texture2D<float4>            gTerrainSec1Albedo     : register(t21);
Texture2D<float4>            gTerrainSec1Normal     : register(t22);
Texture2D<float4>            gTerrainSec1PackedRaoH : register(t23);
Texture2D<float4>            gTerrainSec2Albedo     : register(t24);
Texture2D<float4>            gTerrainSec2Normal     : register(t25);
Texture2D<float4>            gTerrainSec2PackedRaoH : register(t26);
Texture2D<float4>            gTerrainSec3Albedo     : register(t27);
Texture2D<float4>            gTerrainSec3Normal     : register(t28);
Texture2D<float4>            gTerrainSec3PackedRaoH : register(t29);
Texture2D<float4>            gTerrainSec4Albedo     : register(t30);
Texture2D<float4>            gTerrainSec4Normal     : register(t31);
Texture2D<float4>            gTerrainSec4PackedRaoH : register(t32);
Texture2D<float4>            gTerrainCurvatureMap   : register(t33);

SamplerState           gLinearClamp      : register(s0);
SamplerComparisonState gShadowCmpSampler : register(s1);
SamplerState           gPointClamp       : register(s2);
SamplerState           gAniso2           : register(s3);
SamplerState           gAniso4           : register(s4);
SamplerState           gAniso8           : register(s5);
SamplerState           gAniso16          : register(s6);
#define gMaterialAnisoWrap gAniso8

float2 TerrainHash2(float2 p)
{
    return frac(sin(float2(dot(p, float2(127.1f, 311.7f)), dot(p, float2(269.5f, 183.3f)))) * 43758.5453f);
}

float TerrainHash1(float2 p)
{
    return frac(sin(dot(p, float2(127.1f, 311.7f))) * 43758.5453f);
}

float TerrainValueNoise2D(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0f - 2.0f * f);
    float a = TerrainHash1(i);
    float b = TerrainHash1(i + float2(1.0f, 0.0f));
    float c = TerrainHash1(i + float2(0.0f, 1.0f));
    float d = TerrainHash1(i + float2(1.0f, 1.0f));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// Analytical 2D value noise + exact cubic Hermite derivatives: float3(val, dval/dx, dval/dz)
float3 TerrainValueNoise2DGrad(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0f - 2.0f * f);
    float2 du = 6.0f * f * (1.0f - f);
    float a = TerrainHash1(i);
    float b = TerrainHash1(i + float2(1.0f, 0.0f));
    float c = TerrainHash1(i + float2(0.0f, 1.0f));
    float d = TerrainHash1(i + float2(1.0f, 1.0f));
    float k0 = a;
    float k1 = b - a;
    float k2 = c - a;
    float k3 = a - b - c + d;
    float val = k0 + k1 * u.x + k2 * u.y + k3 * u.x * u.y;
    float2 grad = du * float2(k1 + k3 * u.y, k2 + k3 * u.x);
    return float3(val, grad);
}

// Compact 2-octave FBM with exact analytical gradient: float3(h, dh/dx, dh/dz)
float3 WorldFbmGrad2(float2 p)
{
    const float2x2 rotM = float2x2(1.6f, -1.2f, 1.2f, 1.6f);
    float3 n0 = TerrainValueNoise2DGrad(p);
    float2 q = mul(rotM, p) + float2(1.7f, 9.2f);
    float3 n1 = TerrainValueNoise2DGrad(q);
    float h = 0.55f * n0.x + 0.275f * n1.x;
    float2 g1 = mul(transpose(rotM), n1.yz);
    float2 grad = 0.55f * n0.yz + 0.275f * g1;
    return float3(h, grad);
}

float WorldFbmWarped(float2 p, float warpStrength)
{
    float2 warp = float2(
        TerrainValueNoise2D(p * 0.45f + float2(3.1f, 7.4f)) - 0.5f,
        TerrainValueNoise2D(p * 0.45f + float2(9.2f, 2.8f)) - 0.5f
    ) * (warpStrength * 2.2f);
    float2 q = p + warp;
    float sum = 0.0f;
    float amp = 0.5f;
    [unroll]
    for (int i = 0; i < 3; ++i)
    {
        sum += amp * TerrainValueNoise2D(q);
        q = mul(float2x2(1.6f, -1.2f, 1.2f, 1.6f), q) + float2(1.7f, 9.2f);
        amp *= 0.5f;
    }
    return sum; // ~[0..0.875] normalized near 0.44
}

float3 BlendRNM(float3 n1, float3 n2)
{
    float3 t = n1 + float3(0.0f, 0.0f, 1.0f);
    float3 u = n2 * float3(-1.0f, -1.0f, 1.0f);
    return normalize(t * dot(t, u) - u * t.z);
}

float4 SampleTerrainAnisoGrad(Texture2D<float4> tex, float2 uv, float2 ddxUv, float2 ddyUv)
{
    float biasScale = exp2(clamp(gLayer1MipBias, -1.0f, 1.0f));
    float2 dx = ddxUv * biasScale;
    float2 dy = ddyUv * biasScale;
    if (gLayer1AnisotropicLevel >= 16) return tex.SampleGrad(gAniso16, uv, dx, dy);
    if (gLayer1AnisotropicLevel >= 8)  return tex.SampleGrad(gAniso8, uv, dx, dy);
    if (gLayer1AnisotropicLevel >= 4)  return tex.SampleGrad(gAniso4, uv, dx, dy);
    return tex.SampleGrad(gAniso2, uv, dx, dy);
}

float2 Rotate2D(float2 v, float c, float s)
{
    return float2(v.x * c - v.y * s, v.x * s + v.y * c);
}

float3 DecodeBc5Normal(float4 sampled)
{
    float2 xy = sampled.xy * 2.0f - 1.0f;
    float z = sqrt(saturate(1.0f - dot(xy, xy)));
    return float3(xy, z);
}

float WorldRidgedFbm(float2 p)
{
    float sum = 0.0f;
    float amp = 0.55f;
    [unroll]
    for (int i = 0; i < 3; ++i)
    {
        float n = 1.0f - abs(TerrainValueNoise2D(p) * 2.0f - 1.0f);
        sum += amp * (n * n);
        p = mul(float2x2(1.65f, -1.15f, 1.15f, 1.65f), p) + float2(4.3f, 7.1f);
        amp *= 0.48f;
    }
    return saturate(sum * 0.85f);
}

float WorldCellular2D(float2 p)
{
    float2 n = floor(p);
    float2 f = frac(p);
    float minD = 1.5f;
    [unroll]
    for (int j = -1; j <= 1; ++j)
    {
        [unroll]
        for (int i = -1; i <= 1; ++i)
        {
            float2 g = float2((float)i, (float)j);
            float2 o = TerrainHash2(n + g);
            float2 r = g + (0.15f + 0.7f * o) - f;
            minD = min(minD, dot(r, r));
        }
    }
    return sqrt(minD);
}

#include "PbrMaterialSampling.hlsli"
#include "PbrMultiscale.hlsli"
#include "PbrStochasticSampling.hlsli"
#include "TerrainMaterialDistribution.hlsli"

void SampleIndependentSecondaryTerrainLayer(
    Texture2D<float4> texAlb,
    Texture2D<float4> texNrm,
    Texture2D<float4> texRaoH,
    float2 worldXZ,
    float2 worldXZ_dx,
    float2 worldXZ_dy,
    float3 worldPos,
    float3 geomN,
    float3 T_world,
    float3 B_world,
    float2 triUvX, float2 triDxX, float2 triDyX, float triSignX,
    float2 triUvZ, float2 triDxZ, float2 triDyZ, float triSignZ,
    float slope01,
    float camDist,
    float4 paramsA,
    int4 flags,
    out float3 outAlb,
    out float3 outWorldN,
    out float3 outRaoH)
{
    float scaleM = max(paramsA.x, 0.1f);
    float2 uv = worldXZ / scaleM;
    float2 ddxUv = worldXZ_dx / scaleM;
    float2 ddyUv = worldXZ_dy / scaleM;
    bool allowRot = (flags.x & 16) == 0;
    bool normalGL = (flags.x & 32) != 0;
    int tier = ((flags.x & 4) != 0 && camDist < 180.0f) ? flags.y : 0;
    if (camDist > 90.0f && tier > 1) tier = 1;

    float3 nTS;
    SampleLayerHexStochasticPBR(
        texAlb, texNrm, texRaoH, uv, ddxUv, ddyUv,
        gLayer1ContrastPreservation, allowRot, tier, flags.w, normalGL,
        outAlb, nTS, outRaoH);

    // Transform tangent-space normal into common World Space first
    float3 tN = float3(nTS.x * paramsA.y, nTS.y * paramsA.y, max(nTS.z, 0.1f));
    outWorldN = normalize(T_world * tN.x + B_world * tN.y + geomN * tN.z);

    // Selective side-wall triplanar projection for steep rock outcrops (combines in world space!)
    if ((flags.x & 8) != 0 && slope01 > 0.22f && camDist < 260.0f)
    {
        float triFactor = smoothstep(0.22f, 0.56f, slope01);
        float xzScale = max(gLayer1PhysicalTextureSize / scaleM, 0.1f);
        float2 uvX = triUvX * xzScale;
        float2 dxX = triDxX * xzScale;
        float2 dyX = triDyX * xzScale;
        float2 uvZ = triUvZ * xzScale;
        float2 dxZ = triDxZ * xzScale;
        float2 dyZ = triDyZ * xzScale;

        float3 blendW = pow(abs(geomN), 4.0f);
        float sideSum = max(blendW.x + blendW.z, 1e-4f);
        float wx = blendW.x / sideSum;
        float wz = blendW.z / sideSum;

        float3 albSide = SampleTerrainAnisoGrad(texAlb, uvX, dxX, dyX).rgb * wx +
                         SampleTerrainAnisoGrad(texAlb, uvZ, dxZ, dyZ).rgb * wz;
        float3 raoSide = SampleTerrainAnisoGrad(texRaoH, uvX, dxX, dyX).rgb * wx +
                         SampleTerrainAnisoGrad(texRaoH, uvZ, dxZ, dyZ).rgb * wz;
        float3 nX = DecodeBc5Normal(SampleTerrainAnisoGrad(texNrm, uvX, dxX, dyX));
        float3 nZ = DecodeBc5Normal(SampleTerrainAnisoGrad(texNrm, uvZ, dxZ, dyZ));
        if (normalGL) { nX.y = -nX.y; nZ.y = -nZ.y; }
        nX.xy *= paramsA.y; nZ.xy *= paramsA.y;
        float3 wNX = normalize(float3(triSignX * nX.z, nX.y, -triSignX * nX.x));
        float3 wNZ = normalize(float3(triSignZ * nZ.x, nZ.y, triSignZ * nZ.z));
        float3 wNSide = normalize(wNX * wx + wNZ * wz);

        outAlb = lerp(outAlb, albSide, triFactor);
        outRaoH = lerp(outRaoH, raoSide, triFactor);
        outWorldN = normalize(lerp(outWorldN, wNSide, triFactor));
    }

    outRaoH.r = clamp(outRaoH.r * paramsA.z, 0.06f, 1.0f);
}



float SampleMaterialHeightForPOM(float2 uv, float2 dx, float2 dy)
{
    if (gLayer1AntiTilingEnabled > 0.5f && gLayer1StochasticBlend > 0.01f)
        return SampleHexStochasticHeight(uv, dx, dy, gLayer1ContrastPreservation, gLayer1RandomRotation != 0);
    return SampleTerrainAnisoGrad(gLayer1PackedRaoH, uv, dx, dy).b;
}

float2 ComputeAdaptivePOM(
    float2 baseUv,
    float2 ddxUv,
    float2 ddyUv,
    float3 viewDirTS,
    float3 lightDirTS,
    float camDist,
    float visibility,
    out float outDepth,
    out float outSelfShadow)
{
    outDepth = 0.0f;
    outSelfShadow = 1.0f;

    float fade = 1.0f - smoothstep(gLayer1PomMaxDistMeters * 0.65f, gLayer1PomMaxDistMeters, camDist);
    float heightScale = gLayer1ParallaxStrength * fade * saturate(visibility);
    int pomCap = (gLayer1PomQuality <= 0) ? 0 : (gLayer1PomQuality == 1 ? 12 : (gLayer1PomQuality == 2 ? 24 : gLayer1PomSamples));
    int effectiveSamples = min(gLayer1PomSamples, pomCap);
    if (heightScale <= 0.0005f || effectiveSamples <= 0)
        return baseUv;

    float minSteps = max(6.0f, (float)effectiveSamples * 0.45f);
    float maxSteps = clamp((float)effectiveSamples, 8.0f, 64.0f);
    float numSteps = lerp(maxSteps, minSteps, abs(viewDirTS.y));
    float layerDepth = 1.0f / numSteps;

    float2 P = (viewDirTS.xz / max(abs(viewDirTS.y), 0.22f)) * heightScale * 0.08f;
    float2 deltaUv = P * layerDepth;

    float2 curUv = baseUv;
    float curLayer = 0.0f;
    float curHeight = 1.0f - SampleMaterialHeightForPOM(curUv, ddxUv, ddyUv);

    [loop]
    for (int i = 0; i < 64; ++i)
    {
        if (i >= (int)numSteps || curLayer >= curHeight) break;
        curUv -= deltaUv;
        curHeight = 1.0f - SampleMaterialHeightForPOM(curUv, ddxUv, ddyUv);
        curLayer += layerDepth;
    }

    // Linear interpolation between previous & current step + 2 binary refinement passes
    float2 prevUv = curUv + deltaUv;
    float afterDepth = curHeight - curLayer;
    float beforeDepth = (1.0f - SampleMaterialHeightForPOM(prevUv, ddxUv, ddyUv)) - (curLayer - layerDepth);
    float denom = max(abs(afterDepth - beforeDepth), 1e-4f);
    float weight = saturate(afterDepth / (afterDepth - beforeDepth));
    float2 finalUv = prevUv * weight + curUv * (1.0f - weight);

    float finalH = 1.0f - SampleMaterialHeightForPOM(finalUv, ddxUv, ddyUv);
    outDepth = finalH * fade;

    // Optional POM Self-Shadowing near camera
    if (gLayer1PomSelfShadow != 0 && gLayer1PomQuality >= 2 && lightDirTS.y > 0.05f && camDist < gLayer1PomMaxDistMeters * 0.7f)
    {
        float2 lStep = (lightDirTS.xz / max(lightDirTS.y, 0.25f)) * heightScale * 0.07f * 0.25f;
        float shadowAcc = 0.0f;
        float hStart = 1.0f - finalH;
        [unroll]
        for (int s = 1; s <= 4; ++s)
        {
            float hSample = SampleMaterialHeightForPOM(finalUv + lStep * (float)s, ddxUv, ddyUv);
            float rayH = hStart + (float)s * 0.14f;
            shadowAcc = max(shadowAcc, saturate((hSample - rayH) * 2.2f));
        }
        outSelfShadow = lerp(1.0f, 1.0f - shadowAcc * 0.55f, fade);
    }

    return finalUv;
}

struct VSInput
{
    float3 Position   : POSITION;
    float3 Normal     : NORMAL;
    float2 TexCoord   : TEXCOORD0;
    float2 LightmapUv : TEXCOORD1;
    float4 Tangent    : TANGENT;
};

struct PSInput
{
    float4 PositionH    : SV_POSITION;
    float3 WorldPos     : TEXCOORD0;
    float3 WorldNormal  : TEXCOORD1;
    float2 TexCoord     : TEXCOORD2;
    float2 LightmapUv   : TEXCOORD3;
    float  ViewDepth    : TEXCOORD4;
    float4 WorldTangent : TEXCOORD5;
    nointerpolation float PlantSeed : TEXCOORD6;
};

PSInput VSMain(VSInput input,uint iid:SV_InstanceID)
{
    PSInput output;
    output.PlantSeed = 0.0f;
    float4 worldPos = mul(float4(input.Position, 1.0f), gWorld);
    if(gWorld._44 < 0){
        float4 p=plants[2*iid], q=plants[2*iid+1];
        float3 up=normalize(float3(q.x,1,q.y));
        float3 X=normalize(cross(up,float3(0,0,1))), Z=cross(X,up);
        float a=cos(q.z), b=sin(q.z);
        float3x3 basis=float3x3(X*a+Z*b,up,Z*a-X*b);
        float3 pos=mul(input.Position,basis)*p.w;
        float t = gWorld._14;
        float phase = t * 1.8f + p.x * 0.13f + p.z * 0.17f + q.z;
        float swayH = max(pos.y, 0.0f);
        float trunkWave = sin(phase + pos.y * 0.45f);
        float gustWave = cos(phase * 0.73f + p.x * 0.05f);
        pos.x += (trunkWave * 0.022f + gustWave * 0.010f) * swayH * q.w;
        pos.z += (cos(phase * 1.15f + pos.y * 0.35f) * 0.015f) * swayH * q.w;
        if (input.TexCoord.y >= 2.0f)
        {
            float leafPhase = t * 4.6f + dot(pos.xyz, float3(2.3f, 3.1f, 2.7f));
            pos.y += sin(leafPhase) * 0.016f * q.w * p.w;
            pos.x += cos(leafPhase * 1.3f) * 0.012f * q.w * p.w;
        }
        worldPos=float4(pos+p.xyz,1);
        input.Normal=mul(input.Normal,basis);
        output.PlantSeed = frac(sin(dot(p.xz, float2(12.9898f, 78.233f))) * 43758.5453f);
    }
    output.PositionH = mul(worldPos, gViewProj);
    output.WorldPos = worldPos.xyz;
    float3x3 normalMat = float3x3(gNormalMatrixRow0.xyz, gNormalMatrixRow1.xyz, gNormalMatrixRow2.xyz);
    output.WorldNormal = normalize(mul(input.Normal, normalMat));
    float3 wt = mul(input.Tangent.xyz, (float3x3)gWorld);
    float wtLenSq = dot(wt, wt);
    wt = wtLenSq > 1e-8f ? wt * rsqrt(wtLenSq) : float3(1.0f, 0.0f, 0.0f);
    float scaleSign = gWorldScaleSign < 0.0f ? -1.0f : 1.0f;
    output.WorldTangent = float4(wt, (input.Tangent.w < 0.0f ? -1.0f : 1.0f) * scaleSign);
    output.TexCoord = input.TexCoord;
    output.LightmapUv = input.LightmapUv;
    float4 viewPos = mul(worldPos, gView);
    output.ViewDepth = -viewPos.z;
    return output;
}

float FilteredChecker(float2 p, float2 dpdx, float2 dpdy)
{
    float2 w = max(abs(dpdx), abs(dpdy)) + 0.0001f;
    float2 i = 2.0f * (abs(frac((p - 0.5f * w) * 0.5f) - 0.5f) - abs(frac((p + 0.5f * w) * 0.5f) - 0.5f)) / w;
    return 0.5f - 0.5f * i.x * i.y;
}

float GridLine(float2 coord, float2 dpdx, float2 dpdy, float thickness)
{
    float2 fw = max(abs(dpdx), abs(dpdy));
    float2 p = abs(frac(coord - 0.5f) - 0.5f) / max(fw, 0.0001f);
    float lineVal = min(p.x, p.y);
    return 1.0f - min(lineVal / max(thickness, 0.5f), 1.0f);
}

// Cook-Torrance BRDF helpers
float DistributionGGX(float NdotH, float roughness)
{
    float a = roughness * roughness;
    float a2 = a * a;
    float denom = NdotH * NdotH * (a2 - 1.0f) + 1.0f;
    return a2 / max(PI * denom * denom, 1e-6f);
}

float GeometrySchlickGGX(float NdotV, float roughness)
{
    float r = roughness + 1.0f;
    float k = (r * r) / 8.0f;
    return NdotV / max(NdotV * (1.0f - k) + k, 1e-5f);
}

float GeometrySmith(float NdotV, float NdotL, float roughness)
{
    return GeometrySchlickGGX(NdotV, roughness) * GeometrySchlickGGX(NdotL, roughness);
}

float3 FresnelSchlick(float cosTheta, float3 F0)
{
    return F0 + (1.0f - F0) * pow(saturate(1.0f - cosTheta), 5.0f);
}

float3 FresnelSchlickRoughness(float cosTheta, float3 F0, float roughness)
{
    return F0 + (max(1.0f - roughness, F0) - F0) * pow(saturate(1.0f - cosTheta), 5.0f);
}

// Evaluate L2 Spherical Harmonics irradiance for normal N
float3 EvaluateSH9(float3 n, float4 sh[9])
{
    // Band 0, 1, 2 cosine lobe convolution weights (A0=3.14159, A1=2.09439, A2=0.785398)
    float3 res =
        sh[0].rgb * 0.282095f * 3.141593f +
        (sh[1].rgb * (0.488603f * n.y) + sh[2].rgb * (0.488603f * n.z) + sh[3].rgb * (0.488603f * n.x)) * 2.094395f +
        (sh[4].rgb * (1.092548f * n.x * n.y) + sh[5].rgb * (1.092548f * n.y * n.z) +
         sh[6].rgb * (0.315392f * (3.0f * n.z * n.z - 1.0f)) +
         sh[7].rgb * (1.092548f * n.x * n.z) +
         sh[8].rgb * (0.546274f * (n.x * n.x - n.y * n.y))) * 0.785398f;
    return max(res, 0.0f);
}

float3 EvaluateSkySH(float3 n)
{
    float4 sh[9];
    [unroll]
    for (int i = 0; i < 9; i++) sh[i] = gSkySH[i];
    return EvaluateSH9(n, sh) * (1.0f / PI);
}

float3 EvaluateProbesIrradiance(float3 worldPos, float3 worldNormal)
{
    if (gProbeCount <= 0) return EvaluateSkySH(worldNormal);

    float3 sum = 0.0f;
    float weightSum = 0.0f;
    int count = min(gProbeCount, 64);

    for (int i = 0; i < count; i++)
    {
        float3 pPos = gProbes[i].PositionAndRadius.xyz;
        float dist2 = dot(worldPos - pPos, worldPos - pPos);
        float w = 1.0f / (0.5f + dist2 * 0.08f);
        sum += EvaluateSH9(worldNormal, gProbes[i].Sh) * (1.0f / PI) * w;
        weightSum += w;
    }

    return sum / max(weightSum, 1e-5f);
}

float SampleCascadeShadow(int cascadeIdx, float3 worldPos, float3 worldNormal, float NdotL)
{
    float4 shadowPos = mul(float4(worldPos + worldNormal * gNormalBias * (1.0f + cascadeIdx * 0.6f), 1.0f), gCascadeViewProj[cascadeIdx]);
    float3 proj = shadowPos.xyz / max(shadowPos.w, 1e-6f);
    float2 uv = float2(proj.x * 0.5f + 0.5f, 0.5f - proj.y * 0.5f);
    if (any(uv < 0.001f) || any(uv > 0.999f) || proj.z < 0.0f || proj.z > 1.0f)
    {
        return 1.0f;
    }

    uint w, h, elems;
    gShadowCascades.GetDimensions(w, h, elems);
    float2 texel = 1.0f / float2(max(w, 1), max(h, 1));
    float slopeBias = gShadowBias * (1.0f + (1.0f - NdotL) * 2.5f) * (1.0f + cascadeIdx * 0.4f);
    float refDepth = proj.z - slopeBias;

    if (gShadowFilter == 1) // PCSS-like variable radius blocker estimation
    {
        float blockerSum = 0.0f;
        float blockerCount = 0.0f;
        float searchRadius = 3.0f;
        [unroll]
        for (int by = -1; by <= 1; by++)
        {
            [unroll]
            for (int bx = -1; bx <= 1; bx++)
            {
                float d = gShadowCascades.SampleLevel(gPointClamp, float3(uv + float2(bx, by) * texel * searchRadius, cascadeIdx), 0);
                if (d < refDepth)
                {
                    blockerSum += d;
                    blockerCount += 1.0f;
                }
            }
        }
        float penumbra = (blockerCount > 0.0f)
            ? clamp((refDepth - (blockerSum / blockerCount)) * 45.0f, 1.0f, 4.5f) * gShadowSoftness
            : gShadowSoftness;

        float shadow = 0.0f;
        [unroll]
        for (int y = -1; y <= 1; y++)
        {
            [unroll]
            for (int x = -1; x <= 1; x++)
            {
                shadow += gShadowCascades.SampleCmpLevelZero(gShadowCmpSampler, float3(uv + float2(x, y) * texel * penumbra, cascadeIdx), refDepth);
            }
        }
        return shadow / 9.0f;
    }

    // Standard 3x3 PCF
    float shadow = 0.0f;
    [unroll]
    for (int y = -1; y <= 1; y++)
    {
        [unroll]
        for (int x = -1; x <= 1; x++)
        {
            shadow += gShadowCascades.SampleCmpLevelZero(gShadowCmpSampler, float3(uv + float2(x, y) * texel * gShadowSoftness, cascadeIdx), refDepth);
        }
    }
    return shadow / 9.0f;
}

float ComputeCsmShadow(float3 worldPos, float3 worldNormal, float viewDepth, float NdotL, out int selectedCascade)
{
    selectedCascade = gCascadeCount - 1;
    if (gCastShadows == 0 || gSunEnabled == 0) return 1.0f;
    if (viewDepth > gShadowDistance) return 1.0f;

    float splits[4] = { gCascadeSplits.x, gCascadeSplits.y, gCascadeSplits.z, gCascadeSplits.w };
    for (int i = 0; i < gCascadeCount; i++)
    {
        if (viewDepth <= splits[i])
        {
            selectedCascade = i;
            break;
        }
    }

    float shadow = SampleCascadeShadow(selectedCascade, worldPos, worldNormal, NdotL);

    // Smooth cascade border transition
    if (selectedCascade < gCascadeCount - 1)
    {
        float splitDist = splits[selectedCascade];
        float blendZone = max(splitDist * 0.12f, 2.0f);
        float blend = saturate((viewDepth - (splitDist - blendZone)) / blendZone);
        if (blend > 0.01f)
        {
            float nextShadow = SampleCascadeShadow(selectedCascade + 1, worldPos, worldNormal, NdotL);
            shadow = lerp(shadow, nextShadow, blend);
        }
    }

    // Distance fade near max shadow distance
    float distFade = saturate((gShadowDistance - viewDepth) / max(gShadowDistance * 0.15f, 5.0f));
    return lerp(1.0f, shadow, gShadowStrength * distFade);
}

// Screen Space Global Illumination (filtered multi-ray march against prepass depth + previous HDR frame)
float3 ComputeSSGI(float2 screenUv, float3 worldPos, float3 worldNormal)
{
    float3 total = 0.0f;
    const int rays = 6;
    const int steps = 6;
    float hash = frac(sin(dot(floor(screenUv * gViewportSize * 0.5f), float2(12.9898f, 78.233f))) * 43758.5453f);

    float3 up = abs(worldNormal.y) < 0.99f ? float3(0, 1, 0) : float3(1, 0, 0);
    float3 tangent = normalize(cross(up, worldNormal));
    float3 bitangent = cross(worldNormal, tangent);

    for (int r = 0; r < rays; r++)
    {
        float ang = ((r + hash * 0.35f) / rays) * (2.0f * PI);
        float3 dir = normalize(tangent * cos(ang) * 0.65f + bitangent * sin(ang) * 0.65f + worldNormal * 0.75f);

        for (int s = 1; s <= steps; s++)
        {
            float t = ((float)s / steps) * gSsgiDistance;
            float3 sampleWorld = worldPos + dir * t;
            float4 clipPos = mul(float4(sampleWorld, 1.0f), gViewProj);
            if (clipPos.w <= 0.001f) break;
            float3 ndc = clipPos.xyz / clipPos.w;
            float2 uv = float2(ndc.x * 0.5f + 0.5f, 0.5f - ndc.y * 0.5f);
            if (any(uv < 0.01f) || any(uv > 0.99f)) break;

            float sceneDepth = gPrepassDepth.SampleLevel(gPointClamp, uv, 0);
            if (sceneDepth < ndc.z && (ndc.z - sceneDepth) < 0.015f)
            {
                float distFade = 1.0f - (t / max(gSsgiDistance, 0.1f));
                total += min(gPrevHdrColor.SampleLevel(gLinearClamp, uv, 0).rgb, 12.0f) * distFade;
                break;
            }
        }
    }

    return (total / rays) * gSsgiIntensity * 0.45f;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    // 1. Surface Albedo & Material Properties (in linear space)
    float3 albedo = gBaseColor;
    float roughness = clamp(gRoughness, 0.045f, 1.0f);
    float metallic = clamp(gMetallic, 0.0f, 1.0f);
    bool isPlant = gWorld._44 < 0;
    bool isLeaf = false;
    if(isPlant){
        float2 uv=input.TexCoord;
        float grain=frac(sin(dot(floor(input.WorldPos*128),float3(7,31,19)))*4375.3);
        if(uv.y<0){
            float3 local=input.WorldPos;
            float ridges=sin(local.x*57+sin(local.z*64)+sin(local.y*4)+local.z*39);
            float birch=step(8.5,-uv.y);
            float barkVar=lerp(0.88f,1.12f,input.PlantSeed);
            albedo=lerp(float3(.102,.066,.041),float3(.48,.445,.38),birch)*(.68+.34*grain+.24*ridges)*barkVar;
            roughness=clamp(0.86f-0.10f*grain+0.06f*abs(ridges),0.72f,0.96f);
        }else{
            isLeaf=true;
            float canopy=saturate(uv.y-2);
            float2 leafUv = input.LightmapUv * 14.0f;
            float leafVein = abs(frac(leafUv.x * 0.5f) - 0.5f) * 2.0f;
            if(input.LightmapUv.y < 1.5){
                float3 bary=float3(input.LightmapUv,1-input.LightmapUv.x-input.LightmapUv.y);
                float edge=dot(bary,bary);
                float2 iCell = floor(leafUv);
                float2 fCell = frac(leafUv);
                float2 uCell = fCell * fCell * (3.0f - 2.0f * fCell);
                float n00 = frac(52.9829189f * frac(dot(iCell, float2(0.06711056f, 0.00583715f))));
                float n10 = frac(52.9829189f * frac(dot(iCell + float2(1.0f, 0.0f), float2(0.06711056f, 0.00583715f))));
                float n01 = frac(52.9829189f * frac(dot(iCell + float2(0.0f, 1.0f), float2(0.06711056f, 0.00583715f))));
                float n11 = frac(52.9829189f * frac(dot(iCell + float2(1.0f, 1.0f), float2(0.06711056f, 0.00583715f))));
                float fleck = lerp(lerp(n00, n10, uCell.x), lerp(n01, n11, uCell.x), uCell.y);
                float gradLen=length(fwidth(input.LightmapUv));
                float detail=saturate(1-gradLen*4);
                float distFill=saturate(gradLen*3.5f);
                clip(lerp(0.68f,0.78f,distFill)-edge+detail*(fleck-.45)*.32);
                albedo*=lerp(1.0f, 0.80f + 0.34f * fleck + 0.06f * leafVein, detail);
            }
            float3 tintVar=lerp(float3(0.90f,0.97f,0.86f),float3(1.10f,1.02f,0.92f),input.PlantSeed);
            albedo*=uv.x*(.48+.66*canopy+.12*grain)*tintVar;
            roughness=clamp(0.64f+0.14f*(1.0f-canopy)+0.06f*grain,0.58f,0.82f);
        }
    }

    if (gIsCheckerboard != 0)
    {
        float tileSize = max(gTileSizeMeters, 0.25f);
        float dist = length(gCameraPos - input.WorldPos);
        float lineFade = saturate(1.0f - dist / 1800.0f);

        float checker = 0.0f;
        float minorLine = 0.0f;
        float majorLine = 0.0f;

        if (gTriplanarCheckerboard != 0)
        {
            float3 triN = pow(abs(normalize(input.WorldNormal)), 4.0f);
            triN /= max(triN.x + triN.y + triN.z, 1e-5f);

            float2 uvXZ = input.WorldPos.xz / tileSize;
            float2 uvXY = input.WorldPos.xy / tileSize;
            float2 uvYZ = input.WorldPos.zy / tileSize;

            float cXZ = FilteredChecker(uvXZ, ddx(uvXZ), ddy(uvXZ));
            float cXY = FilteredChecker(uvXY, ddx(uvXY), ddy(uvXY));
            float cYZ = FilteredChecker(uvYZ, ddx(uvYZ), ddy(uvYZ));
            checker = cYZ * triN.x + cXZ * triN.y + cXY * triN.z;

            float mXZ = GridLine(uvXZ, ddx(uvXZ), ddy(uvXZ), 1.0f);
            float mXY = GridLine(uvXY, ddx(uvXY), ddy(uvXY), 1.0f);
            float mYZ = GridLine(uvYZ, ddx(uvYZ), ddy(uvYZ), 1.0f);
            minorLine = mYZ * triN.x + mXZ * triN.y + mXY * triN.z;

            float2 mjXZ = uvXZ * 0.25f;
            float2 mjXY = uvXY * 0.25f;
            float2 mjYZ = uvYZ * 0.25f;
            float mjL_XZ = GridLine(mjXZ, ddx(mjXZ), ddy(mjXZ), 1.35f);
            float mjL_XY = GridLine(mjXY, ddx(mjXY), ddy(mjXY), 1.35f);
            float mjL_YZ = GridLine(mjYZ, ddx(mjYZ), ddy(mjYZ), 1.35f);
            majorLine = mjL_YZ * triN.x + mjL_XZ * triN.y + mjL_XY * triN.z;
        }
        else
        {
            float2 worldXZ = input.WorldPos.xz / tileSize;
            float2 dpdx = ddx(worldXZ);
            float2 dpdy = ddy(worldXZ);
            checker = FilteredChecker(worldXZ, dpdx, dpdy);
            minorLine = GridLine(worldXZ, dpdx, dpdy, 1.0f);
            float2 majorXZ = worldXZ * 0.25f;
            majorLine = GridLine(majorXZ, ddx(majorXZ), ddy(majorXZ), 1.35f);
        }

        albedo = lerp(gCheckerSecondary, gCheckerPrimary, checker);
        albedo = lerp(albedo, albedo * 0.45f, saturate(minorLine * gLineIntensity * 0.5f * lineFade));
        albedo = lerp(albedo, albedo * 0.28f, saturate(majorLine * gLineIntensity * 0.75f * lineFade));
    }

    float3 N = normalize(input.WorldNormal);
    float3 V = normalize(gCameraPos - input.WorldPos);
    float NdotV = max(dot(N, V), 0.001f);
    float2 screenUv = input.PositionH.xy / max(gViewportSize, 1.0f);
    float ao = saturate(gAoTex.SampleLevel(gLinearClamp, screenUv, 0) * gAoFactor);

    // 1b. Landscape Material Painting (AAA Multi-Scale PBR + Hex Stochastic + RNM Detail Normal + Adaptive POM + Full Triplanar)
    float layer1Weight = 0.0f;
    float3 layer1Albedo = albedo;
    float3 layer1Normal = N;
    float layer1Roughness = roughness;
float layer1Metallic = metallic;
    float layer1Ao = ao;
    float layer1Height = 0.5f;
float layer1ClearCoatRoughness = 0.5f;
float3 layer1Emissive = 0.0f;
float layer1ClearCoat = 0.0f;
    float2 layer1UvDebug = input.WorldPos.xz;
    float2 layer1DdxDebug = 0.0f;
    float layer1TriplanarBlendDebug = 0.0f;
    float layer1PomOffsetDebug = 0.0f;
    float layer1PomShadow = 1.0f;
    float layer1MacroDebug = 1.0f;
    float3 layer1DetailNrmDebug = float3(0.5f, 0.5f, 1.0f);
    float3 layer1NearAlbDebug = 0.0f;
    float3 layer1MedAlbDebug = 0.0f;
    float3 layer1MacroColDebug = 0.0f;
    float3 layer1StochasticCellDebug = 0.0f;
    float layer1FootprintLodDebug = 0.0f;
    float3 layer1ScaleWeightsDebug = float3(1.0f, 0.0f, 0.0f);
    float3 layer1MesoDebug = 0.5f.xxx;
    float3 layer1RegionalDebug = 0.5f.xxx;
    float3 layer1MacroStructureDebug = 0.5f.xxx;
    float layer1NormalVarianceDebug = 0.0f;
    float3 layer1MesoFactorDebug = 1.0f.xxx;
    float3 layer1RegionalFactorDebug = 1.0f.xxx;
    float3 layer1MacroFactorDebug = 1.0f.xxx;
    float3 layer1MultiLayerMaskDebug = 0.0f.xxx;
    float  v34LayerW0 = 1.0f, v34LayerW1 = 0.0f, v34LayerW2 = 0.0f, v34LayerW3 = 0.0f, v34LayerW4 = 0.0f;
    float  v34SlopeDebug = 0.0f, v34AltDebug = 0.0f, v34CurvDebug = 0.5f;
    int    v34BranchCount = 1;

    // Derivatives are evaluated unconditionally before material/map branches so
    // SampleGrad remains well-defined across divergent terrain-painting and mesh lanes.
    float2 meshSharedUv = input.TexCoord * float2(gLayer1ScaleX, gLayer1ScaleY) + gLayer1UvOffset;
    float2 meshSharedDx = ddx(meshSharedUv);
    float2 meshSharedDy = ddy(meshSharedUv);
    float2 meshObjectUv = input.TexCoord * max(gObjectUvScale, 0.01f);
    float2 meshObjectDx = ddx(meshObjectUv);
    float2 meshObjectDy = ddy(meshObjectUv);
    float2 terrainWorldXZ = input.WorldPos.xz - gTerrainWorldRectXZ.xy;
    float2 worldXZ_dx = ddx(terrainWorldXZ);
    float2 worldXZ_dy = ddy(terrainWorldXZ);
    float2 terrainNearUv = (terrainWorldXZ / max(gLayer1Tiling, 0.1f)) * float2(gLayer1ScaleX, gLayer1ScaleY) + gLayer1UvOffset;
    float cNearRot = cos(gLayer1RotationRad), sNearRot = sin(gLayer1RotationRad);
    terrainNearUv = Rotate2D(terrainNearUv, cNearRot, sNearRot);
    float2 terrainNearDx = ddx(terrainNearUv);
    float2 terrainNearDy = ddy(terrainNearUv);
    float2 terrainMicroUv = terrainWorldXZ / max(gLayer1MicroScaleMeters, 0.08f) + float2(0.37f, 0.71f);
    float2 terrainMicroDx = ddx(terrainMicroUv);
    float2 terrainMicroDy = ddy(terrainMicroUv);
    float2 gravelUv = Rotate2D(terrainNearUv * 1.38f, 0.8f, 0.6f) + float2(0.19f, 0.43f);
    float2 gravelDx = ddx(gravelUv);
    float2 gravelDy = ddy(gravelUv);
    float2 sedimentUv = terrainNearUv * 0.62f + float2(0.41f, 0.73f);
    float2 sedimentDx = ddx(sedimentUv);
    float2 sedimentDy = ddy(sedimentUv);
    float mesoPeriodMeters = max(gLayer1MediumScaleMeters, 4.0f);
    float2 mesoWorldUv = input.WorldPos.xz / mesoPeriodMeters;
    float2 regionalWorldUv = input.WorldPos.xz / max(gLayer1MacroScaleMeters * 0.55f, 16.0f);
    float2 macroWorldUv = input.WorldPos.xz / max(gLayer1MacroScaleMeters * 2.0f, 64.0f);
    float2 mesoWorldDx = ddx(mesoWorldUv), mesoWorldDy = ddy(mesoWorldUv);
    float2 regionalWorldDx = ddx(regionalWorldUv), regionalWorldDy = ddy(regionalWorldUv);
    float2 macroWorldDx = ddx(macroWorldUv), macroWorldDy = ddy(macroWorldUv);
    float triSignX = N.x >= 0.0f ? 1.0f : -1.0f;
    float triSignY = N.y >= 0.0f ? 1.0f : -1.0f;
    float triSignZ = N.z >= 0.0f ? 1.0f : -1.0f;
    float triScale = max(gLayer1PhysicalTextureSize, 0.1f);
    float2 triUvX = float2(-triSignX * input.WorldPos.z, input.WorldPos.y) / triScale;
    float2 triUvY = float2(-triSignY * input.WorldPos.x, input.WorldPos.z) / triScale;
    float2 triUvZ = float2(triSignZ * input.WorldPos.x, input.WorldPos.y) / triScale;
    float2 triDxX = ddx(triUvX), triDyX = ddy(triUvX);
    float2 triDxY = ddx(triUvY), triDyY = ddy(triUvY);
    float2 triDxZ = ddx(triUvZ), triDyZ = ddy(triUvZ);
    uint materialTextureWidth = 1, materialTextureHeight = 1, materialMipCount = 1;
    gLayer1Albedo.GetDimensions(0, materialTextureWidth, materialTextureHeight, materialMipCount);
    float2 actualTextureSize = float2(max(materialTextureWidth, 1u), max(materialTextureHeight, 1u));
    float materialTextureFootprintLod = ComputeTextureFootprintLOD(terrainNearDx, terrainNearDy, actualTextureSize);
    uint mesoTexWidth = 1, mesoTexHeight = 1, mesoTexMips = 1;
    gLayer1MesoNormal.GetDimensions(0, mesoTexWidth, mesoTexHeight, mesoTexMips);
    float2 mesoTextureSize = float2(max(mesoTexWidth, 1u), max(mesoTexHeight, 1u));
    float mesoFootprintLod = ComputeTextureFootprintLOD(mesoWorldDx, mesoWorldDy, mesoTextureSize);
    float materialCameraDistance = length(input.WorldPos - gCameraPos);
    float3 materialScaleWeights = ComputeMaterialScaleWeights(materialCameraDistance, 8.0f, 35.0f, 100.0f, 400.0f);

    if (gLayer1Enabled > 0.5f && gIsTerrainChunk != 0)
    {
        float2 rectSize = max(gTerrainWorldRectXZ.zw - gTerrainWorldRectXZ.xy, float2(1.0f, 1.0f));
        float2 terrainUv = saturate((input.WorldPos.xz - gTerrainWorldRectXZ.xy) / rectSize);
        float4 wSample = gTerrainWeightMap.SampleLevel(gLinearClamp, terrainUv, 0);
        float rawW = saturate(dot(wSample, float4(1,1,1,1)));

        [branch] if(gLayer1MaterialCategory==1 && gDebugView==0 && wSample.g>.999 && N.y>.72 && gLayer1AntiTilingEnabled!=0){
            // Blend two decorrelated orientations with the same spatial transform for every map.
            float2 p=input.WorldPos.xz;
            float patch=TerrainValueNoise2D(p*.21);
            float region=TerrainValueNoise2D(p*.031+patch*.45);
            float w=smoothstep(.23,.77,.69*patch+.31*region);
            float2 u=terrainNearUv+.22*float2(patch,region);
            float2 v=Rotate2D(u,.6,.8)*.947+.347;
            float2 dx=Rotate2D(terrainNearDx,.6,.8)*.947;
            float2 dy=Rotate2D(terrainNearDy,.6,.8)*.947;
            float3 a=SampleTerrainAnisoGrad(gLayer1Albedo,u,terrainNearDx,terrainNearDy).rgb;
            float3 b=SampleTerrainAnisoGrad(gLayer1Albedo,v,dx,dy).rgb;
            float3 packed=lerp(SampleTerrainAnisoGrad(gLayer1PackedRaoH,u,terrainNearDx,terrainNearDy).rgb,SampleTerrainAnisoGrad(gLayer1PackedRaoH,v,dx,dy).rgb,w);
            float2 n1=DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal,u,terrainNearDx,terrainNearDy)).xy;
            float2 n2=DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal,v,dx,dy)).xy;
            float2 local=lerp(n1,Rotate2D(n2,.6,-.8),w)*gLayer1NormalStrength;
            local=Rotate2D(local,cNearRot,-sNearRot);
            float3 tangent=normalize(cross(N,float3(0,0,1)));
            N=normalize(N+tangent*local.x+cross(tangent,N)*local.y);
            float variance=TerrainValueNoise2D(p*.079+float2(8,15));
            float3 tint=lerp(float3(.52,.72,.59),float3(.99,1,.78),.64*region+.36*variance);
            albedo=lerp(a,b,w)*tint*gLayer1Tint*gLayer1BaseColorStrength;
            albedo=lerp(dot(albedo,float3(.299,.587,.114)).xxx,albedo,gLayer1Saturation);
            float3 pivot=gLayer1MaterialMeanBaseColor*gLayer1Tint*gLayer1BaseColorStrength;
            albedo=saturate(pivot+(albedo-pivot)*gLayer1Contrast);
            roughness=clamp(packed.x*gLayer1RoughnessMult,.08,1);
            ao*=lerp(1,packed.y,saturate(gLayer1AoStrength));
            layer1Weight=1;layer1Albedo=albedo;layer1Normal=N;layer1Roughness=roughness;
            layer1Height=packed.z;layer1Ao=ao;metallic=0;layer1Metallic=0;
        }
        else if (rawW > 0.001f || gGlobalLayerFlags.x != 0)
        {
            float camDist = materialCameraDistance;
            float3 L_world = normalize(gLitSunDirToSky);

            // Real tangent-space frame aligned to terrain normal N
            float3 T_world = cross(N, float3(0.0f, 0.0f, 1.0f));
            if (dot(T_world, T_world) < 1e-4f) T_world = cross(N, float3(1.0f, 0.0f, 0.0f));
            T_world = normalize(T_world);
            // Match increasing world X/Z to increasing material U/V on a flat terrain.
            float3 B_world = normalize(cross(T_world, N));
            float3 V_ts = float3(dot(V, T_world), max(abs(dot(V, N)), 0.05f), dot(V, B_world));
            float3 L_ts = float3(dot(L_world, T_world), dot(L_world, N), dot(L_world, B_world));

            float2 worldXZ = terrainWorldXZ;
            float2 nearUv = terrainNearUv;
            float2 nearDdx = terrainNearDx;
            float2 nearDdy = terrainNearDy;
            layer1UvDebug = nearUv;
            layer1DdxDebug = nearDdx;

            // Terrain Material LOD 2.0 (distance + grazing NdotV + projected derivatives + user bias)
            float angleFactor = lerp(1.35f, 1.0f, saturate(dot(N, V)));
            float materialFeatureLod = clamp(log2(max(1.0f, camDist * 0.12f * angleFactor)) + gLayer1MaterialLodBias, 0.0f, 4.0f);
            float matLod = materialFeatureLod; // compatibility for existing feature-specific debug paths
            layer1FootprintLodDebug = materialTextureFootprintLod;
            layer1ScaleWeightsDebug = materialScaleWeights;

            // Adaptive POM near camera (controlled by PomQuality tier 0..3)
            float parallaxVisibility = 1.0f - smoothstep(3.0f, 5.0f, materialTextureFootprintLod);
            float2 pomUv = nearUv;
            if (gLayer1PomEnabled > 0.5f && gLayer1PomQuality > 0 && camDist < gLayer1PomMaxDistMeters &&
                parallaxVisibility > 0.01f && gLayer1ParallaxStrength > 0.0005f)
            {
                pomUv = ComputeAdaptivePOM(nearUv, nearDdx, nearDdy, V_ts, L_ts, camDist,
                    parallaxVisibility, layer1PomOffsetDebug, layer1PomShadow);
            }

            // Feature complexity is separate from texture mip selection. Gradual
            // visibility removes subpixel detail while SampleGrad keeps full anisotropy.
            float nearFadeW = 1.0f - smoothstep(8.0f, 35.0f, camDist);
            float microFadeW = (gLayer1MicroStrength > 0.01f && gLayer1DetailNormalStrength > 0.01f)
                ? (1.0f - smoothstep(2.0f, 5.0f, materialTextureFootprintLod)) *
                  (1.0f - smoothstep(min(gLayer1MicroMaxDist, 5.0f), max(gLayer1MicroMaxDist, 5.01f), camDist))
                : 0.0f;
            float medFadeW = materialScaleWeights.y;

            // Keep anti-tiling active across distance using the selected quality tier (0..3).
            float3 nearAlb, nearNrmTS, nearRaoH, nearMetalCoat, nearClearCoatRough, nearEmissive;
            if (gLayer1AntiTilingEnabled > 0.5f && gLayer1AntiTilingQuality > 0 && gLayer1StochasticBlend > 0.01f)
            {
                float3 hexAlb, hexNrm, hexRaoH, hexMetalCoat, hexClearCoatRough, hexEmissive;
                SampleHexStochasticPBR_Quality(pomUv, nearDdx, nearDdy, gLayer1ContrastPreservation,
                    gLayer1RandomRotation != 0, gLayer1AntiTilingQuality,
                    gLayer1MaterialMeanBaseColor, gLayer1MaterialBaseColorStdDev,
                    hexAlb, hexNrm, hexRaoH, hexMetalCoat, hexClearCoatRough, hexEmissive, layer1StochasticCellDebug);
                if (gLayer1StochasticBlend < 0.98f)
                {
                    float3 regAlb = SampleTerrainAnisoGrad(gLayer1Albedo, pomUv, nearDdx, nearDdy).rgb;
                    float3 regNrm = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, pomUv, nearDdx, nearDdy));
                    float3 regRaoH = SampleTerrainAnisoGrad(gLayer1PackedRaoH, pomUv, nearDdx, nearDdy).rgb;
                    float3 regMetalCoat = SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, pomUv, nearDdx, nearDdy).rgb;
                    float3 regClearCoatRough = SampleTerrainAnisoGrad(gLayer1ClearCoatRough, pomUv, nearDdx, nearDdy).rgb;
                    float3 regEmissive = SampleTerrainAnisoGrad(gLayer1Emissive, pomUv, nearDdx, nearDdy).rgb;
                    float sb = saturate(gLayer1StochasticBlend);
                    nearAlb = lerp(regAlb, hexAlb, sb);
                    nearNrmTS = normalize(lerp(regNrm, hexNrm, sb));
                    nearRaoH = lerp(regRaoH, hexRaoH, sb);
                    nearMetalCoat = lerp(regMetalCoat, hexMetalCoat, sb);
                    nearClearCoatRough = lerp(regClearCoatRough, hexClearCoatRough, sb);
                    nearEmissive = lerp(regEmissive, hexEmissive, sb);
                }
                else
                {
                    nearAlb = hexAlb; nearNrmTS = hexNrm; nearRaoH = hexRaoH;
                    nearMetalCoat = hexMetalCoat; nearClearCoatRough = hexClearCoatRough; nearEmissive = hexEmissive;
                }
            }
            else
            {
                nearAlb = SampleTerrainAnisoGrad(gLayer1Albedo, pomUv, nearDdx, nearDdy).rgb;
                nearNrmTS = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, pomUv, nearDdx, nearDdy));
                nearRaoH = SampleTerrainAnisoGrad(gLayer1PackedRaoH, pomUv, nearDdx, nearDdy).rgb;
                nearMetalCoat = SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, pomUv, nearDdx, nearDdy).rgb;
                nearClearCoatRough = SampleTerrainAnisoGrad(gLayer1ClearCoatRough, pomUv, nearDdx, nearDdy).rgb;
                nearEmissive = SampleTerrainAnisoGrad(gLayer1Emissive, pomUv, nearDdx, nearDdy).rgb;
            }
            layer1NearAlbDebug = nearAlb;

            // Micro Scale (< 10 m, LOD 0): Fine soil grains + Reoriented Normal Mapping (RNM)
            if (microFadeW > 0.01f)
            {
                float3 mAlb = SampleTerrainAnisoGrad(gLayer1Albedo, terrainMicroUv, terrainMicroDx, terrainMicroDy).rgb;
                float3 mNrmTS = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, terrainMicroUv, terrainMicroDx, terrainMicroDy));
                float mRough = SampleTerrainAnisoGrad(gLayer1PackedRaoH, terrainMicroUv, terrainMicroDx, terrainMicroDy).r;

                layer1DetailNrmDebug = mNrmTS * 0.5f + 0.5f;
                nearNrmTS = ComposeDetailNormal(nearNrmTS, mNrmTS, gLayer1DetailNormalStrength * microFadeW);

                float microLum = dot(mAlb, float3(0.299f, 0.587f, 0.114f));
                nearAlb *= lerp(1.0f, lerp(0.84f, 1.18f, saturate(microLum * 1.6f)), gLayer1MicroStrength * microFadeW * 0.55f);
                nearRaoH.r = saturate(nearRaoH.r + (mRough - 0.5f) * gLayer1MicroStrength * microFadeW * 0.14f);
            }

            // Meso/regional maps are material-derived procedural approximations;
            // they add parameterized low-frequency grouping without painting over base identity.
            float3 texAlb = nearAlb;
            float3 texNrmTS = nearNrmTS;
            float3 texRaoH = nearRaoH;
            float3 texMetalCoat = nearMetalCoat;
            float coatRoughNear = nearClearCoatRough.r;
            float3 texEmissive = nearEmissive;
            float4 mesoMapSample = SampleTerrainAnisoGrad(gLayer1MesoModulation, mesoWorldUv, mesoWorldDx, mesoWorldDy);
            float4 regionalMapSample = SampleTerrainAnisoGrad(gLayer1RegionalModulation, regionalWorldUv, regionalWorldDx, regionalWorldDy);
            float4 macroMapSample = SampleTerrainAnisoGrad(gLayer1MacroModulation, macroWorldUv, macroWorldDx, macroWorldDy);
            float mesoWeight = saturate((materialScaleWeights.y + materialScaleWeights.x * 0.12f) * gLayer1MediumDetailStrength);
            float regionalWeight = saturate(materialScaleWeights.z * gLayer1MacroMaterialStrength);
            float macroWeight = smoothstep(400.0f, 2000.0f, camDist) * saturate(gLayer1MacroMaterialStrength);
            float mesoAmp = max(gLayer1MesoAlbedoAmplitude, 0.0f);
            float regAmp = max(gLayer1RegionalAlbedoAmplitude, 0.0f);
            float macAmp = clamp(gLayer1MacroVariation * 0.22f, 0.0f, 0.25f);
            float3 mesoVariation = DecodeNeutralModulation(mesoMapSample, mesoAmp);
            float3 regionalVariation = DecodeNeutralModulation(regionalMapSample, regAmp);
            float3 macroVariation = DecodeNeutralModulation(macroMapSample, macAmp);
            layer1MesoFactorDebug = lerp(1.0f.xxx, mesoVariation, mesoWeight);
            layer1RegionalFactorDebug = lerp(1.0f.xxx, regionalVariation, regionalWeight);
            layer1MacroFactorDebug = lerp(1.0f.xxx, macroVariation, macroWeight);
            layer1MesoDebug = mesoMapSample.rgb;
            layer1RegionalDebug = regionalMapSample.rgb;
            layer1MacroStructureDebug = macroMapSample.rgb;
            texAlb *= layer1MesoFactorDebug;
            texAlb *= layer1RegionalFactorDebug;
            texAlb *= layer1MacroFactorDebug;
            texRaoH.r = saturate(texRaoH.r + (mesoMapSample.g - 0.5f) * 0.06f * mesoWeight +
                (regionalMapSample.g - 0.5f) * 0.045f * regionalWeight + (macroMapSample.g - 0.5f) * 0.035f * macroWeight);

            // Gate meso normal by ITS OWN texture footprint (mesoFootprintLod) and physical distance limit,
            // never by the 4K near base texture footprint!
            float4 mesoNormalSample = SampleTerrainAnisoGrad(gLayer1MesoNormal, mesoWorldUv, mesoWorldDx, mesoWorldDy);
            float3 mesoNormal = DecodeBc5Normal(mesoNormalSample);
            float mesoMaxDist = max(gLayer1MesoNormalMaxDist, 25.0f);
            float mesoFootprintFade = (1.0f - smoothstep(2.5f, 5.5f, mesoFootprintLod)) *
                                      (1.0f - smoothstep(mesoMaxDist * 0.65f, mesoMaxDist, camDist));
            if (gLayer1MediumDetailStrength > 0.01f && mesoWeight > 0.001f && mesoFootprintFade > 0.01f)
            {
                float mesoNormalStrength = saturate(gLayer1DetailNormalStrength * mesoWeight * mesoFootprintFade);
                texNrmTS = ComposeDetailNormal(texNrmTS, mesoNormal, mesoNormalStrength);
                layer1DetailNrmDebug = mesoNormal * 0.5f + 0.5f;
                layer1MedAlbDebug = texAlb;
            }

            // Physical Multi-Layer Geological Strata Composition
            float multiStrength = saturate(gLayer1MultiLayerStrength);
            if (gGlobalLayerFlags.x != 0)
            {
                // V3.4: Truly independent CC0 PBR material layers (Terra Original + Terra Fina + Cascalho + Rocha Exposta + Sedimentos)
                float3 geomN = N;
                float slope01 = ComputeTerrainSlope01(geomN);
                float slopeDeg = ComputeTerrainSlopeDegrees(geomN);
                float altNorm = ComputeNormalizedAltitude01(input.WorldPos.y, gTerrainHeightRange);
                float sCurv, concavity, ridge, flow;
                SampleWorldCurvatureAndBasins(
                    gTerrainCurvatureMap, gLinearClamp, terrainUv, gGlobalLayerFlags.y != 0,
                    geomN, input.WorldPos.xz, input.WorldPos.y, gTerrainHeightRange,
                    sCurv, concavity, ridge, flow);
                v34SlopeDebug = slope01;
                v34AltDebug = altNorm;
                v34CurvDebug = sCurv * 0.5f + 0.5f;

                // Evaluate Layer 0 world-space normal before combining with independent layers
                float3 tN0 = float3(texNrmTS.x * gLayer1NormalStrength, texNrmTS.y * gLayer1NormalStrength, texNrmTS.z);
                float3 worldN0 = normalize(T_world * tN0.x + B_world * tN0.y + geomN * max(tN0.z, 0.1f));

                // Candidate weights combining world-space geological rules and manual painted weights
                float minContrib = max(gGlobalScaleParams.x, 0.002f);
                float distFadeShort = 1.0f - smoothstep(gGlobalBlendParams.w * 0.7f, gGlobalBlendParams.w, camDist);

                float auto1 = EvaluateTerrainLayerAutoMask(input.WorldPos, slopeDeg, sCurv, concavity, ridge, flow, gLayerParamsB[1], gLayerParamsC[1], gLayerFlags[1], gAutoLandscapeParams.x, gAutoLandscapeParams.y);
                float auto2 = EvaluateTerrainLayerAutoMask(input.WorldPos, slopeDeg, sCurv, concavity, ridge, flow, gLayerParamsB[2], gLayerParamsC[2], gLayerFlags[2], gAutoLandscapeParams.x, gAutoLandscapeParams.y) * lerp(0.35f, 1.0f, distFadeShort);
                float auto3 = EvaluateTerrainLayerAutoMask(input.WorldPos, slopeDeg, sCurv, concavity, ridge, flow, gLayerParamsB[3], gLayerParamsC[3], gLayerFlags[3], gAutoLandscapeParams.x, gAutoLandscapeParams.y);
                float auto4 = EvaluateTerrainLayerAutoMask(input.WorldPos, slopeDeg, sCurv, concavity, ridge, flow, gLayerParamsB[4], gLayerParamsC[4], gLayerFlags[4], gAutoLandscapeParams.x, gAutoLandscapeParams.y);

                float manPrio = gGlobalBlendParams.z;
                // Weight-map channels follow actual paintable material order:
                // G=primary, B=secondary 1, A=secondary 2, R=secondary 3.
                // Keep each manual channel paired with the same indexed texture slot.
                float cw1 = ((gLayerFlags[1].x & 64) != 0 && (gLayerFlags[1].x & 1) != 0) ? CombineManualAndAutoLayerWeight(wSample.b, auto1, manPrio) : 0.0f;
                float cw2 = ((gLayerFlags[2].x & 64) != 0 && (gLayerFlags[2].x & 1) != 0) ? CombineManualAndAutoLayerWeight(wSample.a, auto2, manPrio) : 0.0f;
                float cw3 = ((gLayerFlags[3].x & 64) != 0 && (gLayerFlags[3].x & 1) != 0) ? CombineManualAndAutoLayerWeight(wSample.r, auto3, manPrio) : 0.0f;
                float cw4 = 0.0f; // Four painted materials fit the four RGBA weight channels above.
                float cw0 = wSample.g;
                rawW = saturate(cw0 + cw1 + cw2 + cw3);

                float3 a1 = texAlb, n1 = worldN0, r1 = texRaoH;
                float3 a2 = texAlb, n2 = worldN0, r2 = texRaoH;
                float3 a3 = texAlb, n3 = worldN0, r3 = texRaoH;
                float3 a4 = texAlb, n4 = worldN0, r4 = texRaoH;

                if (cw1 >= minContrib)
                {
                    SampleIndependentSecondaryTerrainLayer(
                        gTerrainSec1Albedo, gTerrainSec1Normal, gTerrainSec1PackedRaoH,
                        terrainWorldXZ, worldXZ_dx, worldXZ_dy, input.WorldPos, geomN, T_world, B_world,
                        triUvX, triDxX, triDyX, triSignX, triUvZ, triDxZ, triDyZ, triSignZ,
                        slope01, camDist, gLayerParamsA[1], gLayerFlags[1], a1, n1, r1);
                    v34BranchCount++;
                }
                if (cw2 >= minContrib)
                {
                    SampleIndependentSecondaryTerrainLayer(
                        gTerrainSec2Albedo, gTerrainSec2Normal, gTerrainSec2PackedRaoH,
                        terrainWorldXZ, worldXZ_dx, worldXZ_dy, input.WorldPos, geomN, T_world, B_world,
                        triUvX, triDxX, triDyX, triSignX, triUvZ, triDxZ, triDyZ, triSignZ,
                        slope01, camDist, gLayerParamsA[2], gLayerFlags[2], a2, n2, r2);
                    v34BranchCount++;
                }
                if (cw3 >= minContrib)
                {
                    SampleIndependentSecondaryTerrainLayer(
                        gTerrainSec3Albedo, gTerrainSec3Normal, gTerrainSec3PackedRaoH,
                        terrainWorldXZ, worldXZ_dx, worldXZ_dy, input.WorldPos, geomN, T_world, B_world,
                        triUvX, triDxX, triDyX, triSignX, triUvZ, triDxZ, triDyZ, triSignZ,
                        slope01, camDist, gLayerParamsA[3], gLayerFlags[3], a3, n3, r3);
                    v34BranchCount++;
                }
                if (cw4 >= minContrib)
                {
                    SampleIndependentSecondaryTerrainLayer(
                        gTerrainSec4Albedo, gTerrainSec4Normal, gTerrainSec4PackedRaoH,
                        terrainWorldXZ, worldXZ_dx, worldXZ_dy, input.WorldPos, geomN, T_world, B_world,
                        triUvX, triDxX, triDyX, triSignX, triUvZ, triDxZ, triDyZ, triSignZ,
                        slope01, camDist, gLayerParamsA[4], gLayerFlags[4], a4, n4, r4);
                    v34BranchCount++;
                }

                float bw0, bw1, bw2, bw3, bw4;
                ComputeHeightBlendWeights5(
                    cw0, cw1, cw2, cw3, cw4,
                    texRaoH.b, r1.b, r2.b, r3.b, r4.b,
                    (float)gLayerFlags[0].z, (float)gLayerFlags[1].z, (float)gLayerFlags[2].z, (float)gLayerFlags[3].z, (float)gLayerFlags[4].z,
                    gGlobalBlendParams.y, gGlobalBlendParams.x,
                    bw0, bw1, bw2, bw3, bw4);

                texAlb = texAlb * bw0 + a1 * bw1 + a2 * bw2 + a3 * bw3 + a4 * bw4;
                texRaoH = texRaoH * bw0 + r1 * bw1 + r2 * bw2 + r3 * bw3 + r4 * bw4;
                float3 blendedWorldN = BlendWorldNormalsNormalized(worldN0, bw0, n1, bw1, n2, bw2, n3, bw3, n4, bw4);
                texNrmTS = normalize(float3(dot(blendedWorldN, T_world), dot(blendedWorldN, B_world), max(dot(blendedWorldN, geomN), 0.1f)));

                v34LayerW0 = bw0; v34LayerW1 = bw1; v34LayerW2 = bw2; v34LayerW3 = bw3; v34LayerW4 = bw4;
                layer1MultiLayerMaskDebug = float3(bw2, bw4, bw3);
            }
            else if (multiStrength > 0.01f)
            {
                float slopeVal = 1.0f - saturate(N.y);
                float altNorm = saturate((input.WorldPos.y - gTerrainHeightRange.x) / max(gTerrainHeightRange.y - gTerrainHeightRange.x, 1.0f));
                float worldRidge = WorldRidgedFbm(input.WorldPos.xz * 0.018f);
                float worldMacroWarp = WorldFbmWarped(input.WorldPos.xz * 0.0085f, max(gLayer1DomainWarpStrength, 0.25f));

                // 1) Gravel concentration layer (meso pockets + ridged drainage)
                float gravelRawMask = saturate((mesoMapSample.b - 0.35f) * 1.45f + (worldRidge - 0.38f) * 0.55f) *
                                      multiStrength * saturate(gLayer1MediumDetailStrength + 0.35f);
                float3 gAlbSample = SampleTerrainAnisoGrad(gLayer1Albedo, gravelUv, gravelDx, gravelDy).rgb;
                float3 gNrmSample = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, gravelUv, gravelDx, gravelDy));
                float3 gRaoSample = SampleTerrainAnisoGrad(gLayer1PackedRaoH, gravelUv, gravelDx, gravelDy).rgb;
                float gravelHeight = saturate(gRaoSample.b * 0.65f + mesoMapSample.b * 0.35f + 0.10f);
                float gravelW = HeightBlendWeight(texRaoH.b, gravelHeight, gravelRawMask, gLayer1HeightBlendStrength) * 0.72f;
                float3 gravelAlb = gAlbSample * float3(0.92f, 0.89f, 0.85f);
                float3 gravelNrmTS = ComposeDetailNormal(gNrmSample, mesoNormal, 0.85f);
                texAlb = lerp(texAlb, gravelAlb, gravelW);
                texNrmTS = normalize(lerp(texNrmTS, gravelNrmTS, gravelW));
                texRaoH.r = lerp(texRaoH.r, clamp(gRaoSample.r * 1.08f, 0.78f, 0.96f), gravelW);
                texRaoH.g = lerp(texRaoH.g, min(texRaoH.g, gRaoSample.g * 0.92f), gravelW);
                texRaoH.b = lerp(texRaoH.b, gravelHeight, gravelW);

                // 2) Fine soil / sediment layer (depressions, low slope plains, concavities)
                float flatFactor = 1.0f - smoothstep(0.06f, 0.28f, slopeVal);
                float sedimentRawMask = saturate((regionalMapSample.b - 0.36f) * 1.35f * flatFactor + (1.0f - altNorm) * 0.32f * gLayer1AltitudeDistributionStrength) *
                                        multiStrength * saturate(gLayer1SedimentVariation + 0.25f);
                float3 sAlbSample = SampleTerrainAnisoGrad(gLayer1Albedo, sedimentUv, sedimentDx, sedimentDy).rgb;
                float3 sNrmSample = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, sedimentUv, sedimentDx, sedimentDy));
                float3 sRaoSample = SampleTerrainAnisoGrad(gLayer1PackedRaoH, sedimentUv, sedimentDx, sedimentDy).rgb;
                float sedimentHeight = saturate(sRaoSample.b * 0.55f + (1.0f - mesoMapSample.b) * 0.45f - 0.08f);
                float sedimentW = HeightBlendWeight(texRaoH.b, sedimentHeight, sedimentRawMask, gLayer1HeightBlendStrength) * 0.65f;
                float3 sedimentAlb = lerp(sAlbSample, gLayer1MaterialMeanBaseColor * float3(0.82f, 0.77f, 0.70f), 0.38f);
                texAlb = lerp(texAlb, sedimentAlb, sedimentW);
                texNrmTS = normalize(lerp(texNrmTS, lerp(float3(0, 0, 1), sNrmSample, 0.58f), sedimentW));
                texRaoH.r = lerp(texRaoH.r, clamp(sRaoSample.r * 0.90f, 0.66f, 0.86f), sedimentW);
                texRaoH.b = lerp(texRaoH.b, sedimentHeight, sedimentW);

                // 3) Rock / mineral outcrop layer (steep slopes + high altitude + macro strata)
                float slopeRockMask = smoothstep(0.14f, 0.44f, slopeVal) * saturate(gLayer1SlopeDistributionStrength * 1.4f);
                float altRockMask = smoothstep(0.55f, 0.92f, altNorm) * saturate(gLayer1AltitudeDistributionStrength * 1.35f);
                float macroRockMask = smoothstep(0.45f, 0.82f, macroMapSample.b * 0.65f + worldRidge * 0.35f) * (0.28f + 0.72f * slopeVal);
                float rockRawMask = saturate(max(slopeRockMask, altRockMask * 0.75f) + macroRockMask * 0.55f + (worldMacroWarp - 0.44f) * 0.25f) * multiStrength;
                float3 rAlbSample = SampleTerrainAnisoGrad(gLayer1Albedo, triUvY * 0.42f, triDxY * 0.42f, triDyY * 0.42f).rgb;
                float3 rNrmSample = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, triUvY * 0.42f, triDxY * 0.42f, triDyY * 0.42f));
                float rockHeight = saturate(worldRidge * 0.68f + mesoMapSample.b * 0.32f + 0.16f);
                float rockW = HeightBlendWeight(texRaoH.b, rockHeight, rockRawMask, gLayer1HeightBlendStrength);
                float3 rockPalette = lerp(float3(0.24f, 0.23f, 0.22f), float3(0.42f, 0.39f, 0.35f), saturate(worldRidge));
                float3 rockAlb = lerp(rAlbSample * float3(0.75f, 0.75f, 0.78f), rockPalette, 0.55f);
                float3 rockNrmTS = ComposeDetailNormal(rNrmSample, mesoNormal, 1.15f);
                texAlb = lerp(texAlb, rockAlb, rockW);
                texNrmTS = normalize(lerp(texNrmTS, rockNrmTS, rockW));
                texRaoH.r = lerp(texRaoH.r, lerp(0.68f, 0.84f, worldMacroWarp), rockW);
                texRaoH.g = lerp(texRaoH.g, saturate(texRaoH.g * 0.88f), rockW);
                texRaoH.b = lerp(texRaoH.b, rockHeight, rockW);

                layer1MultiLayerMaskDebug = float3(gravelW, sedimentW, rockW);
            }

            // Selective Full Triplanar on Steep Slopes (Albedo + Normal + Roughness/AO/Height)
            if (gLayer1TriplanarEnabled != 0)
            {
                float slope = 1.0f - saturate(N.y);
                float triFactor = smoothstep(gLayer1SlopeStart, max(gLayer1SlopeEnd, gLayer1SlopeStart + 0.01f), slope);
                layer1TriplanarBlendDebug = triFactor;
                if (triFactor > 0.01f)
                {
                    float3 blendW = pow(abs(N), max(gLayer1TriplanarSharpness, 1.0f));
                    blendW /= max(blendW.x + blendW.y + blendW.z, 0.0001f);
                    // Each projection uses a handed basis whose local +Z points out of
                    // the currently visible face; this avoids mirrored/inverted slopes.
                    float3 albX = SampleTerrainAnisoGrad(gLayer1Albedo, triUvX, triDxX, triDyX).rgb;
                    float3 albY = SampleTerrainAnisoGrad(gLayer1Albedo, triUvY, triDxY, triDyY).rgb;
                    float3 albZ = SampleTerrainAnisoGrad(gLayer1Albedo, triUvZ, triDxZ, triDyZ).rgb;
                    float3 raoX = SampleTerrainAnisoGrad(gLayer1PackedRaoH, triUvX, triDxX, triDyX).rgb;
                    float3 raoY = SampleTerrainAnisoGrad(gLayer1PackedRaoH, triUvY, triDxY, triDyY).rgb;
                    float3 raoZ = SampleTerrainAnisoGrad(gLayer1PackedRaoH, triUvZ, triDxZ, triDyZ).rgb;
                    float3 nrmX = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, triUvX, triDxX, triDyX));
                    float3 nrmY = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, triUvY, triDxY, triDyY));
                    float3 nrmZ = DecodeBc5Normal(SampleTerrainAnisoGrad(gLayer1Normal, triUvZ, triDxZ, triDyZ));
                    float3 metalCoatX = SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, triUvX, triDxX, triDyX).rgb;
                    float3 metalCoatY = SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, triUvY, triDxY, triDyY).rgb;
                    float3 metalCoatZ = SampleTerrainAnisoGrad(gLayer1PackedMetalCoat, triUvZ, triDxZ, triDyZ).rgb;
                    float3 coatRoughX = SampleTerrainAnisoGrad(gLayer1ClearCoatRough, triUvX, triDxX, triDyX).rgb;
                    float3 coatRoughY = SampleTerrainAnisoGrad(gLayer1ClearCoatRough, triUvY, triDxY, triDyY).rgb;
                    float3 coatRoughZ = SampleTerrainAnisoGrad(gLayer1ClearCoatRough, triUvZ, triDxZ, triDyZ).rgb;
                    float3 emissiveX = SampleTerrainAnisoGrad(gLayer1Emissive, triUvX, triDxX, triDyX).rgb;
                    float3 emissiveY = SampleTerrainAnisoGrad(gLayer1Emissive, triUvY, triDxY, triDyY).rgb;
                    float3 emissiveZ = SampleTerrainAnisoGrad(gLayer1Emissive, triUvZ, triDxZ, triDyZ).rgb;

                    float3 triAlb = albX * blendW.x + albY * blendW.y + albZ * blendW.z;
                    float3 triRao = raoX * blendW.x + raoY * blendW.y + raoZ * blendW.z;
                    float3 triMetalCoat = metalCoatX * blendW.x + metalCoatY * blendW.y + metalCoatZ * blendW.z;
                    float3 triCoatRough = coatRoughX * blendW.x + coatRoughY * blendW.y + coatRoughZ * blendW.z;
                    float3 triEmissive = emissiveX * blendW.x + emissiveY * blendW.y + emissiveZ * blendW.z;
                    float3 nWorldX = float3(triSignX * nrmX.z, nrmX.y, -triSignX * nrmX.x);
                    float3 nWorldY = float3(-triSignY * nrmY.x, triSignY * nrmY.z, nrmY.y);
                    float3 nWorldZ = float3(triSignZ * nrmZ.x, nrmZ.y, triSignZ * nrmZ.z);
                    float3 triWorldN = normalize(nWorldX * blendW.x + nWorldY * blendW.y + nWorldZ * blendW.z);
                    float3 triNrmTS = normalize(float3(dot(triWorldN, T_world), dot(triWorldN, B_world), dot(triWorldN, N)));

                    texAlb = lerp(texAlb, triAlb, triFactor);
                    texRaoH = lerp(texRaoH, triRao, triFactor);
                    texMetalCoat = lerp(texMetalCoat, triMetalCoat, triFactor);
                    coatRoughNear = lerp(coatRoughNear, triCoatRough.r, triFactor);
                    texEmissive = lerp(texEmissive, triEmissive, triFactor);
                    texNrmTS = normalize(lerp(texNrmTS, triNrmTS, triFactor));
                }
            }

            float macroDebugVal = dot(macroMapSample.rgb, float3(0.2126f, 0.7152f, 0.0722f));
            layer1MacroDebug = macroDebugVal;
            layer1MacroColDebug = macroVariation * 0.35f;
            layer1NormalVarianceDebug = materialTextureFootprintLod > 0.0f ? saturate(1.0f - exp2(-materialTextureFootprintLod)) : 0.0f;

            // Preserve the measured material mean as the artistic contrast pivot.
            float3 finalAlbedo = texAlb;
            float3 gradedAlb = finalAlbedo * gLayer1Tint * gLayer1BaseColorStrength;
            float luma = dot(gradedAlb, float3(0.299f, 0.587f, 0.114f));
            gradedAlb = lerp(luma.xxx, gradedAlb, gLayer1Saturation);
            float3 contrastPivot = gLayer1MaterialMeanBaseColor * gLayer1Tint * gLayer1BaseColorStrength;
            gradedAlb = saturate(contrastPivot + (gradedAlb - contrastPivot) * gLayer1Contrast);
            layer1Albedo = gradedAlb;

            // Transform tangent normal to world space with real TBN + strength
            float3 tN = float3(texNrmTS.x * gLayer1NormalStrength, texNrmTS.y * gLayer1NormalStrength, texNrmTS.z);
            float3 worldLayerN = normalize(T_world * tN.x + B_world * tN.y + N * max(tN.z, 0.1f));
            layer1Normal = worldLayerN;

            float baseRough = texRaoH.r * gLayer1RoughnessMult;
            layer1Roughness = clamp(baseRough, 0.045f, 1.0f);
            layer1Metallic = (gLayer1MaterialFlags & 2) != 0 ? saturate(texMetalCoat.r) : saturate(gLayer1Metallic);
            layer1ClearCoat = saturate(texMetalCoat.g);
            layer1ClearCoatRoughness = clamp(coatRoughNear, 0.08f, 1.0f);
            layer1Ao = lerp(1.0f, texRaoH.g, saturate(gLayer1AoStrength));
            layer1Height = texRaoH.b;
            layer1Emissive = texEmissive;

            // Height-based & Noise Edge weight blending
            float edgeNoise = ((macroDebugVal - 0.5f) * 2.0f) * gLayer1NoiseEdgeBlend * 0.08f * macroWeight;
            float heightBoost = (layer1Height - 0.5f) * gLayer1HeightContrast * 0.28f;
            layer1Weight = saturate(rawW + (rawW > 0.02f && rawW < 0.98f ? (edgeNoise + heightBoost) : 0.0f));

            albedo = lerp(albedo, layer1Albedo, layer1Weight);
            metallic = lerp(metallic, layer1Metallic, layer1Weight);
            N = normalize(lerp(N, layer1Normal, layer1Weight));
            roughness = lerp(roughness, layer1Roughness, layer1Weight);
            ao = lerp(ao, layer1Ao, layer1Weight);
        }
    }
    else if (gIsTerrainChunk == 0 && gIsCheckerboard == 0 && (gObjectMaterialMode != 0 || (gLayer1Enabled > 0.5f && gUseSharedPbrMaterial != 0)))
    {
        bool isDedicatedObj = (gObjectMaterialMode == 1);
        float2 objUv = isDedicatedObj ? meshObjectUv : meshSharedUv;
        float2 objDx = isDedicatedObj ? meshObjectDx : meshSharedDx;
        float2 objDy = isDedicatedObj ? meshObjectDy : meshSharedDy;
        bool objHasMetallic = isDedicatedObj ? (gObjectHasMetallicMap != 0) : ((gLayer1MaterialFlags & 2) != 0);
        float fallbackMetal = isDedicatedObj ? saturate(gMetallic) : gLayer1Metallic;

        // Authored-UV 3D object PBR pipeline: preserves UV orientation, real mesh tangent basis & handedness,
        // and never applies terrain triplanar or stochastic sampling to UV-authored meshes.
        PbrSurfaceSample meshSurf = SamplePbrSurfaceStandard(
            gLayer1Albedo, gLayer1Normal, gLayer1PackedRaoH, gLayer1PackedMetalCoat,
            gLayer1ClearCoatRough, gLayer1Emissive, gAniso8,
            objUv, objDx, objDy, fallbackMetal, objHasMetallic);

        float3 nTS = meshSurf.NormalTS;
        if (isDedicatedObj && gObjectNormalFlipY != 0)
        {
            nTS.y = -nTS.y;
        }

        float3 T_raw = input.WorldTangent.xyz;
        float3 T_ortho = T_raw - N * dot(N, T_raw);
        float tLenSq = dot(T_ortho, T_ortho);
        float3 T_obj = tLenSq > 1e-6f
            ? T_ortho * rsqrt(tLenSq)
            : normalize(abs(N.y) < 0.99f ? cross(float3(0.0f, 1.0f, 0.0f), N) : cross(float3(1.0f, 0.0f, 0.0f), N));
        float handedness = input.WorldTangent.w < 0.0f ? -1.0f : 1.0f;
        float3 B_obj = cross(N, T_obj) * handedness;

        float nrmStrength = isDedicatedObj ? max(gObjectNormalStrength, 0.0f) : gLayer1NormalStrength;
        float3 tN = float3(nTS.x * nrmStrength, nTS.y * nrmStrength, nTS.z);
        float3 worldObjN = normalize(T_obj * tN.x + B_obj * tN.y + N * max(tN.z, 0.1f));

        float3 tintCol = isDedicatedObj ? gBaseColor : (gLayer1Tint * gLayer1BaseColorStrength);
        float roughMult = isDedicatedObj ? max(gRoughness, 0.05f) : gLayer1RoughnessMult;
        albedo = meshSurf.BaseColor * tintCol;
        N = worldObjN;
        roughness = clamp(meshSurf.Roughness * roughMult, 0.045f, 1.0f);
        metallic = meshSurf.Metallic;
        ao *= lerp(1.0f, meshSurf.AO, saturate(gAoFactor));
        layer1Albedo = albedo;
        layer1Normal = worldObjN;
        layer1Roughness = roughness;
        layer1Metallic = metallic;
        layer1Ao = ao;
        layer1Height = meshSurf.Height;
        layer1ClearCoat = meshSurf.ClearCoat;
        layer1ClearCoatRoughness = meshSurf.ClearCoatRoughness;
        layer1Emissive = meshSurf.Emissive + gEmissiveColor;
        layer1UvDebug = objUv;
        layer1Weight = 1.0f;
    }
    else if (gIsTerrainChunk == 0)
    {
        layer1Albedo = albedo;
        layer1Normal = N;
        layer1Roughness = roughness;
        layer1Metallic = metallic;
        layer1Ao = ao;
    }

    // Screen-space Normal Variance Specular Anti-Aliasing (Kaplanyan-Hill) evaluated
    // unconditionally outside divergent material branches for clean quad-uniform ddx/ddy.
    float3 nDdx = ddx(N);
    float3 nDdy = ddy(N);
    float normalVar = saturate(dot(nDdx, nDdx) + dot(nDdy, nDdy)) * gLayer1NormalVariance * layer1Weight;
    layer1NormalVarianceDebug = normalVar;
    roughness = clamp(sqrt(saturate(roughness * roughness + normalVar)), 0.045f, 1.0f);
    layer1Roughness = lerp(layer1Roughness, roughness, layer1Weight);

    // 2. Direct Solar Cook-Torrance BRDF + CSM Shadows (Dielectric F0 calibrated by SpecularStrength on painted soil)
    float3 L = normalize(gLitSunDirToSky);
    float NdotL = saturate(dot(N, L));
    int cascadeIdx = 0;
    float shadow = ComputeCsmShadow(input.WorldPos, N, input.ViewDepth, NdotL, cascadeIdx) * lerp(1.0f, layer1PomShadow, layer1Weight);

    float3 terrainDielectricF0 = (0.08f * gLayer1SpecularStrength).xxx;
    float3 baseDielectricF0 = lerp(float3(0.04f, 0.04f, 0.04f), terrainDielectricF0, gIsTerrainChunk != 0 ? layer1Weight : 0.0f);
    float3 F0 = lerp(baseDielectricF0, albedo, metallic);
    float3 H = normalize(V + L);
    float NdotH = max(dot(N, H), 0.0f);
    float HdotV = max(dot(H, V), 0.0f);

    float D = DistributionGGX(NdotH, roughness);
    float G = GeometrySmith(NdotV, NdotL, roughness);
    float3 F = FresnelSchlick(HdotV, F0);

    float3 kS = F;
    float3 kD = (1.0f - kS) * (1.0f - metallic);
    float3 specular = (D * G * F) / max(4.0f * NdotV * NdotL, 0.001f);
    float3 diffuse = kD * albedo * (1.0f / PI);

    float3 topTrans = 1.0f;
    if (gAtmoEnabled != 0)
    {
        float topRadius = PLANET_RADIUS_KM + max(gAtmosphereHeightKm, 10.0f);
        float2 tUv = TransmittanceParamsToUv(PLANET_RADIUS_KM + 0.05f, max(L.y, -0.05f), topRadius);
        topTrans = gTransmittanceLUT.SampleLevel(gLinearClamp, tUv, 0).rgb;
    }

    float3 sunIrradiance = (gSunEnabled != 0) ? (gSunColorIntensity * topTrans) : 0.0f;

    // Cloud Shadow Map transmittance (soft shadows projected by volumetric clouds onto terrain & objects)
    float2 snapOrigin = floor(gCameraPos.xz / 16.0f) * 16.0f;
    float halfCloudShadowExtent = max(gCloudShadowDist, 200.0f);
    float2 cloudShadowUv = ((input.WorldPos.xz - snapOrigin) / (halfCloudShadowExtent * 2.0f)) + 0.5f;
    float cloudShadow = 1.0f;
    if (all(cloudShadowUv >= 0.005f) && all(cloudShadowUv <= 0.995f))
    {
        float rawCloudTrans = gCloudShadowMap.SampleLevel(gLinearClamp, cloudShadowUv, 0);
        // Smooth edge fade toward boundary of cloud shadow coverage
        float edge = max(abs(cloudShadowUv.x - 0.5f), abs(cloudShadowUv.y - 0.5f)) * 2.0f;
        float edgeFaded = lerp(rawCloudTrans, 1.0f, smoothstep(0.82f, 1.0f, edge));
        cloudShadow = lerp(1.0f, edgeFaded, saturate(gCloudShadowIntensity));
    }

    float combinedShadow = shadow * cloudShadow;
    float3 directLighting = (diffuse + specular) * sunIrradiance * NdotL * combinedShadow;
    if (isLeaf && gSunEnabled != 0)
    {
        float viewDotBack = pow(saturate(dot(-L, V)), 3.0f);
        float wrapBack = saturate(dot(-N, L) * 0.55f + 0.35f);
        float sss = (viewDotBack * 0.45f + wrapBack * 0.18f) * (0.30f + 0.70f * combinedShadow);
        float3 leafSssColor = albedo * float3(1.18f, 1.42f, 0.55f);
        directLighting += leafSssColor * sunIrradiance * sss * 0.24f;
    }

    // Clear coat is an energy-conserving dielectric lobe layered over the base material.
    float coatRoughness = layer1ClearCoatRoughness;
    float coatFresnel = 0.04f + 0.96f * pow(1.0f - HdotV, 5.0f);
    float coatD = DistributionGGX(NdotH, coatRoughness);
    float coatG = GeometrySmith(NdotV, NdotL, coatRoughness);
    float coatSpec = (coatD * coatG * coatFresnel) / max(4.0f * NdotV * NdotL, 0.001f);
    directLighting = directLighting * (1.0f - layer1ClearCoat * coatFresnel) + coatSpec * layer1ClearCoat * sunIrradiance * NdotL * combinedShadow;

    // 3. Global Illumination & Image Based Lighting (gently modulated by sky cloud cover)
    float skyCoverAtten = lerp(1.0f, 0.72f, saturate(gCloudCoverage));
    float3 skyDiffuse = EvaluateSkySH(N) * gSkyIrradianceIntensity * skyCoverAtten;
    float3 probeDiffuse = EvaluateProbesIrradiance(input.WorldPos, N);
    float3 lightmapIrrad = (gHasLightmap != 0)
        ? gLightmapAtlas.SampleLevel(gLinearClamp, input.LightmapUv * gLightmapScaleOffset.xy + gLightmapScaleOffset.zw, 0).rgb
        : skyDiffuse;

    float3 indirectDiffuse = 0.0f;
    if (gGiMode == 1) // Sky Irradiance
    {
        indirectDiffuse = skyDiffuse;
    }
    else if (gGiMode == 2) // Baked Probes
    {
        indirectDiffuse = (gProbeCount > 0) ? probeDiffuse : skyDiffuse;
    }
    else if (gGiMode == 3) // SSGI + Sky floor
    {
        float3 ssgi = ComputeSSGI(screenUv, input.WorldPos, N);
        indirectDiffuse = skyDiffuse * 0.45f + ssgi;
    }
    else if (gGiMode == 4) // Hybrid (without double-counting)
    {
        float3 baseGi = (gHasLightmap != 0 && gIsStatic != 0 && gLightingMode != 0)
            ? lightmapIrrad
            : ((gProbeCount > 0) ? lerp(skyDiffuse, probeDiffuse, 0.72f) : skyDiffuse);
        float3 ssgi = ComputeSSGI(screenUv, input.WorldPos, N) * 0.45f;
        indirectDiffuse = baseGi + ssgi;
    }

    // Specular IBL from SkyViewLUT along reflection vector R (roughness-convolved towards sky diffuse irradiance to prevent wet look on rough soil)
    float3 R = reflect(-V, N);
    float2 reflUv = SkyViewDirToUv(R, L);
    float3 skySpecDir = (gAtmoEnabled != 0)
        ? gSkyViewLUT.SampleLevel(gLinearClamp, reflUv, 0).rgb * 0.42f
        : float3(0.05f, 0.06f, 0.08f);
    float3 skySpecEnv = lerp(skySpecDir, skyDiffuse * 0.45f, saturate(roughness * roughness)) * pow(saturate(1.05f - roughness), 1.55f);
    float3 F_ibl = FresnelSchlickRoughness(NdotV, F0, roughness);
    float3 kD_ibl = (1.0f - F_ibl) * (1.0f - metallic);
    float specOcc = ComputeSpecularOcclusion(NdotV, ao, roughness);

    float3 indirectLighting = (kD_ibl * albedo * indirectDiffuse * gBounceIntensity * ao + F_ibl * skySpecEnv * specOcc) * gIndirectIntensity;

    // 4. Lighting Mode combination (0=Realtime, 1=Baked, 2=Mixed)
    float3 totalHdr = 0.0f;
    if (gLightingMode == 1 && gHasLightmap != 0 && gIsStatic != 0)
    {
        // Pure Baked for static surfaces
        totalHdr = albedo * lightmapIrrad * ao + F_ibl * skySpecEnv * ao + gEmissiveColor;
    }
    else if (gLightingMode == 2 && gHasLightmap != 0 && gIsStatic != 0)
    {
        // Mixed: Realtime sun + shadows + baked indirect lightmap (no double counting of direct sun)
        totalHdr = directLighting + (kD_ibl * albedo * lightmapIrrad * gIndirectIntensity * ao) + F_ibl * skySpecEnv * ao + gEmissiveColor;
    }
    else
    {
        totalHdr = directLighting + indirectLighting + lerp(gEmissiveColor, layer1Emissive, layer1Weight);
    }

    // Serra road finishes. The secondary UV identifies this kit and its surface.
    if(gObjectMaterialMode==1 && input.LightmapUv.x < -1.99 && gWorld._44>0){
        float surface=input.LightmapUv.y;
        if(abs(surface-7)<.1)totalHdr+=albedo*.94;
        if(abs(surface-9)<.1){
            float2 bay=input.WorldPos.xz;
            float footprint=max(length(ddx(bay)),length(ddy(bay)));
            float2 wind=float2(.82,.57);
            float2 p=bay*.048+wind*gTime*.038;
            float gust=TerrainValueNoise2D(p*.35);
            float2 slope=0;
            // Directional swell plus decorrelated capillary ripples, filtered by pixel footprint.
            [unroll] for(int octave=0;octave<6;octave++){
                float freq=.062*exp2(octave*1.46);
                float2 axis=float2(-wind.y,wind.x);
                float2 uv=float2(dot(bay,wind),dot(bay,axis)*.52)*freq;
                uv+=float2(-.56,.19)*sqrt(freq)*gTime+octave*17.31;
                float2 d=TerrainValueNoise2DGrad(uv).yz;
                slope+=(wind*d.x+axis*d.y*.52)*(.034+.006*octave)*(1-smoothstep(.28,1.12,footprint*freq));
                wind=mul(float2x2(.798,-.603,.603,.798),wind);
            }
            float2 smallWaves=gLayer1Normal.SampleGrad(gAniso8,bay*.039+float2(.012,-.004)*gTime,ddx(bay)*.039,ddy(bay)*.039).xy*2-1;
            slope=slope*(.6+.73*gust)+smallWaves*.16;
            float3 wn=normalize(float3(slope.x,1,slope.y));
            float3 ray=reflect(-V,wn);
            float fres=.022+.978*pow(1-saturate(dot(V,wn)),5);
            float3 sky=lerp(float3(1.55,1.8,2.1),float3(.17,.41,.69),saturate(ray.y*1.8));
            float cloud=TerrainValueNoise2D(ray.xz*8/max(.18,ray.y)+gTime*.011);
            sky=lerp(sky,float3(1.4,1.47,1.51),smoothstep(.34,.83,cloud)*.62);
            float crossing=-bay.x/(abs(ray.x)>.001?ray.x:.001);
            float2 hit=float2(-31,bay.y)+ray.yz*crossing;
            float dz=abs(hit.y+150);
            if(crossing>0 && dz<290){
                float tower=abs(dz-170);
                float arch=7+42*pow(dz/170,2);
                float silhouette=min(abs(hit.x+.5)-1.15,max(tower-1.7,hit.x-49));
                if(dz<170) silhouette=min(silhouette,abs(hit.x-arch)-.36);
                sky=lerp(float3(.15,.22,.24),sky,smoothstep(-.5,.5,silhouette));
            }
            float shoal=smoothstep(209,259,abs(bay.y+150)-14*sin(bay.x*.019)-7*cos(bay.x*.056));
            float3 water=lerp(float3(.064,.24,.215),float3(.16,.31,.216),shoal);
            water*=.84+.26*gust+.16*dot(wn,L);
            float glint=pow(saturate(dot(ray,L)),360)*4.5;
            totalHdr=lerp(water*(1.35+1.3*combinedShadow),sky,.14+.65*fres)+glint*combinedShadow;
            totalHdr+=.09*albedo;
        }
        if(abs(surface-2)<.1 || abs(surface-8)<.1){
            totalHdr+=albedo*(surface<3?2.3:2.55);
        }
        float3 wp=input.WorldPos;
        if(surface<.5){
            float x=abs(input.TexCoord.x*5);
            float tracks=abs(abs(frac((x-.6)/4.15)-.5)*4.15-.82);
            float wear=exp(-tracks*tracks*5);
            float streak=sin(x*48+sin(wp.z*.16))*.018+.03*sin(x*17+sin(wp.z*.06));
            totalHdr*=1-.115*wear+streak+.04*sin(wp.z*.38+x);
        }else if(abs(surface-1)<.1){
            float joint=abs(frac(wp.y*.45+wp.z*.0001)-.5);
            totalHdr*=lerp(.8,1,smoothstep(0,.009,joint));
        }else if(surface>2.5 && surface<4.5){
            totalHdr*=.87+.06*sin(wp.z*1.21);
        }
    }
    // Tunnel light strips, tagged by the road mesh in the unused secondary UV.
    if (gIsTerrainChunk == 0 && abs(input.LightmapUv.x + 2)<.001 && gObjectMaterialMode == 1)
    {
        float3 q = float3(abs(input.WorldPos.x)-3, input.WorldPos.y-9.5, frac((input.WorldPos.z+2)*0.1)-0.5);
        q.z *= 10;
        float attenuation = 1 / (1 + dot(q,q)*0.035);
        totalHdr += albedo * (float3(.64,.7,.79) + float3(3.1,2.7,2.2)*attenuation);
    }

    // 5. Aerial Perspective (distance haze matching sky scattering)
    if (gAtmoEnabled != 0 && gAerialPerspective > 0.001f && gDebugView == 0)
    {
        float distKm = length(input.WorldPos - gCameraPos) * 0.001f;
        float3 viewDir = normalize(input.WorldPos - gCameraPos);
        float2 skyUv = SkyViewDirToUv(viewDir, L);
        float3 inScatter = gSkyViewLUT.SampleLevel(gLinearClamp, skyUv, 0).rgb;
        float extinction = 1.0f - exp(-distKm * 0.14f * gAerialPerspective);
        totalHdr = lerp(totalHdr, inScatter, saturate(extinction * 0.65f));
    }

    // 6. Debug Views (0..13)
    if (gDebugView == 1)  return float4(albedo * 10.0f, 1.0f); // Unlit
    if (gDebugView == 2)  return float4(albedo * 8.0f, 1.0f); // Albedo
    if (gDebugView == 3)  return float4((N * 0.5f + 0.5f) * 8.0f, 1.0f); // Normals
    if (gDebugView == 4)  { float d = saturate(input.ViewDepth / 300.0f); return float4(d, d, d, 1.0f) * 8.0f; } // Depth
    if (gDebugView == 5)  return float4(roughness, roughness, roughness, 1.0f) * 8.0f; // Roughness
    if (gDebugView == 6)  return float4(metallic, metallic, metallic, 1.0f) * 8.0f; // Metallic
    if (gDebugView == 7)  return float4(directLighting, 1.0f); // Direct Lighting
    if (gDebugView == 8)  return float4(indirectLighting, 1.0f); // Indirect Lighting
    if (gDebugView == 9)  return float4(ao, ao, ao, 1.0f) * 8.0f; // Ambient Occlusion
    if (gDebugView == 10)
    {
        float3 cColors[4] = {
            float3(0.2f, 0.85f, 0.3f),
            float3(0.95f, 0.85f, 0.15f),
            float3(0.95f, 0.45f, 0.15f),
            float3(0.85f, 0.2f, 0.25f)
        };
        float3 cTint = cColors[clamp(cascadeIdx, 0, 3)];
        return float4(cTint * (0.35f + 0.65f * shadow) * 8.0f, 1.0f); // Shadow Cascades
    }
    if (gDebugView == 11) return float4(lightmapIrrad, 1.0f); // Lightmaps
    if (gDebugView == 68) return float4(layer1Albedo * 8.0f, 1.0f); // MaterialBaseColor
    if (gDebugView == 69) return float4((layer1Normal * 0.5f + 0.5f) * 8.0f, 1.0f); // MaterialNormalMap
    if (gDebugView == 70) return float4(layer1Roughness.xxx * 8.0f, 1.0f); // MaterialRoughness
    if (gDebugView == 71) return float4(metallic.xxx * 8.0f, 1.0f); // MaterialMetallic
    if (gDebugView == 72) return float4(layer1Ao.xxx * 8.0f, 1.0f); // MaterialAo
    if (gDebugView == 73) return float4(layer1Height.xxx * 8.0f, 1.0f); // MaterialHeight
    if (gDebugView == 74) return float4(layer1Weight > 0.5f ? float3(0.75f, 0.45f, 0.2f) : float3(0.25f, 0.45f, 0.75f), 1.0f) * 8.0f; // MaterialIds
    if (gDebugView == 75) return float4(layer1Weight.xxx * 8.0f, 1.0f); // MaterialWeightMaps
    if (gDebugView == 76) return float4(layer1Weight, 1.0f - layer1Weight, 0.1f, 1.0f) * 8.0f; // MaterialLayerWeights
    if (gDebugView == 77) return float4(frac(layer1UvDebug), 0.0f, 1.0f) * 8.0f; // MaterialTexCoords
    if (gDebugView == 78) return float4(layer1TriplanarBlendDebug, 1.0f - layer1TriplanarBlendDebug, 0.1f, 1.0f) * 8.0f; // MaterialTriplanarWeights
    if (gDebugView == 79) return float4(layer1StochasticCellDebug, 1.0f) * 8.0f; // MaterialStochasticTiles
    if (gDebugView == 104) return float4(saturate(layer1FootprintLodDebug / max((float)materialMipCount, 1.0f)).xxx * 8.0f, 1.0f); // MaterialFootprintLod
    if (gDebugView == 105) return float4(layer1ScaleWeightsDebug * 8.0f, 1.0f); // MaterialScaleWeights
    // These debug outputs pass through the HDR tone mapper. Center and amplify
    // low-amplitude helper-map variation so the diagnostic is readable without
    // changing the material's actual sampled values or final shading.
    if (gDebugView == 106) return float4(saturate(0.5f.xxx + (layer1MesoDebug - 0.5f.xxx) * 8.0f) * 8.0f, 1.0f); // MaterialMesoStructure
    if (gDebugView == 107) return float4(saturate(0.5f.xxx + (layer1RegionalDebug - 0.5f.xxx) * 8.0f) * 8.0f, 1.0f); // MaterialRegionalStructure
    if (gDebugView == 108) return float4(saturate(0.5f.xxx + (layer1MacroStructureDebug - 0.5f.xxx) * 8.0f) * 8.0f, 1.0f); // MaterialMacroStructure
    if (gDebugView == 109) return float4(saturate(layer1NormalVarianceDebug).xxx * 8.0f, 1.0f); // MaterialNormalVariance
    if (gDebugView == 110) return float4(0.18f, 0.90f, 0.35f, 1.0f) * 8.0f; // Coverage (solid green = covered pixel)
    if (gDebugView == 111) return float4(layer1NearAlbDebug * 8.0f, 1.0f); // MaterialPhysicalAlbedo (isolated physical albedo)
    if (gDebugView == 112) return float4(layer1MesoFactorDebug * 4.0f, 1.0f); // MaterialMesoFactor
    if (gDebugView == 113) return float4(layer1RegionalFactorDebug * 4.0f, 1.0f); // MaterialRegionalFactor
    if (gDebugView == 114) return float4(layer1MacroFactorDebug * 4.0f, 1.0f); // MaterialMacroFactor
    if (gDebugView == 115) { float dLin = saturate(input.ViewDepth / 3000.0f); return float4(dLin, dLin, dLin, 1.0f) * 8.0f; } // DepthLinearized
    if (gDebugView == 116) return float4(layer1MultiLayerMaskDebug * 8.0f, 1.0f); // MaterialMultiLayerMask (R=Gravel, G=Sediment, B=Rock)
    if (gDebugView == 117) return float4(saturate(float3(v34LayerW0, v34LayerW2 + v34LayerW1, v34LayerW3 + v34LayerW4)) * 8.0f, 1.0f); // MaterialHeightBlend
    if (gDebugView == 118) return float4(lerp(float3(0.12f, 0.72f, 0.30f), float3(0.92f, 0.25f, 0.15f), v34SlopeDebug) * 8.0f, 1.0f); // MaterialSlopeMask
    if (gDebugView == 119) return float4(lerp(float3(0.10f, 0.25f, 0.75f), float3(0.95f, 0.85f, 0.45f), v34AltDebug) * 8.0f, 1.0f); // MaterialAltitudeMask
    if (gDebugView == 120) return float4(lerp(float3(0.12f, 0.45f, 0.90f), float3(0.95f, 0.35f, 0.12f), v34CurvDebug) * 8.0f, 1.0f); // MaterialCurvatureMask
    if (gDebugView == 121) return float4(v34LayerW0.xxx * 8.0f, 1.0f); // MaterialLayer0Weight
    if (gDebugView == 122) return float4(v34LayerW1.xxx * 8.0f, 1.0f); // MaterialLayer1Weight
    if (gDebugView == 123) return float4(v34LayerW2.xxx * 8.0f, 1.0f); // MaterialLayer2Weight
    if (gDebugView == 124) return float4(v34LayerW3.xxx * 8.0f, 1.0f); // MaterialLayer3Weight
    if (gDebugView == 125) return float4(v34LayerW4.xxx * 8.0f, 1.0f); // MaterialLayer4Weight
    if (gDebugView == 126) return float4((normalize(input.WorldTangent.xyz) * 0.5f + 0.5f) * 8.0f, 1.0f); // MeshTangents
    if (gDebugView == 127)
    {
        float3 bVis = normalize(cross(normalize(input.WorldNormal), normalize(input.WorldTangent.xyz))) * (input.WorldTangent.w < 0.0f ? -1.0f : 1.0f);
        return float4((bVis * 0.5f + 0.5f) * 8.0f, 1.0f); // MeshBitangents
    }
    if (gDebugView == 128) return float4((input.WorldTangent.w < 0.0f ? float3(0.95f, 0.20f, 0.75f) : float3(0.15f, 0.85f, 0.35f)) * 8.0f, 1.0f); // MeshTbnOrientation
    if (gDebugView == 129) return float4(lerp(float3(0.15f, 0.75f, 0.30f), float3(0.95f, 0.22f, 0.15f), saturate((v34BranchCount - 1.0f) / 4.0f)) * 8.0f, 1.0f); // ShaderBranchDiagnostics
    if (gDebugView == 80) return float4(layer1MacroDebug.xxx * 4.0f, 1.0f); // MaterialMacroVariation
    if (gDebugView == 81) { float mipL = gLayer1Albedo.CalculateLevelOfDetail(gAniso8, layer1UvDebug); return float4(saturate(mipL / 12.0f), 1.0f - saturate(mipL / 12.0f), 0.1f, 1.0f) * 8.0f; } // MaterialMipLevels
    if (gDebugView == 82) { float bDist = (gTerrainBrushHitValid != 0) ? saturate(1.0f - length(input.WorldPos.xz - gTerrainBrushWorldPos.xz) / max(gTerrainBrushRadius, 0.5f)) : 0.0f; return float4(bDist, 0.4f * layer1Weight, 0.2f, 1.0f) * 8.0f; } // MaterialBrushInfluence
    if (gDebugView == 83) return float4(layer1Weight > 0.01f ? float3(0.2f, 0.85f, 0.35f) : float3(0.15f, 0.25f, 0.85f), 1.0f) * 8.0f; // MaterialComplexity
    if (gDebugView == 84) return float4(layer1DetailNrmDebug, 1.0f) * 8.0f; // MaterialDetailNormal
    if (gDebugView == 85) return float4(layer1NearAlbDebug, 1.0f) * 8.0f; // MaterialNearScale
    if (gDebugView == 86) return float4(layer1MedAlbDebug, 1.0f) * 8.0f; // MaterialMediumScale
    if (gDebugView == 87) return float4(layer1MacroColDebug, 1.0f) * 8.0f; // MaterialMacroScale
    if (gDebugView == 88) return float4(saturate(abs(layer1DdxDebug) * 80.0f), 0.2f, 1.0f) * 8.0f; // MaterialTextureDerivatives
    if (gDebugView == 89) return float4(layer1PomOffsetDebug.xxx * 8.0f, 1.0f); // MaterialPomDepth
    if (gDebugView == 90) { float lodS = gLayer1Albedo.CalculateLevelOfDetailUnclamped(gAniso8, layer1UvDebug); return float4(saturate(lodS / 12.0f), saturate(1.0f - lodS / 12.0f), 0.2f, 1.0f) * 8.0f; } // MaterialTextureLod
    if (gDebugView >= 91 && gDebugView <= 103)
    {
        // Diagnostic only: force an exact normal-map mip so its filtered content
        // can be compared without changing the renderer's normal LOD policy.
        float forcedMip = (float)(gDebugView - 91);
        float3 forcedNormal = DecodeBc5Normal(gLayer1Normal.SampleLevel(gAniso16, layer1UvDebug, forcedMip));
        return float4(forcedNormal * 0.5f + 0.5f, 1.0f);
    }
    if (gDebugView == 12) return float4(probeDiffuse, 1.0f); // Light Probes
    if (gDebugView == 13)
    {
        float lum = dot(totalHdr, float3(0.2126f, 0.7152f, 0.0722f));
        float3 heat = lerp(float3(0.05f, 0.2f, 0.8f), float3(0.95f, 0.25f, 0.1f), saturate(lum / 30.0f));
        return float4(heat * 8.0f, 1.0f); // HDR Luminance
    }

    // 7. Landscape / Terrain Debug Views (56..67)
    if (gDebugView == 56) // TerrainHeightmap
    {
        float hNorm = saturate((input.WorldPos.y - gTerrainHeightRange.x) / max(gTerrainHeightRange.y - gTerrainHeightRange.x, 1.0f));
        float3 hCol = hNorm < 0.35f
            ? lerp(float3(0.06f, 0.18f, 0.55f), float3(0.18f, 0.65f, 0.32f), hNorm / 0.35f)
            : (hNorm < 0.72f
                ? lerp(float3(0.18f, 0.65f, 0.32f), float3(0.75f, 0.52f, 0.22f), (hNorm - 0.35f) / 0.37f)
                : lerp(float3(0.75f, 0.52f, 0.22f), float3(0.96f, 0.96f, 0.98f), (hNorm - 0.72f) / 0.28f));
        return float4(hCol * 8.0f, 1.0f);
    }
    if (gDebugView == 57) // TerrainWireframe (shaded + bright contour aid on wireframe pass)
    {
        return float4((albedo * 0.45f + float3(0.12f, 0.65f, 0.98f) * 0.55f) * 8.0f, 1.0f);
    }
    if (gDebugView == 58) // TerrainNormals
    {
        return float4((N * 0.5f + 0.5f) * 8.0f, 1.0f);
    }
    if (gDebugView == 59) // TerrainSlope
    {
        float slopeCos = saturate(N.y);
        float slopeDeg = degrees(acos(slopeCos));
        float3 sCol = slopeDeg < 15.0f
            ? lerp(float3(0.12f, 0.72f, 0.30f), float3(0.90f, 0.80f, 0.16f), slopeDeg / 15.0f)
            : (slopeDeg < 35.0f
                ? lerp(float3(0.90f, 0.80f, 0.16f), float3(0.92f, 0.32f, 0.12f), (slopeDeg - 15.0f) / 20.0f)
                : lerp(float3(0.92f, 0.32f, 0.12f), float3(0.85f, 0.10f, 0.45f), saturate((slopeDeg - 35.0f) / 35.0f)));
        return float4(sCol * (0.45f + 0.55f * saturate(dot(N, L))) * 8.0f, 1.0f);
    }
    if (gDebugView == 60) // TerrainChunks
    {
        uint hash = (uint)(abs(gTerrainChunkX) * 73856093u ^ abs(gTerrainChunkZ) * 19349663u);
        float3 chCol = gIsTerrainChunk != 0
            ? float3(0.25f + 0.65f * ((hash & 7u) / 7.0f), 0.25f + 0.65f * (((hash >> 3) & 7u) / 7.0f), 0.25f + 0.65f * (((hash >> 6) & 7u) / 7.0f))
            : albedo * 0.35f;
        return float4(chCol * (0.45f + 0.55f * max(N.y, 0.2f)) * 8.0f, 1.0f);
    }
    if (gDebugView == 61) // TerrainLod
    {
        float3 lodColors[4] = {
            float3(0.18f, 0.85f, 0.35f),
            float3(0.92f, 0.82f, 0.18f),
            float3(0.95f, 0.48f, 0.14f),
            float3(0.88f, 0.18f, 0.24f)
        };
        float3 lc = gIsTerrainChunk != 0 ? lodColors[clamp(gTerrainChunkLod, 0, 3)] : albedo * 0.35f;
        return float4(lc * (0.45f + 0.55f * max(N.y, 0.2f)) * 8.0f, 1.0f);
    }
    if (gDebugView == 62) // TerrainDirtyRegions
    {
        bool insideDirty = (gTerrainDirtyWorldRectXZ.z > gTerrainDirtyWorldRectXZ.x) &&
            (input.WorldPos.x >= gTerrainDirtyWorldRectXZ.x && input.WorldPos.x <= gTerrainDirtyWorldRectXZ.z &&
             input.WorldPos.z >= gTerrainDirtyWorldRectXZ.y && input.WorldPos.z <= gTerrainDirtyWorldRectXZ.w);
        float3 dCol = insideDirty ? float3(0.95f, 0.22f, 0.78f) : (albedo * 0.5f * (0.35f + 0.65f * max(N.y, 0.2f)));
        return float4(dCol * 8.0f, 1.0f);
    }
    if (gDebugView == 63) // TerrainBrushInfluence
    {
        float dist = length(input.WorldPos.xz - gTerrainBrushWorldPos.xz);
        float w = (gTerrainBrushHitValid != 0) ? saturate(1.0f - dist / max(gTerrainBrushRadius, 0.25f)) : 0.0f;
        float3 bCol = lerp(albedo * 0.45f, float3(0.18f, 0.68f, 1.0f), w * w * (3.0f - 2.0f * w));
        return float4(bCol * 8.0f, 1.0f);
    }
    if (gDebugView == 64) // TerrainRaycastHit
    {
        float dist = length(input.WorldPos.xz - gTerrainBrushWorldPos.xz);
        float ring = (gTerrainBrushHitValid != 0 && abs(dist - gTerrainBrushRadius) < 0.75f) ? 1.0f : 0.0f;
        float dotC = (gTerrainBrushHitValid != 0 && dist < 1.25f) ? 1.0f : 0.0f;
        float3 rCol = lerp(albedo * 0.55f, float3(0.15f, 0.95f, 0.65f), max(ring, dotC));
        return float4(rCol * 8.0f, 1.0f);
    }
    if (gDebugView == 65) // TerrainCollision
    {
        float2 gx = abs(frac(input.WorldPos.xz / 4.0f) - 0.5f);
        float gridLine = step(0.45f, max(gx.x, gx.y));
        float3 cCol = lerp(float3(0.12f, 0.35f, 0.42f), float3(0.28f, 0.92f, 0.75f), gridLine) * (0.45f + 0.55f * max(N.y, 0.2f));
        return float4(cCol * 8.0f, 1.0f);
    }
    if (gDebugView == 66) // TerrainBounds
    {
        float edgeDist = min(
            min(abs(input.WorldPos.x - gTerrainWorldRectXZ.x), abs(input.WorldPos.x - gTerrainWorldRectXZ.z)),
            min(abs(input.WorldPos.z - gTerrainWorldRectXZ.y), abs(input.WorldPos.z - gTerrainWorldRectXZ.w)));
        float edgeHighlight = 1.0f - smoothstep(0.0f, 6.0f, edgeDist);
        float3 boundCol = lerp(albedo * 0.5f, float3(1.0f, 0.65f, 0.12f), edgeHighlight);
        return float4(boundCol * 8.0f, 1.0f);
    }
    if (gDebugView == 67) // TerrainErosionFlow
    {
        float slope = 1.0f - saturate(N.y);
        float flowHint = saturate(slope * 3.5f);
        float3 fCol = lerp(float3(0.18f, 0.22f, 0.28f), float3(0.12f, 0.65f, 0.98f), flowHint);
        return float4(fCol * 8.0f, 1.0f);
    }

    if(gWorld._44<0 && input.TexCoord.y>=0) totalHdr+=albedo*sunIrradiance*(0.026+0.08*saturate(-dot(N,L)));
    if(gBeam.w>0 && gDebugView==0){
        float3 ray=input.WorldPos-gCameraPos;
        float len=max(length(ray),.01);
        ray/=len;
        float energy=0, haze=0;
        [unroll] for(int light=0;light<2;light++){
            float3 lamp=light==0?gLampLeft.xyz:gLampRight.xyz;
            float3 d=input.WorldPos-lamp;
            float z=dot(d,gBeam.xyz);
            float3 radial=d-z*gBeam.xyz;
            float radius=.15+.33*max(z,0);
            float spot=saturate(1-dot(radial,radial)/(radius*radius));
            energy+=step(.01,z)*spot*spot*saturate(dot(N,-normalize(d)))*460/(1+dot(d,d));
            float nearT=max(0,dot(lamp-gCameraPos,ray)-22);
            float farT=min(len,nearT+46);
            float ds=max(0,farT-nearT)/20;
            [loop] for(int j=0;j<20;j++){
                float3 q=gCameraPos+ray*(nearT+(j+.5)*ds)-lamp;
                float t=dot(q,gBeam.xyz);
                float3 side=q-t*gBeam.xyz;
                float r=.17+.26*max(0,t);
                float f=saturate(1-dot(side,side)/(r*r));
                haze+=step(0,t)*f*f*ds*.5/(1+.14*t*t);
            }
        }
        totalHdr+=float3(.88,.94,1)*(albedo*energy+haze);
    }
    return float4(totalHdr, 1.0f);
}
