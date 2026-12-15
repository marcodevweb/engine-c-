using System.Numerics;
using System.Runtime.InteropServices;

namespace Engine.Graphics;

public enum GraphicsPreset
{
    Low,
    Medium,
    High,
    Ultra,
    Gtx1650Optimized,
    Cinematic,
    Custom
}

public enum DebugViewMode
{
    Lit,
    Unlit,
    Albedo,
    Normals,
    Depth,
    Roughness,
    Metallic,
    DirectLighting,
    IndirectLighting,
    AmbientOcclusion,
    ShadowCascades,
    Lightmaps,
    LightProbes,
    HdrLuminance,
    CloudDensity,
    BaseShapeNoise,
    DetailNoise,
    WeatherMap,
    CloudTransmittance,
    CloudLighting,
    CloudSelfShadows,
    CloudShadowMap,
    RayMarchStepCount,
    TemporalHistory,
    HistoryRejection,
    SolarRadiance,
    FroxelDensity,
    FroxelLighting,
    VolumetricScattering,
    VolumetricTransmittance,
    CloudOcclusion,
    ObjectOcclusion,
    VolumetricShadows,
    VolumetricTemporalHistory,
    VolumetricHistoryRejection,
    GodRaysOnly,
    NearFieldScattering,
    FarFieldScattering,
    AtmosphericHaloOnly,
    BloomOnly,
    FogDensity,
    FogExtinction,
    FogTransmittance,
    FogScattering,
    FogAlbedo,
    LocalVolumeBounds,
    VolumeOverlap,
    TerrainFollowingDebug,
    FogNoiseDensity,
    FogWindDirection,
    FroxelGridDebug,
    VolumeCountPerTile,
    FogAnimatedNoise,
    VolumetricUpsampling,
    VolumetricHistoryWeight,
    VolumetricFrameDifference,
    TerrainHeightmap,
    TerrainWireframe,
    TerrainNormals,
    TerrainSlope,
    TerrainChunks,
    TerrainLod,
    TerrainDirtyRegions,
    TerrainBrushInfluence,
    TerrainRaycastHit,
    TerrainCollision,
    TerrainBounds,
    TerrainErosionFlow,
    MaterialBaseColor,
    MaterialNormalMap,
    MaterialRoughness,
    MaterialMetallic,
    MaterialAo,
    MaterialHeight,
    MaterialIds,
    MaterialWeightMaps,
    MaterialLayerWeights,
    MaterialTexCoords,
    MaterialTriplanarWeights,
    MaterialStochasticTiles,
    MaterialMacroVariation,
    MaterialMipLevels,
    MaterialBrushInfluence,
    MaterialComplexity,
    MaterialDetailNormal,
    MaterialNearScale,
    MaterialMediumScale,
    MaterialMacroScale,
    MaterialTextureDerivatives,
    MaterialPomDepth,
    MaterialTextureLod,
    MaterialNormalMip0,
    MaterialNormalMip1,
    MaterialNormalMip2,
    MaterialNormalMip3,
    MaterialNormalMip4,
    MaterialNormalMip5,
    MaterialNormalMip6,
    MaterialNormalMip7,
    MaterialNormalMip8,
    MaterialNormalMip9,
    MaterialNormalMip10,
    MaterialNormalMip11,
    MaterialNormalMip12,
    MaterialFootprintLod,
    MaterialScaleWeights,
    MaterialMesoStructure,
    MaterialRegionalStructure,
    MaterialMacroStructure,
    MaterialNormalVariance,
    Coverage,
    MaterialPhysicalAlbedo,
    MaterialMesoFactor,
    MaterialRegionalFactor,
    MaterialMacroFactor,
    DepthLinearized,
    MaterialMultiLayerMask,
    MaterialHeightBlend = 117,
    MaterialSlopeMask = 118,
    MaterialAltitudeMask = 119,
    MaterialCurvatureMask = 120,
    MaterialLayer0Weight = 121,
    MaterialLayer1Weight = 122,
    MaterialLayer2Weight = 123,
    MaterialLayer3Weight = 124,
    MaterialLayer4Weight = 125,
    MeshTangents = 126,
    MeshBitangents = 127,
    MeshTbnOrientation = 128,
    ShaderBranchDiagnostics = 129
}

public enum FogVolumeKind
{
    Global,
    Ground,
    Local,
    Height,
    Layered
}

public enum FogVolumeShape
{
    Box,
    Sphere,
    Ellipsoid,
    Cylinder,
    Capsule
}

public enum FogCoverageMode
{
    WholeWorld,
    SelectedTerrain,
    CustomRegion
}

public enum FogMovementMode
{
    InternalFlow,
    VolumeDrift,
    Combined
}

public enum FogBlendMode
{
    Additive,
    Maximum,
    Override
}

public enum FogPreset
{
    SoftGroundFog,
    MorningMist,
    ForestFog,
    RiverFog,
    MountainFog,
    DenseFog,
    RoadFog,
    NightFog,
    ColoredFog,
    Custom
}

public enum FogQualityPreset
{
    Low,
    Medium,
    High,
    Ultra,
    Gtx1650Optimized
}

public enum GizmoMode
{
    Select,
    Translate,
    Rotate,
    Scale
}

public enum GizmoSpace
{
    World,
    Local
}

public enum VolumetricLightingPreset
{
    NaturalDaylight,
    CloudBreak,
    RealisticCloudGodRays,
    MorningAtmosphere,
    GoldenHour,
    ForestLightShafts,
    DenseFog
}

public enum VolumetricQualityPreset
{
    Low,
    Medium,
    High,
    Ultra,
    Gtx1650Optimized
}

public enum CloudType
{
    Cumulus,
    Stratocumulus,
    Stratus,
    Cumulonimbus
}

public enum WeatherPreset
{
    ClearSky,
    FewClouds,
    PartlyCloudy,
    MostlyCloudy,
    Overcast,
    ToweringCumulus
}

public enum CloudQualityPreset
{
    Low,
    Medium,
    High,
    Ultra,
    Gtx1650Optimized
}

public enum CloudRenderResolution
{
    Quarter,
    Half,
    Full
}

public enum LightingMode
{
    Realtime,
    Baked,
    Mixed
}

public enum ShadowFilterMode
{
    Pcf,
    Pcss
}

public enum GlobalIlluminationMode
{
    Off,
    SkyIrradiance,
    BakedProbes,
    Ssgi,
    Hybrid
}

public enum AmbientOcclusionMode
{
    Off,
    Ssao,
    Gtao
}

public enum ExposureMode
{
    Manual,
    Auto
}

public enum ToneMappingOperator
{
    AcesFilmic,
    NeutralFilmic
}

public sealed record ObjectPbrTextureSet(
    string MaterialId,
    string? BaseColorPath = null,
    string? NormalPath = null,
    string? RoughnessPath = null,
    string? AoPath = null,
    string? HeightPath = null,
    string? MetallicPath = null,
    string? EmissivePath = null,
    string? ClearCoatPath = null,
    string? ClearCoatRoughnessPath = null,
    bool NormalIsOpenGL = false,
    int TextureResolution = 0);

public sealed class TerrainMaterialParams
{
    public bool IsCheckerboard { get; set; } = true;
    public Vector3 BaseColor { get; set; } = new(0.8f, 0.8f, 0.8f);
    public float Metallic { get; set; } = 0.0f;
    public float Roughness { get; set; } = 0.72f;
    public float AoFactor { get; set; } = 1.0f;
    public Vector3 EmissiveColor { get; set; } = Vector3.Zero;

    public float TileSizeMeters { get; set; } = 4.0f;
    public Vector3 PrimaryColor { get; set; } = new(0.62f, 0.65f, 0.70f);
    public Vector3 SecondaryColor { get; set; } = new(0.32f, 0.35f, 0.40f);
    public float LineIntensity { get; set; } = 0.35f;

    public bool CastShadows { get; set; } = true;
    public bool IsStatic { get; set; } = true;
    public Vector4 LightmapScaleOffset { get; set; } = new(1, 1, 0, 0);
    public bool IsTerrainChunk { get; set; }
    public int TerrainChunkX { get; set; }
    public int TerrainChunkZ { get; set; }
    public int TerrainChunkLod { get; set; }
    public bool TriplanarCheckerboard { get; set; } = true;
    public bool UseSharedPbrMaterial { get; set; }

    public string? MaterialId { get; set; }
    public ObjectPbrTextureSet? ObjectTextures { get; set; }
    public bool NormalIsOpenGL { get; set; }
    public bool HasMetallicMap { get; set; }
    public float NormalStrength { get; set; } = 1.0f;
    public float UvScale { get; set; } = 1.0f;
    public float Opacity { get; set; } = 1.0f;
}

public sealed class AtmosphereSettings
{
    public bool Enabled { get; set; } = true;
    public Vector3 RayleighScattering { get; set; } = new(5.802e-3f, 13.558e-3f, 33.1e-3f); // per km
    public float RayleighDensityKm { get; set; } = 8.0f;
    public float MieScattering { get; set; } = 3.996e-3f; // per km
    public float MieAbsorption { get; set; } = 4.40e-3f; // per km
    public float MieAnisotropy { get; set; } = 0.80f;
    public Vector3 OzoneAbsorption { get; set; } = new(0.650e-3f, 1.881e-3f, 0.085e-3f); // per km
    public float AtmosphereHeightKm { get; set; } = 100.0f;
    public Vector3 GroundAlbedo { get; set; } = new(0.30f, 0.30f, 0.30f);
    public float AerialPerspective { get; set; } = 1.0f;
    public float SkyIntensity { get; set; } = 1.0f;
    public int SkyQuality { get; set; } = 2; // 1=Otimizada, 2=Alta, 3=Ultra

    public static AtmosphereSettings CreateEarthDefaults() => new();
}

public sealed class SunSettings
{
    public bool Enabled { get; set; } = true;
    public float ElevationDegrees { get; set; } = 48.0f; // Clear noon-ish high sun
    public float AzimuthDegrees { get; set; } = 135.0f;
    public float IntensityLux { get; set; } = 95000.0f; // Real Earth daylight lux (~95,000 lx)
    public float TemperatureKelvin { get; set; } = 5800.0f;
    public float AngularDiameterDegrees { get; set; } = 0.53f;
    public bool CastShadows { get; set; } = true;
    public ShadowFilterMode ShadowFilter { get; set; } = ShadowFilterMode.Pcf;
    public int ShadowResolution { get; set; } = 2048;
    public float ShadowDistance { get; set; } = 450.0f;
    public int CascadeCount { get; set; } = 4;
    public float ShadowStrength { get; set; } = 1.0f;
    public float ShadowBias { get; set; } = 0.0005f;
    public float NormalBias { get; set; } = 0.035f;
    public float ShadowSoftness { get; set; } = 1.25f;
    public float CascadeSplitLambda { get; set; } = 0.65f;
    public float IndirectLightingIntensity { get; set; } = 1.0f;
    public LightingMode LightingMode { get; set; } = LightingMode.Realtime;
    public float AtmosphericHalo { get; set; } = 1.0f;
    public float LimbDarkening { get; set; } = 0.42f;
    public bool CloudOcclusion { get; set; } = true;

    /// <summary>
    /// Direction pointing FROM the sun TOWARD the scene origin (light travel direction).
    /// </summary>
    public Vector3 GetLightTravelDirection()
    {
        return -GetDirectionToSun();
    }

    /// <summary>
    /// Unit vector pointing FROM the scene TOWARD the sun disk in the sky.
    /// </summary>
    public Vector3 GetDirectionToSun()
    {
        float el = ElevationDegrees * (MathF.PI / 180f);
        float az = AzimuthDegrees * (MathF.PI / 180f);
        float cosEl = MathF.Cos(el);
        return Vector3.Normalize(new Vector3(
            cosEl * MathF.Sin(az),
            MathF.Sin(el),
            cosEl * MathF.Cos(az)
        ));
    }

    public static Vector3 KelvinToLinearRgb(float kelvin)
    {
        float t = Math.Clamp(kelvin, 1500f, 15000f) / 100f;
        float r, g, b;
        if (t <= 66f)
        {
            r = 255f;
            g = 99.4708025861f * MathF.Log(t) - 161.1195681661f;
            b = t <= 19f ? 0f : 138.5177312231f * MathF.Log(t - 10f) - 305.0447927307f;
        }
        else
        {
            r = 329.698727446f * MathF.Pow(t - 60f, -0.1332047592f);
            g = 288.1221695283f * MathF.Pow(t - 60f, -0.0755148492f);
            b = 255f;
        }

        // Convert sRGB [0..1] to linear RGB
        float sr = Math.Clamp(r / 255f, 0f, 1f);
        float sg = Math.Clamp(g / 255f, 0f, 1f);
        float sb = Math.Clamp(b / 255f, 0f, 1f);
        return new Vector3(
            MathF.Pow(sr, 2.2f),
            MathF.Pow(sg, 2.2f),
            MathF.Pow(sb, 2.2f)
        );
    }
}

public sealed class GlobalIlluminationSettings
{
    public GlobalIlluminationMode Mode { get; set; } = GlobalIlluminationMode.Hybrid;
    public float SkyIrradianceIntensity { get; set; } = 1.0f;
    public float BounceIntensity { get; set; } = 1.0f;
    public float SsgiIntensity { get; set; } = 0.65f;
    public float SsgiDistance { get; set; } = 12.0f;
    public float ProbeSpacingMeters { get; set; } = 12.0f;
    public bool ShowProbesInViewport { get; set; } = false;
}

public sealed class AmbientOcclusionSettings
{
    public AmbientOcclusionMode Mode { get; set; } = AmbientOcclusionMode.Gtao;
    public float Radius { get; set; } = 1.6f;
    public float Intensity { get; set; } = 1.15f;
    public float Falloff { get; set; } = 1.0f;
    public float Bias { get; set; } = 0.03f;
    public bool HalfResolution { get; set; } = true;
}

public sealed class PostProcessingSettings
{
    public ExposureMode ExposureMode { get; set; } = ExposureMode.Manual;
    public float ManualEv100 { get; set; } = 14.2f; // Daylight Sunny-16 reference EV100
    public float AutoExposureMinEv { get; set; } = 10.0f;
    public float AutoExposureMaxEv { get; set; } = 16.5f;
    public float AdaptationSpeed { get; set; } = 1.8f;
    public ToneMappingOperator ToneMapper { get; set; } = ToneMappingOperator.AcesFilmic;
    public float WhiteBalanceTemperatureK { get; set; } = 6500.0f;
    public float WhiteBalanceTint { get; set; } = 0.0f;
    public bool BloomEnabled { get; set; } = true;
    public float BloomIntensity { get; set; } = 0.12f;
    public float BloomThreshold { get; set; } = 2.6f;
    public float BloomRadius { get; set; } = 1.0f;
}

public sealed class VolumetricCloudSettings
{
    // Geral
    public bool Enabled { get; set; } = true;
    public CloudType CloudType { get; set; } = CloudType.Cumulus;
    public WeatherPreset WeatherPreset { get; set; } = WeatherPreset.PartlyCloudy;
    public int Seed { get; set; } = 1337;
    public CloudQualityPreset QualityPreset { get; set; } = CloudQualityPreset.Gtx1650Optimized;

    // Forma e Cobertura
    public float Coverage { get; set; } = 0.54f;
    public float Density { get; set; } = 0.052f;
    public float BaseShapeScale { get; set; } = 1.0f;
    public float DetailScale { get; set; } = 1.15f;
    public float ErosionStrength { get; set; } = 0.38f;
    public float Turbulence { get; set; } = 0.28f;
    public float WeatherMapScale { get; set; } = 1.0f;

    // Atmosfera e Camada
    public float BaseAltitudeMeters { get; set; } = 1400f;
    public float TopAltitudeMeters { get; set; } = 4200f;
    public float MaxRenderDistanceMeters { get; set; } = 55000f;

    // Iluminação Volumétrica PBR
    public float Scattering { get; set; } = 1.05f;
    public float Absorption { get; set; } = 0.035f;
    public float Extinction { get; set; } = 1.0f;
    public float ForwardScattering { get; set; } = 0.78f;
    public float BackScattering { get; set; } = -0.25f;
    public float MultipleScattering { get; set; } = 0.68f;
    public float AmbientContribution { get; set; } = 0.36f;
    public float SilverLining { get; set; } = 0.72f;

    // Vento e Movimento
    public float WindDirectionDegrees { get; set; } = 35f;
    public float WindSpeedMps { get; set; } = 5.0f;
    public float ShapeAnimationSpeed { get; set; } = 1.0f;
    public float DetailAnimationSpeed { get; set; } = 1.45f;
    public float WeatherEvolutionSpeed { get; set; } = 0.12f;
    public bool AnimationEnabled { get; set; } = true;

    // Sombras
    public bool SelfShadowing { get; set; } = true;
    public bool CloudShadowsEnabled { get; set; } = true;
    public int ShadowResolution { get; set; } = 512;
    public float ShadowDistanceMeters { get; set; } = 4800f;
    public float ShadowIntensity { get; set; } = 0.72f;
    public float ShadowSoftness { get; set; } = 1.2f;
    public int ShadowUpdateRate { get; set; } = 2;

    // Desempenho e Otimização
    public CloudRenderResolution RenderResolution { get; set; } = CloudRenderResolution.Half;
    public int PrimaryRaySteps { get; set; } = 64;
    public int LightRaySteps { get; set; } = 6;
    public bool TemporalReprojection { get; set; } = true;
    public bool EmptySpaceSkipping { get; set; } = true;
    public bool AdaptiveSampling { get; set; } = true;

    public static void ApplyWeatherPreset(VolumetricCloudSettings c, WeatherPreset preset)
    {
        c.WeatherPreset = preset;
        switch (preset)
        {
            case WeatherPreset.ClearSky:
                c.Enabled = false;
                c.Coverage = 0.0f;
                c.Density = 0.02f;
                break;

            case WeatherPreset.FewClouds:
                c.Enabled = true;
                c.CloudType = CloudType.Cumulus;
                c.Coverage = 0.34f;
                c.Density = 0.045f;
                c.BaseAltitudeMeters = 1500f;
                c.TopAltitudeMeters = 3600f;
                c.ErosionStrength = 0.42f;
                c.AmbientContribution = 0.38f;
                break;

            case WeatherPreset.PartlyCloudy:
                c.Enabled = true;
                c.CloudType = CloudType.Cumulus;
                c.Coverage = 0.54f;
                c.Density = 0.052f;
                c.BaseAltitudeMeters = 1400f;
                c.TopAltitudeMeters = 4200f;
                c.ErosionStrength = 0.38f;
                c.AmbientContribution = 0.36f;
                break;

            case WeatherPreset.MostlyCloudy:
                c.Enabled = true;
                c.CloudType = CloudType.Stratocumulus;
                c.Coverage = 0.72f;
                c.Density = 0.058f;
                c.BaseAltitudeMeters = 1200f;
                c.TopAltitudeMeters = 4000f;
                c.ErosionStrength = 0.34f;
                c.AmbientContribution = 0.32f;
                break;

            case WeatherPreset.Overcast:
                c.Enabled = true;
                c.CloudType = CloudType.Stratus;
                c.Coverage = 0.90f;
                c.Density = 0.062f;
                c.BaseAltitudeMeters = 1000f;
                c.TopAltitudeMeters = 3200f;
                c.ErosionStrength = 0.28f;
                c.AmbientContribution = 0.42f;
                break;

            case WeatherPreset.ToweringCumulus:
                c.Enabled = true;
                c.CloudType = CloudType.Cumulonimbus;
                c.Coverage = 0.58f;
                c.Density = 0.068f;
                c.BaseAltitudeMeters = 1200f;
                c.TopAltitudeMeters = 6200f;
                c.ErosionStrength = 0.35f;
                c.AmbientContribution = 0.34f;
                break;
        }
    }

    public static void ApplyQualityPreset(VolumetricCloudSettings c, CloudQualityPreset quality)
    {
        c.QualityPreset = quality;
        switch (quality)
        {
            case CloudQualityPreset.Low:
                c.RenderResolution = CloudRenderResolution.Quarter;
                c.PrimaryRaySteps = 32;
                c.LightRaySteps = 4;
                c.TemporalReprojection = true;
                c.EmptySpaceSkipping = true;
                c.AdaptiveSampling = true;
                c.SelfShadowing = true;
                c.CloudShadowsEnabled = true;
                c.ShadowResolution = 256;
                c.ShadowUpdateRate = 4;
                break;

            case CloudQualityPreset.Medium:
                c.RenderResolution = CloudRenderResolution.Quarter;
                c.PrimaryRaySteps = 48;
                c.LightRaySteps = 6;
                c.TemporalReprojection = true;
                c.EmptySpaceSkipping = true;
                c.AdaptiveSampling = true;
                c.SelfShadowing = true;
                c.CloudShadowsEnabled = true;
                c.ShadowResolution = 512;
                c.ShadowUpdateRate = 3;
                break;

            case CloudQualityPreset.High:
                c.RenderResolution = CloudRenderResolution.Half;
                c.PrimaryRaySteps = 80;
                c.LightRaySteps = 8;
                c.TemporalReprojection = true;
                c.EmptySpaceSkipping = true;
                c.AdaptiveSampling = true;
                c.SelfShadowing = true;
                c.CloudShadowsEnabled = true;
                c.ShadowResolution = 1024;
                c.ShadowUpdateRate = 2;
                break;

            case CloudQualityPreset.Ultra:
                c.RenderResolution = CloudRenderResolution.Full;
                c.PrimaryRaySteps = 112;
                c.LightRaySteps = 12;
                c.TemporalReprojection = true;
                c.EmptySpaceSkipping = true;
                c.AdaptiveSampling = true;
                c.SelfShadowing = true;
                c.CloudShadowsEnabled = true;
                c.ShadowResolution = 1024;
                c.ShadowUpdateRate = 1;
                break;

            case CloudQualityPreset.Gtx1650Optimized:
                c.RenderResolution = CloudRenderResolution.Half;
                c.PrimaryRaySteps = 64;
                c.LightRaySteps = 6;
                c.TemporalReprojection = true;
                c.EmptySpaceSkipping = true;
                c.AdaptiveSampling = true;
                c.SelfShadowing = true;
                c.CloudShadowsEnabled = true;
                c.ShadowResolution = 512;
                c.ShadowUpdateRate = 2;
                break;
        }
    }
}

public sealed class VolumetricLightingSettings
{
    // Geral
    public bool Enabled { get; set; } = true;
    public bool GodRaysEnabled { get; set; } = true;
    public VolumetricLightingPreset Preset { get; set; } = VolumetricLightingPreset.NaturalDaylight;
    public VolumetricQualityPreset QualityPreset { get; set; } = VolumetricQualityPreset.Gtx1650Optimized;
    public float VolumetricDistanceMeters { get; set; } = 650f;
    public float NearFieldDistanceMeters { get; set; } = 300f;
    public float FarFieldDistanceMeters { get; set; } = 6000f;
    public bool AtmosphericLightShaftsEnabled { get; set; } = true;
    public float CloudShadowContrast { get; set; } = 1.65f;

    // Espalhamento Físico
    public float ScatteringIntensity { get; set; } = 1.0f;
    public Vector3 ScatteringAlbedo { get; set; } = new(0.92f, 0.96f, 1.0f);
    public float Absorption { get; set; } = 0.04f;
    public float Extinction { get; set; } = 1.0f;
    public float Anisotropy { get; set; } = 0.72f;
    public float MultipleScattering { get; set; } = 0.36f;
    public float AmbientContribution { get; set; } = 0.22f;

    // Height Fog (Neblina de Altura)
    public bool HeightFogEnabled { get; set; } = true;
    public float FogDensity { get; set; } = 0.0022f;
    public float BaseHeightMeters { get; set; } = 0.0f;
    public float HeightFalloff { get; set; } = 0.012f;
    public float MaxFogDistanceMeters { get; set; } = 650f;

    // Sombras Volumétricas
    public bool CloudShadowsEnabled { get; set; } = true;
    public bool ObjectShadowsEnabled { get; set; } = true;
    public float ShadowStrength { get; set; } = 1.0f;
    public bool ShadowFiltering { get; set; } = true;

    // Ruído de Densidade 3D
    public bool DensityNoiseEnabled { get; set; } = false;
    public float NoiseScale { get; set; } = 0.018f;
    public float NoiseStrength { get; set; } = 0.25f;
    public float NoiseSpeed { get; set; } = 1.0f;

    // Desempenho (Froxels e Qualidade Anti-Artefatos)
    public int FroxelWidth { get; set; } = 160;
    public int FroxelHeight { get; set; } = 90;
    public int DepthSlices { get; set; } = 64;
    public int Noise3DResolution { get; set; } = 128;
    public int InterpolationQuality { get; set; } = 2; // 0=Trilinear, 1=Bilateral 5-tap, 2=Bilateral Depth-Aware
    public bool TemporalReprojection { get; set; } = true;
    public float TemporalBlend { get; set; } = 0.74f;
    public bool JitterEnabled { get; set; } = true;
    public bool HighQualityUpsampling { get; set; } = true;
    public float SpatialSmoothing { get; set; } = 0.72f;
    public int IntegrationQuality { get; set; } = 1; // 0=Direta, 1=Filtro Espacial 3D + Exponencial

    public static void ApplyAtmosphericPreset(VolumetricLightingSettings v, VolumetricLightingPreset preset)
    {
        v.Preset = preset;
        switch (preset)
        {
            case VolumetricLightingPreset.NaturalDaylight:
                v.Enabled = true;
                v.GodRaysEnabled = true;
                v.FogDensity = 0.0018f;
                v.HeightFalloff = 0.014f;
                v.ScatteringIntensity = 0.95f;
                v.Anisotropy = 0.74f;
                v.ScatteringAlbedo = new(0.92f, 0.96f, 1.0f);
                v.MultipleScattering = 0.28f;
                v.AmbientContribution = 0.16f;
                v.DensityNoiseEnabled = false;
                v.VolumetricDistanceMeters = 650f;
                v.NearFieldDistanceMeters = 300f;
                v.FarFieldDistanceMeters = 5500f;
                v.AtmosphericLightShaftsEnabled = true;
                v.CloudShadowContrast = 1.55f;
                break;

            case VolumetricLightingPreset.CloudBreak:
                v.Enabled = true;
                v.GodRaysEnabled = true;
                v.FogDensity = 0.0024f;
                v.HeightFalloff = 0.012f;
                v.ScatteringIntensity = 1.12f;
                v.Anisotropy = 0.76f;
                v.ScatteringAlbedo = new(0.95f, 0.97f, 1.0f);
                v.MultipleScattering = 0.26f;
                v.AmbientContribution = 0.14f;
                v.DensityNoiseEnabled = true;
                v.NoiseStrength = 0.08f;
                v.VolumetricDistanceMeters = 750f;
                v.NearFieldDistanceMeters = 300f;
                v.FarFieldDistanceMeters = 6000f;
                v.AtmosphericLightShaftsEnabled = true;
                v.CloudShadowContrast = 1.75f;
                break;

            case VolumetricLightingPreset.RealisticCloudGodRays:
                v.Enabled = true;
                v.GodRaysEnabled = true;
                v.FogDensity = 0.0019f;
                v.HeightFalloff = 0.015f;
                v.ScatteringIntensity = 1.25f;
                v.Anisotropy = 0.82f;
                v.ScatteringAlbedo = new(0.96f, 0.98f, 1.0f);
                v.MultipleScattering = 0.22f;
                v.AmbientContribution = 0.10f;
                v.DensityNoiseEnabled = false;
                v.VolumetricDistanceMeters = 750f;
                v.NearFieldDistanceMeters = 300f;
                v.FarFieldDistanceMeters = 6500f;
                v.AtmosphericLightShaftsEnabled = true;
                v.CloudShadowContrast = 2.0f;
                v.CloudShadowsEnabled = true;
                v.ObjectShadowsEnabled = true;
                v.ShadowStrength = 1.0f;
                v.ShadowFiltering = true;
                v.TemporalReprojection = true;
                v.TemporalBlend = 0.84f;
                break;

            case VolumetricLightingPreset.MorningAtmosphere:
                v.Enabled = true;
                v.GodRaysEnabled = true;
                v.FogDensity = 0.0062f;
                v.HeightFalloff = 0.022f;
                v.ScatteringIntensity = 1.28f;
                v.Anisotropy = 0.75f;
                v.ScatteringAlbedo = new(0.95f, 0.96f, 1.0f);
                v.MultipleScattering = 0.36f;
                v.AmbientContribution = 0.24f;
                v.DensityNoiseEnabled = true;
                v.NoiseStrength = 0.20f;
                v.VolumetricDistanceMeters = 600f;
                v.NearFieldDistanceMeters = 280f;
                v.FarFieldDistanceMeters = 5000f;
                v.AtmosphericLightShaftsEnabled = true;
                v.CloudShadowContrast = 1.55f;
                break;

            case VolumetricLightingPreset.GoldenHour:
                v.Enabled = true;
                v.GodRaysEnabled = true;
                v.FogDensity = 0.0038f;
                v.HeightFalloff = 0.016f;
                v.ScatteringIntensity = 1.32f;
                v.Anisotropy = 0.80f;
                v.ScatteringAlbedo = new(1.0f, 0.94f, 0.86f);
                v.MultipleScattering = 0.32f;
                v.AmbientContribution = 0.20f;
                v.DensityNoiseEnabled = false;
                v.VolumetricDistanceMeters = 700f;
                v.NearFieldDistanceMeters = 320f;
                v.FarFieldDistanceMeters = 6500f;
                v.AtmosphericLightShaftsEnabled = true;
                v.CloudShadowContrast = 1.65f;
                break;

            case VolumetricLightingPreset.ForestLightShafts:
                v.Enabled = true;
                v.GodRaysEnabled = true;
                v.FogDensity = 0.0085f;
                v.HeightFalloff = 0.032f;
                v.ScatteringIntensity = 1.75f;
                v.Anisotropy = 0.76f;
                v.ScatteringAlbedo = new(0.94f, 0.97f, 0.90f);
                v.MultipleScattering = 0.40f;
                v.AmbientContribution = 0.25f;
                v.DensityNoiseEnabled = true;
                v.NoiseStrength = 0.28f;
                v.VolumetricDistanceMeters = 450f;
                break;

            case VolumetricLightingPreset.DenseFog:
                v.Enabled = true;
                v.GodRaysEnabled = true;
                v.FogDensity = 0.0180f;
                v.HeightFalloff = 0.018f;
                v.ScatteringIntensity = 1.40f;
                v.Anisotropy = 0.65f;
                v.ScatteringAlbedo = new(0.88f, 0.91f, 0.96f);
                v.MultipleScattering = 0.62f;
                v.AmbientContribution = 0.45f;
                v.DensityNoiseEnabled = true;
                v.NoiseStrength = 0.30f;
                v.VolumetricDistanceMeters = 380f;
                break;
        }
    }

    public static void ApplyQualityPreset(VolumetricLightingSettings v, VolumetricQualityPreset quality)
    {
        v.QualityPreset = quality;
        switch (quality)
        {
            case VolumetricQualityPreset.Low:
                v.FroxelWidth = 120;
                v.FroxelHeight = 64;
                v.DepthSlices = 64;
                v.Noise3DResolution = 64;
                v.TemporalReprojection = true;
                v.TemporalBlend = 0.72f;
                v.JitterEnabled = true;
                v.ShadowFiltering = false;
                v.HighQualityUpsampling = false;
                v.InterpolationQuality = 1;
                v.IntegrationQuality = 1;
                v.SpatialSmoothing = 0.50f;
                break;

            case VolumetricQualityPreset.Medium:
                v.FroxelWidth = 160;
                v.FroxelHeight = 90;
                v.DepthSlices = 64;
                v.Noise3DResolution = 128;
                v.TemporalReprojection = true;
                v.TemporalBlend = 0.75f;
                v.JitterEnabled = true;
                v.ShadowFiltering = true;
                v.HighQualityUpsampling = true;
                v.InterpolationQuality = 2;
                v.IntegrationQuality = 1;
                v.SpatialSmoothing = 0.65f;
                break;

            case VolumetricQualityPreset.High:
                v.FroxelWidth = 160;
                v.FroxelHeight = 90;
                v.DepthSlices = 96;
                v.Noise3DResolution = 128;
                v.TemporalReprojection = true;
                v.TemporalBlend = 0.78f;
                v.JitterEnabled = true;
                v.ShadowFiltering = true;
                v.HighQualityUpsampling = true;
                v.InterpolationQuality = 2;
                v.IntegrationQuality = 1;
                v.SpatialSmoothing = 0.70f;
                break;

            case VolumetricQualityPreset.Ultra:
                v.FroxelWidth = 240;
                v.FroxelHeight = 135;
                v.DepthSlices = 96;
                v.Noise3DResolution = 128;
                v.TemporalReprojection = true;
                v.TemporalBlend = 0.80f;
                v.JitterEnabled = true;
                v.ShadowFiltering = true;
                v.HighQualityUpsampling = true;
                v.InterpolationQuality = 2;
                v.IntegrationQuality = 1;
                v.SpatialSmoothing = 0.75f;
                break;

            case VolumetricQualityPreset.Gtx1650Optimized:
                v.FroxelWidth = 160;
                v.FroxelHeight = 90;
                v.DepthSlices = 64;
                v.Noise3DResolution = 128;
                v.TemporalReprojection = true;
                v.TemporalBlend = 0.74f;
                v.JitterEnabled = true;
                v.ShadowFiltering = true;
                v.HighQualityUpsampling = true;
                v.InterpolationQuality = 2;
                v.IntegrationQuality = 1;
                v.SpatialSmoothing = 0.72f;
                break;
        }
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GpuFogVolumeData
{
    public Matrix4x4 InvWorld;          // 64 bytes (inverse Rotation * Translation)
    public Vector3 WorldCenter;         // 76
    public float MaxDistance;           // 80
    public Vector3 HalfExtents;         // 92
    public float Opacity;               // 96  (1.0 - TransparencyPercent / 100.0)

    public int Kind;                    // 0=Global, 1=Ground, 2=Local, 3=Height, 4=Layered
    public int Shape;                   // 0=Box, 1=Sphere, 2=Ellipsoid, 3=Cylinder, 4=Capsule
    public int BlendMode;               // 0=Additive, 1=Maximum, 2=Override
    public float Priority;              // 112

    public Vector3 AlbedoLinear;
    public float Density;               // 128

    public Vector3 EmissiveLinear;
    public float Intensity;             // 144

    public float Extinction;
    public float Absorption;
    public float EmissiveIntensity;
    public float Anisotropy;            // 160

    public float BaseHeight;
    public float HeightOffset;
    public float LayerThickness;
    public float HeightFalloff;         // 176

    public float MinAltitude;
    public float MaxAltitude;
    public float TerrainFollowing;      // 0 or 1
    public float TerrainReliefInfluence;// 192

    public float EdgeSoftness;
    public float HorizontalFalloff;
    public float VerticalFalloff;
    public float RadialFalloff;         // 208

    public float BottomFade;
    public float TopFade;
    public int NoiseEnabled;
    public float NoiseScale;            // 224

    public float NoiseStrength;
    public float NoiseContrast;
    public float DetailScale;
    public float DetailStrength;        // 240

    public float Turbulence;
    public float NoiseSeed;
    public int AnimEnabled;
    public int MoveMode;                // 0=InternalFlow, 1=VolumeDrift, 2=Combined (256 bytes)

    public float WindSpeed;
    public float WindDirRad;
    public float VerticalMove;
    public float TurbSpeed;             // 272

    public float DetailAnimSpeed;
    public float MoveScale;
    public float TimeScale;
    public float Scattering;            // 288

    public int ReceiveSun;
    public int ReceiveSky;
    public int ReceiveObjShadows;
    public int ReceiveCloudShadows;     // 304

    public int AffectGodRays;
    public float MultiScatter;
    public int Selected;
    public float FadeDistance;          // 320 bytes exact (20 * 16)
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EditorOverlayLineVertex
{
    public Vector3 Position;
    public Vector4 Color;
}

public sealed class RenderSettings
{
    public Vector4 CarLightLeft,CarLightRight,CarBeam;
    public bool ShowGrid { get; set; } = true;
    public bool ShowEditorOverlays { get; set; } = true;
    public bool ShowFogBounds { get; set; } = true;
    public bool VSync { get; set; } = true;
    public int TargetFps { get; set; } = 120;
    public GraphicsPreset Preset { get; set; } = GraphicsPreset.Gtx1650Optimized;
    public DebugViewMode DebugView { get; set; } = DebugViewMode.Lit;
    public AtmosphereSettings Atmosphere { get; set; } = new();
    public SunSettings Sun { get; set; } = new();
    public GlobalIlluminationSettings GlobalIllumination { get; set; } = new();
    public AmbientOcclusionSettings AmbientOcclusion { get; set; } = new();
    public PostProcessingSettings PostProcessing { get; set; } = new();
    public VolumetricCloudSettings VolumetricClouds { get; set; } = new();
    public VolumetricLightingSettings VolumetricLighting { get; set; } = new();
    public Vector4 ClearColor { get; set; } = new(0.11f, 0.125f, 0.155f, 1.0f);
    public Vector3 TerrainBrushWorldPos { get; set; }
    public float TerrainBrushRadius { get; set; } = 32f;
    public bool TerrainBrushHitValid { get; set; }
    public Vector4 TerrainWorldRectXZ { get; set; } = new(-1000f, -1000f, 1000f, 1000f);
    public Vector2 TerrainHeightRange { get; set; } = new(-100f, 300f);
    public Vector4 TerrainDirtyWorldRectXZ { get; set; } = new(0f, 0f, -1f, -1f);

    // Painted PBR Layer (e.g. Terra) & Anti-Tiling / Triplanar / POM
    public bool HasPaintedPbrLayer { get; set; }
    public Vector3 Layer1Tint { get; set; } = Vector3.One;
    public float Layer1BaseColorStrength { get; set; } = 1.0f;
    public float Layer1RoughnessScale { get; set; } = 1.0f;
    public float Layer1Metallic { get; set; } = 0.0f;
    public float Layer1AoStrength { get; set; } = 1.0f;
    public float Layer1NormalStrength { get; set; } = 1.0f;
    public float Layer1HeightStrength { get; set; } = 0.55f;
    public float Layer1ParallaxStrength { get; set; } = 0.035f;
    public float Layer1PhysicalSizeMeters { get; set; } = 4.0f;
    public float Layer1ScaleX { get; set; } = 1.0f;
    public float Layer1ScaleY { get; set; } = 1.0f;
    public float Layer1RotationDeg { get; set; } = 0.0f;
    public float Layer1OffsetX { get; set; } = 0.0f;
    public float Layer1OffsetY { get; set; } = 0.0f;
    public bool Layer1TriplanarEnabled { get; set; } = true;
    public float Layer1TriplanarSharpness { get; set; } = 4.0f;
    public bool Layer1AntiTilingEnabled { get; set; } = true;
    public float Layer1AntiTilingIntensity { get; set; } = 0.85f;
    public float Layer1StochasticBlend { get; set; } = 0.45f;
    public bool Layer1RandomRotation { get; set; } = true;
    public bool Layer1RandomOffset { get; set; } = true;
    public bool Layer1HasMetallicMap { get; set; }
    public bool Layer1MacroEnabled { get; set; } = true;
    public float Layer1MacroStrength { get; set; } = 0.24f;
    public float Layer1MacroScaleMeters { get; set; } = 48.0f;
    public float Layer1MicroStrength { get; set; } = 0.18f;
    public int Layer1PomSamples { get; set; } = 16;
    public float Layer1PomMaxDistMeters { get; set; } = 32.0f;
    public float Layer1Saturation { get; set; } = 1.0f;
    public float Layer1Contrast { get; set; } = 1.05f;
    public float Layer1MicroScaleMeters { get; set; } = 0.40f;
    public float Layer1MediumScaleMeters { get; set; } = 14.0f;
    public float Layer1MicroMaxDistMeters { get; set; } = 10.0f;
    public float Layer1NearFadeEndMeters { get; set; } = 45.0f;
    public float Layer1MediumFadeEndMeters { get; set; } = 220.0f;
    public float Layer1DetailNormalStrength { get; set; } = 0.55f;
    public float Layer1ContrastPreservation { get; set; } = 0.78f;
    public float Layer1DomainWarpStrength { get; set; } = 0.35f;
    public float Layer1SlopeVariation { get; set; } = 0.25f;
    public float Layer1MipBias { get; set; } = 0.0f;
    public int Layer1AnisotropicLevel { get; set; } = 8;
    public bool Layer1PomSelfShadow { get; set; } = true;
    public float Layer1MacroMaterialStrength { get; set; } = 0.72f;
    public float Layer1MacroColorContrast { get; set; } = 1.24f;
    public float Layer1MacroNormalStrength { get; set; } = 0.58f;
    public float Layer1SedimentVariation { get; set; } = 0.52f;
    public float Layer1ErosionVariation { get; set; } = 0.48f;
    public float Layer1MediumDetailStrength { get; set; } = 0.72f;
    public float Layer1DistContrastPreservation { get; set; } = 0.78f;
    public float Layer1RoughnessMin { get; set; } = 0.68f;
    public float Layer1RoughnessMax { get; set; } = 0.95f;
    public float Layer1SpecularStrength { get; set; } = 0.30f;
    public float Layer1NormalVariance { get; set; } = 0.75f;
    public float Layer1MaterialLodBias { get; set; } = 0.0f;
    public float Layer1MesoNormalMaxDist { get; set; } = 160.0f;
    public float Layer1MesoAlbedoAmplitude { get; set; } = 0.16f;
    public float Layer1RegionalAlbedoAmplitude { get; set; } = 0.14f;
    public float Layer1HeightBlendStrength { get; set; } = 0.65f;
    public float Layer1MultiLayerStrength { get; set; } = 0.58f;
    public float Layer1SlopeDistributionStrength { get; set; } = 0.52f;
    public float Layer1AltitudeDistributionStrength { get; set; } = 0.38f;
    public int Layer1AntiTilingQuality { get; set; } = 2;
    public int Layer1PomQuality { get; set; } = 2;
    public Vector3 Layer1MaterialMeanBaseColor { get; set; } = new(0.35f, 0.30f, 0.23f);
    public Vector3 Layer1MaterialBaseColorStdDev { get; set; } = new(0.15f, 0.15f, 0.14f);
    public Vector2 Layer1MaterialTextureResolution { get; set; } = new(4096f, 4096f);
    public int Layer1MaterialCategory {get;set;}
    public int Layer1MaterialSeed { get; set; } = 1337;

    // V3.4 Independent Terrain Material Layers & Global Blending
    public bool TerrainMultiLayerIndependentEnabled { get; set; } = true;
    public float TerrainHeightBlendWidth { get; set; } = 0.18f;
    public float TerrainHeightInfluence { get; set; } = 0.68f;
    public float TerrainManualPaintPriority { get; set; } = 0.85f;
    public float TerrainDistanceCullingMeters { get; set; } = 420.0f;
    public float TerrainMinLayerContribution { get; set; } = 0.005f;
    public float TerrainAutoTransitionWidthDegrees { get; set; } = 8.0f;
    public float TerrainAutoNoiseScale { get; set; } = 0.012f;
    public bool TerrainCurvatureMapEnabled { get; set; } = true;
    public TerrainLayerGpuDescriptor[] TerrainLayers { get; set; } = Array.Empty<TerrainLayerGpuDescriptor>();
}

public sealed class TerrainLayerGpuDescriptor
{
    public bool Enabled { get; set; } = true;
    public float PhysicalScaleMeters { get; set; } = 4.0f;
    public float NormalStrength { get; set; } = 1.0f;
    public float RoughnessScale { get; set; } = 1.0f;
    public float HeightInfluence { get; set; } = 0.65f;
    public float HeightBlendContrast { get; set; } = 0.55f;
    public bool AutoDistribution { get; set; }
    public float SlopeMinDeg { get; set; } = 0.0f;
    public float SlopeMaxDeg { get; set; } = 90.0f;
    public float AltitudeMinM { get; set; } = -250.0f;
    public float AltitudeMaxM { get; set; } = 450.0f;
    public float CurvatureInfluence { get; set; } = 0.0f;
    public float RegionalVariationStrength { get; set; } = 0.35f;
    public bool AntiTilingEnabled { get; set; } = true;
    public int AntiTilingQuality { get; set; } = 2;
    public bool TriplanarEnabled { get; set; } = true;
    public bool PreserveUvDirection { get; set; }
    public int BlendPriority { get; set; }
    public int DistributionSeed { get; set; } = 17;
    public int ManualPaintChannel { get; set; }
    public float ManualPaintPriority { get; set; } = 0.85f;
    public float Intensity { get; set; } = 1.0f;
    public bool NormalIsOpenGL { get; set; }
}

public sealed record TerrainVramDiagnostics(
    long Layer0VramBytes,
    long SecondaryLayersVramBytes,
    long ObjectMaterialsVramBytes,
    int ActiveSecondaryLayerCount,
    int CachedResourceHits,
    int LoadedObjectMaterialCount,
    long VramBudgetBytes);

public sealed record TerrainMaterialDiagnostics(
    int AlbedoWidth,
    int AlbedoHeight,
    int AlbedoMipLevels,
    int NormalWidth,
    int NormalHeight,
    int NormalMipLevels,
    int PackedWidth,
    int PackedHeight,
    int PackedMipLevels,
    int WeightMapSize,
    long EstimatedVramBytes,
    int AnisotropicLevel,
    float MipBias,
    int[]? SecondaryAlbedoWidths = null,
    int[]? SecondaryAlbedoHeights = null);

public sealed record RenderPassTiming(string Name, double GpuMs);

public sealed class RenderTelemetry
{
    public double Fps { get; init; }
    public double OnePercentLowFps { get; init; }
    public double FrameTimeMs { get; init; }
    public double GpuFrameTimeMs { get; init; }
    public double CpuFrameTimeMs { get; init; }
    public double RawFrameTimeMs { get; init; }
    public double RawGpuFrameTimeMs { get; init; }
    public double RawCpuFrameTimeMs { get; init; }
    public long GpuSampleFrameIndex { get; init; } = -1;
    public int GpuReadbackLatencyFrames { get; init; }
    public int ViewportWidth { get; init; }
    public int ViewportHeight { get; init; }
    public string GpuName { get; init; } = "GPU Desconhecida";
    public string GraphicsApi { get; init; } = "DirectX 12";
    public ulong DedicatedVramMb { get; init; }
    public ulong VramUsedMb { get; init; }
    public long ProcessRamMb { get; init; }
    public int DrawCalls { get; init; }
    public int TriangleCount { get; init; }
    public int ActiveFogVolumeCount { get; init; }
    public bool DeviceHealthy { get; init; } = true;
    public float AverageLuminance { get; init; } = 0.18f;
    public float CurrentEv100 { get; init; } = 14.2f;
    public IReadOnlyList<RenderPassTiming> PassTimings { get; init; } = Array.Empty<RenderPassTiming>();
}
