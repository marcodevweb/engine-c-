using System.Numerics;
using System.Runtime.InteropServices;

namespace Engine.Graphics.D3D12;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct AtmosphereParamsCbData
{
    public Vector3 RayleighScattering;
    public float RayleighDensityKm;
    public float MieScattering;
    public float MieAbsorption;
    public float MieAnisotropy;
    public float AtmosphereHeightKm;
    public Vector3 OzoneAbsorption;
    public float SkyIntensity;
    public Vector3 GroundAlbedo;
    public float AerialPerspective;
    public Vector3 SunDirToSky;
    public float SunAngularDiameterRad;
    public Vector3 SunIlluminance;
    public int AtmoQuality;
    private fixed byte _pad[160]; // 96 + 160 = 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct ShadowFrameCbData
{
    public Matrix4x4 LightViewProj;
    public Vector3 LightDir;
    public float NormalBias;
    private fixed byte _pad[176]; // 80 + 176 = 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct ShadowObjectCbData
{
    public Matrix4x4 World;
    public Vector4 NormalMatrixRow0;
    public Vector4 NormalMatrixRow1;
    public Vector4 NormalMatrixRow2;
    private fixed byte _pad[144]; // 64 + 48 + 144 = 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct NormalPrepassFrameCbData
{
    public Matrix4x4 ViewProj;
    private fixed byte _pad[192]; // 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct NormalPrepassObjectCbData
{
    public Matrix4x4 World;
    public Vector4 RoughnessPad;
    public Vector4 NormalMatrixRow0;
    public Vector4 NormalMatrixRow1;
    public Vector4 NormalMatrixRow2;
    private fixed byte _pad[128]; // 80 + 48 + 128 = 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct AoParamsCbData
{
    public Matrix4x4 InvProj;
    public Matrix4x4 View;
    public Matrix4x4 Proj;
    public Vector2 InvResolution;
    public float Radius;
    public float Intensity;
    public float Falloff;
    public float Bias;
    public int Mode;
    public float Time;
    private fixed byte _pad[32]; // 192 + 32 = 224? Wait: 3*64 + 32 = 224 -> pad 32 = 256!
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct LitFrameCbData
{
    public Matrix4x4 ViewProj;       // 64
    public Matrix4x4 View;           // 128
    public Matrix4x4 Proj;           // 192
    public Matrix4x4 InvProj;        // 256
    public Matrix4x4 CascadeViewProj0; // 320
    public Matrix4x4 CascadeViewProj1; // 384
    public Matrix4x4 CascadeViewProj2; // 448
    public Matrix4x4 CascadeViewProj3; // 512
    public Vector4 CascadeSplits;    // 528
    public Vector3 CameraPos;
    public float Time;               // 544
    public Vector3 SunDirToSky;
    public int SunEnabled;           // 560
    public Vector3 SunColorIntensity;
    public int CastShadows;          // 576
    public float ShadowBias;
    public float NormalBias;
    public float ShadowStrength;
    public float ShadowSoftness;     // 592
    public float ShadowDistance;
    public int CascadeCount;
    public int ShadowFilter;
    public int LightingMode;         // 608
    public int GiMode;
    public int DebugView;
    public int ProbeCount;
    public int HasLightmap;          // 624
    public Vector2 ViewportSize;
    public float IndirectIntensity;
    public float SkyIrradianceIntensity; // 640
    public float SsgiIntensity;
    public float SsgiDistance;
    public float BounceIntensity;
    public int AtmoEnabled;          // 656
    public float CloudShadowDist;
    public float CloudCoverage;
    public float CloudShadowIntensity; // 668
    public int TerrainBrushHitValid;     // 672
    public Vector3 TerrainBrushWorldPos;
    public float TerrainBrushRadius;     // 688
    public Vector4 TerrainWorldRectXZ;   // 704
    public Vector4 TerrainDirtyWorldRectXZ; // 720
    public Vector2 TerrainHeightRange;
    public int HasPaintedPbrLayer;
    public float Layer1BaseColorStrength; // 736
    public Vector3 Layer1Tint;
    public float Layer1RoughnessScale;   // 752
    public float Layer1Metallic;
    public float Layer1AoStrength;
    public float Layer1NormalStrength;
    public float Layer1HeightStrength;   // 768
    public float Layer1ParallaxStrength;
    public float Layer1PhysicalSizeMeters;
    public float Layer1ScaleX;
    public float Layer1ScaleY;           // 784
    public float Layer1RotationRad;
    public float Layer1OffsetX;
    public float Layer1OffsetY;
    public int Layer1TriplanarEnabled;   // 800
    public float Layer1TriplanarSharpness;
    public int Layer1AntiTilingEnabled;
    public float Layer1AntiTilingIntensity;
    public float Layer1StochasticBlend;  // 816
    public int Layer1RandomRotation;
    public int Layer1MacroEnabled;
    public float Layer1MacroStrength;
    public float Layer1MacroScaleMeters; // 832
    public float Layer1MicroStrength;
    public int Layer1PomSamples;
    public float Layer1PomMaxDistMeters;
    public float Layer1Saturation;         // 848
    public float Layer1Contrast;
    public float Layer1MicroScaleMeters;
    public float Layer1MediumScaleMeters;
    public float Layer1MicroMaxDist;       // 864
    public float Layer1NearFadeEnd;
    public float Layer1MediumFadeEnd;
    public float Layer1DetailNormalStrength;
    public float Layer1ContrastPreservation; // 880
    public float Layer1DomainWarpStrength;
    public float Layer1SlopeVariation;
    public float Layer1MipBias;
    public int Layer1AnisotropicLevel;     // 896
    public int Layer1PomSelfShadow;
    public float Layer1MacroMaterialStrength;
    public float Layer1MacroColorContrast; // 912
    public float Layer1MacroNormalStrength;
    public float Layer1SedimentVariation;
    public float Layer1ErosionVariation;
    public float Layer1MediumDetailStrength; // 928
    public float Layer1DistContrastPreservation;
    public float Layer1RoughnessMin;
    public float Layer1RoughnessMax;
    public float Layer1SpecularStrength;   // 944
    public float Layer1NormalVariance;
    public float Layer1MaterialLodBias;
    public float Layer1MesoNormalMaxDist;
    public float Layer1MesoAlbedoAmplitude;
    public float Layer1RegionalAlbedoAmplitude;
    public Vector3 Layer1MaterialMeanBaseColor; // 960
    public float Layer1PhysicalTextureSize;
    public Vector3 Layer1MaterialBaseColorStdDev; // 976
    public float Layer1TextureResolutionWidth;
    public float Layer1TextureResolutionHeight; // 992
    public int Layer1MaterialSeed;
    public int Layer1MaterialCategory;
    public int Layer1MaterialFlags; // 1004
    public float Layer1HeightBlendStrength; // 1008
    public float Layer1MultiLayerStrength; // 1012
    public float Layer1SlopeDistributionStrength; // 1016
    public float Layer1AltitudeDistributionStrength; // 1020
    public int Layer1AntiTilingQuality; // 1024
    public int Layer1PomQuality; // 1028
    private fixed byte _alignCar[8];
    public Vector4 CarLightLeft,CarLightRight,CarBeam;
    private fixed byte _pad[192];
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct LitObjectCbData
{
    public Matrix4x4 World;          // 64
    public Vector3 BaseColor;
    public float Metallic;           // 80
    public float Roughness;
    public float AoFactor;
    public float TileSizeMeters;
    public float LineIntensity;      // 96
    public Vector3 EmissiveColor;
    public int IsCheckerboard;       // 112
    public Vector3 CheckerPrimary;
    public int IsStatic;             // 128
    public Vector3 CheckerSecondary;
    public int CastObjectShadows;    // 144
    public Vector4 LightmapScaleOffset; // 160
    public int IsTerrainChunk;
    public int TerrainChunkX;
    public int TerrainChunkZ;
    public int TerrainChunkLod;      // 176
    public int TriplanarCheckerboard;
    public int UseSharedPbrMaterial;
    public int ObjectMaterialMode;   // 0=scalar/terrain, 1=dedicated object PBR textures, 2=shared Layer1
    public float WorldScaleSign;     // +1 or -1 for negative scale determinant // 192
    public Vector4 NormalMatrixRow0; // 208
    public Vector4 NormalMatrixRow1; // 224
    public Vector4 NormalMatrixRow2; // 240
    public int ObjectHasMetallicMap; // 244
    public int ObjectNormalFlipY;    // 248 (1 = NormalGL Y-up)
    public float ObjectNormalStrength; // 252
    public float ObjectUvScale;        // 256
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct SkyPassCbData
{
    public Matrix4x4 InvViewProj;    // 64
    public Vector3 CameraPos;
    public int AtmoEnabled;          // 80
    public int SunEnabled;
    public int DebugView;
    public float SunHaloIntensity;
    public float SunLimbDarkening;   // 96
    private fixed byte _pad[160];    // 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct ToneMapCbData
{
    public int ExposureMode;
    public float ManualEv100;
    public float AutoExposureEv100;
    public int ToneMapper;
    public Vector3 WhiteBalanceGain;
    public float BloomIntensity;
    public int DebugView;
    private fixed byte _pad[220]; // 36 + 220 = 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct NoiseGenCbData
{
    public uint TexSize;
    public float Seed;
    public float WeatherCoverage;
    public float WeatherScale;
    private fixed byte _pad[240]; // 16 + 240 = 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct BloomCbData
{
    public Vector2 SrcTexelSize;
    public Vector2 DstTexelSize;
    public float BloomThreshold;
    public float BloomRadius;
    public float BloomSoftKnee;
    public float _padBloom;
    private fixed byte _pad[224]; // 32 + 224 = 256 bytes
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct CloudCbData
{
    public Matrix4x4 ViewProj;         // 64
    public Matrix4x4 InvViewProj;      // 128
    public Matrix4x4 PrevViewProj;     // 192

    public Vector3 CameraPos;
    public float Time;                 // 208

    public Vector3 SunDir;
    public float Enabled;              // 224

    public Vector3 SunColor;
    public float Seed;                 // 240

    public Vector2 ViewportSize;
    public Vector2 RenderSize;         // 256

    public float Coverage;
    public float Density;
    public float BaseScale;
    public float DetailScale;          // 272

    public float Erosion;
    public float Turbulence;
    public float WeatherScale;
    public int CloudType;              // 288

    public float BaseAlt;
    public float TopAlt;
    public float MaxDist;
    public float ShadowDist;           // 304

    public float Scattering;
    public float Absorption;
    public float Extinction;
    public float ForwardG;             // 320

    public float BackG;
    public float MultiScatter;
    public float Ambient;
    public float SilverLining;         // 336

    public Vector2 WindOffset;
    public float DetailWindSpeed;
    public float WeatherEvolSpeed;     // 352

    public int SelfShadow;
    public int CastTerrainShadows;
    public float ShadowIntensity;
    public float ShadowSoftness;       // 368

    public int PrimarySteps;
    public int LightSteps;
    public int TemporalEnabled;
    public int EmptySpaceSkip;         // 384

    public int AdaptiveSample;
    public int DebugView;
    public int FrameIndex;
    public float HistoryValid;         // 400

    public float SunHalo;
    public float SunLimbDarkening;
    public int SunOcclusion;
    public float _padCloud0;           // 416

    private fixed byte _pad[96];       // 416 + 96 = 512 bytes (256 * 2)
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct VolumetricCbData
{
    public Matrix4x4 ViewProj;            // 64
    public Matrix4x4 InvViewProj;         // 128
    public Matrix4x4 PrevViewProj;        // 192
    public Matrix4x4 View;                // 256
    public Matrix4x4 PrevView;            // 320
    public Matrix4x4 CascadeViewProj0;    // 384
    public Matrix4x4 CascadeViewProj1;    // 448
    public Matrix4x4 CascadeViewProj2;    // 512
    public Matrix4x4 CascadeViewProj3;    // 576
    public Vector4 CascadeSplits;         // 592

    public Vector3 CameraPos;
    public float Time;                    // 608

    public Vector3 SunDir;
    public float Enabled;                 // 624

    public Vector3 SunColor;
    public int GodRaysEnabled;            // 640

    public Vector3 ScatteringAlbedo;
    public float ScatteringIntensity;     // 656

    public float Absorption;
    public float Extinction;
    public float Anisotropy;
    public float MultiScatter;            // 672

    public float AmbientContrib;
    public int HeightFogEnabled;
    public float FogDensity;
    public float BaseHeight;              // 688

    public float HeightFalloff;
    public float MaxFogDist;
    public int CloudShadowsEnabled;
    public int ObjectShadowsEnabled;      // 704

    public float ShadowStrength;
    public int ShadowFiltering;
    public int DensityNoiseEnabled;
    public float NoiseScale;              // 720

    public float NoiseStrength;
    public float NoiseSpeed;
    public float WindDirRad;
    public float CloudShadowDist;         // 736

    public Vector3 FroxelDims;
    public float NearZ;                   // 752

    public float FarZ;
    public int CascadeCount;
    public int TemporalEnabled;
    public float TemporalBlend;           // 768

    public int JitterEnabled;
    public int HighQualityUpsample;
    public int DebugView;
    public int FrameIndex;                // 784

    public Vector2 ViewportSize;
    public float HistoryValid;
    public float SunShadowDist;           // 800

    public float NearFieldDist;
    public float FarFieldDist;
    public int FarFieldEnabled;
    public float CloudShadowContrast;     // 816

    public float CloudBaseAlt;
    public float CloudTopAlt;
    public float HaloIntensity;
    public float BloomIntensity;          // 832

    public int FogVolumeCount;            // 836
    public float TerrainBaseY;            // 840
    public float SpatialSmoothing;        // 844
    public int InterpolationQuality;      // 848

    public int IntegrationQuality;        // 852
    public int Noise3DRes;                // 856
    public Vector2 _padVolFog2;           // 864

    public Vector3 DominantFogVelocity;   // 876
    public float DeltaTime;               // 880
    public Vector4 TerrainHeightBoundsXZ; // 896
    public int HasTerrainHeightfield;
    public Vector3 _padTerrainHeight;     // 912

    private fixed byte _pad[112];         // 1024 bytes (256 * 4)
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct ProbeGpuStruct
{
    public Vector4 PositionAndRadius;
    public Vector4 Sh0, Sh1, Sh2, Sh3, Sh4, Sh5, Sh6, Sh7, Sh8;
}

internal static class CascadeShadowHelper
{
    public static void ComputeCascades(
        Matrix4x4 cameraView,
        float fovRadians,
        float aspectRatio,
        float nearPlane,
        float maxShadowDistance,
        int cascadeCount,
        float splitLambda,
        int shadowResolution,
        Vector3 dirToSun,
        Matrix4x4[] outViewProj,
        out Vector4 outSplits)
    {
        int count = Math.Clamp(cascadeCount, 1, 4);
        float farPlane = Math.Max(maxShadowDistance, nearPlane + 10f);
        float[] splits = new float[4];

        for (int i = 0; i < count; i++)
        {
            float p = (i + 1) / (float)count;
            float log = nearPlane * MathF.Pow(farPlane / nearPlane, p);
            float uni = nearPlane + (farPlane - nearPlane) * p;
            float d = splitLambda * (log - uni) + uni;
            splits[i] = d;
        }
        for (int i = count; i < 4; i++) splits[i] = farPlane;

        outSplits = new Vector4(splits[0], splits[1], splits[2], splits[3]);

        Matrix4x4.Invert(cameraView, out var invCamView);
        Vector3 lightDir = Vector3.Normalize(-dirToSun);
        Vector3 up = MathF.Abs(lightDir.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitZ;

        Span<Vector3> corners = stackalloc Vector3[8];
        float prevSplit = nearPlane;
        for (int c = 0; c < count; c++)
        {
            float splitNear = prevSplit;
            float splitFar = splits[c];
            prevSplit = splitFar;

            // Compute frustum corners in view space (RH: forward is -Z)
            float tanHalfY = MathF.Tan(fovRadians * 0.5f);
            float tanHalfX = tanHalfY * Math.Max(aspectRatio, 0.1f);

            float xn = splitNear * tanHalfX, yn = splitNear * tanHalfY;
            float xf = splitFar * tanHalfX, yf = splitFar * tanHalfY;

            corners[0] = Vector3.Transform(new Vector3(-xn, -yn, -splitNear), invCamView);
            corners[1] = Vector3.Transform(new Vector3(xn, -yn, -splitNear), invCamView);
            corners[2] = Vector3.Transform(new Vector3(xn, yn, -splitNear), invCamView);
            corners[3] = Vector3.Transform(new Vector3(-xn, yn, -splitNear), invCamView);
            corners[4] = Vector3.Transform(new Vector3(-xf, -yf, -splitFar), invCamView);
            corners[5] = Vector3.Transform(new Vector3(xf, -yf, -splitFar), invCamView);
            corners[6] = Vector3.Transform(new Vector3(xf, yf, -splitFar), invCamView);
            corners[7] = Vector3.Transform(new Vector3(-xf, yf, -splitFar), invCamView);

            Vector3 center = Vector3.Zero;
            for (int i = 0; i < 8; i++) center += corners[i];
            center /= 8f;

            float radius = 0f;
            for (int i = 0; i < 8; i++)
            {
                radius = MathF.Max(radius, Vector3.Distance(center, corners[i]));
            }
            // Round radius up to avoid shimmer
            radius = MathF.Ceiling(radius * 16f) / 16f;

            float zBackup = MathF.Max(radius * 3.0f, 180f);
            Vector3 shadowCamPos = center - lightDir * zBackup;
            var lightView = Matrix4x4.CreateLookAt(shadowCamPos, center, up);

            // Texel snapping in light view space
            float worldUnitsPerTexel = (radius * 2f) / Math.Max(shadowResolution, 256);
            var originInLight = Vector3.Transform(Vector3.Zero, lightView);
            float snapX = MathF.Round(originInLight.X / worldUnitsPerTexel) * worldUnitsPerTexel - originInLight.X;
            float snapY = MathF.Round(originInLight.Y / worldUnitsPerTexel) * worldUnitsPerTexel - originInLight.Y;
            lightView.M41 += snapX;
            lightView.M42 += snapY;

            float orthoNear = 0.5f;
            float orthoFar = zBackup + radius * 2.5f;
            var lightProj = CreateOrthographicOffCenterRH(-radius, radius, -radius, radius, orthoNear, orthoFar);

            outViewProj[c] = lightView * lightProj;
        }
        for (int c = count; c < 4; c++)
        {
            outViewProj[c] = outViewProj[count - 1];
        }
    }

    private static Matrix4x4 CreateOrthographicOffCenterRH(float left, float right, float bottom, float top, float nearPlane, float farPlane)
    {
        float invW = 1f / (right - left);
        float invH = 1f / (top - bottom);
        float invD = 1f / (nearPlane - farPlane);
        return new Matrix4x4(
            2f * invW, 0, 0, 0,
            0, 2f * invH, 0, 0,
            0, 0, invD, 0,
            -(right + left) * invW, -(top + bottom) * invH, nearPlane * invD, 1f
        );
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct Int4
{
    public int X;
    public int Y;
    public int Z;
    public int W;
    public Int4(int x, int y, int z, int w) { X = x; Y = y; Z = z; W = w; }
}

/// <summary>
/// Constant buffer b3 for 5-layer physical terrain composition (Base Layer 0 + 4 independent CC0 layers).
/// Uses contiguous 16-byte Vector4/Int4 slots matching HLSL float4[5] / int4[5] exactly (512 bytes).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal unsafe struct TerrainLayersCbData
{
    public Vector4 LayerParamsA0; // x=PhysicalScaleMeters, y=NormalStrength, z=RoughnessScale, w=HeightInfluence
    public Vector4 LayerParamsA1;
    public Vector4 LayerParamsA2;
    public Vector4 LayerParamsA3;
    public Vector4 LayerParamsA4; // 80

    public Vector4 LayerParamsB0; // x=SlopeMinDeg, y=SlopeMaxDeg, z=AltitudeMinM, w=AltitudeMaxM
    public Vector4 LayerParamsB1;
    public Vector4 LayerParamsB2;
    public Vector4 LayerParamsB3;
    public Vector4 LayerParamsB4; // 160

    public Vector4 LayerParamsC0; // x=CurvatureInfluence, y=RegionalVariationStrength, z=ManualPaintPriority, w=Intensity
    public Vector4 LayerParamsC1;
    public Vector4 LayerParamsC2;
    public Vector4 LayerParamsC3;
    public Vector4 LayerParamsC4; // 240

    public Int4 LayerFlags0;      // x=Bitmask(1=Enabled,2=Auto,4=AntiTiling,8=Triplanar,16=Directional,32=NormalGL,64=HasTex), y=AntiQuality, z=Priority, w=Seed
    public Int4 LayerFlags1;
    public Int4 LayerFlags2;
    public Int4 LayerFlags3;
    public Int4 LayerFlags4;      // 320

    public Vector4 GlobalBlendParams; // x=HeightBlendWidth, y=HeightInfluence, z=ManualPaintPriority, w=DistanceCullingMeters (336)
    public Vector4 GlobalScaleParams; // x=MinLayerContribution, y=MesoScaleMeters, z=MacroScaleMeters, w=ActiveLayerCount (352)
    public Int4 GlobalFlags;          // x=MultiLayerIndependentEnabled, y=CurvatureMapEnabled, z=CurvatureTexSize, w=Reserved (368)
    public Vector4 AutoLandscapeParams; // x=Slope transition width in degrees, y=world-space regional noise scale (384)
    private fixed byte _pad[128];     // 384 + 128 = 512 bytes (256 * 2)
}
