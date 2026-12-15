using System.Numerics;
using Engine.Graphics;

namespace Engine.Scene;

public enum EntityKind
{
    Folder,
    Terrain,
    Primitive,
    Atmosphere,
    Sun,
    SkyLight,
    VolumetricClouds,
    VolumetricLighting,
    FogVolume,
    PostProcessing
}

public enum PrimitiveKind
{
    Cube,
    Sphere,
    Cylinder,
    Plane
}

public sealed class TransformData
{
    public Vector3 Position { get; set; } = Vector3.Zero;
    public Vector3 Rotation { get; set; } = Vector3.Zero;
    public Vector3 Scale { get; set; } = Vector3.One;
}

public sealed class PbrMaterialData
{
    public bool IsCheckerboard { get; set; } = false;
    public string BaseColorHex { get; set; } = "#D1D5DB";
    public float Metallic { get; set; } = 0.0f;
    public float Roughness { get; set; } = 0.5f;
    public float AoFactor { get; set; } = 1.0f;
    public string EmissiveHex { get; set; } = "#000000";
    public float EmissiveIntensity { get; set; } = 0.0f;
    public bool IsStatic { get; set; } = true;
    public bool CastShadows { get; set; } = true;
    public string? AssetMaterialId { get; set; }
    public string? AssetMaterialDirectory { get; set; }
    public float UvScale { get; set; } = 1.0f;
    public float NormalStrength { get; set; } = 1.0f;
    public bool NormalIsOpenGL { get; set; }

    public TerrainMaterialParams ToRenderMaterial() => new()
    {
        IsCheckerboard = IsCheckerboard,
        BaseColor = TerrainComponentData.ParseHexColor(BaseColorHex, new Vector3(0.8f, 0.8f, 0.8f)),
        Metallic = Math.Clamp(Metallic, 0f, 1f),
        Roughness = Math.Clamp(Roughness, 0.04f, 1f),
        AoFactor = Math.Clamp(AoFactor, 0f, 1f),
        EmissiveColor = TerrainComponentData.ParseHexColor(EmissiveHex, Vector3.Zero) * Math.Max(0f, EmissiveIntensity),
        CastShadows = CastShadows,
        IsStatic = IsStatic,
        MaterialId = AssetMaterialId,
        UvScale = Math.Max(UvScale, 0.01f),
        NormalStrength = Math.Clamp(NormalStrength, 0f, 3f),
        NormalIsOpenGL = NormalIsOpenGL
    };
}

public sealed class FogVolumeComponentData
{
    // Geral
    public bool Enabled { get; set; } = true;
    public FogVolumeKind Kind { get; set; } = FogVolumeKind.Local;
    public FogVolumeShape Shape { get; set; } = FogVolumeShape.Box;
    public FogCoverageMode CoverageMode { get; set; } = FogCoverageMode.CustomRegion;
    public string? TargetTerrainId { get; set; }
    public float CoverageMarginMeters { get; set; } = 20f;
    public FogPreset Preset { get; set; } = FogPreset.SoftGroundFog;
    public bool ShowBounds { get; set; } = true;
    public FogBlendMode BlendMode { get; set; } = FogBlendMode.Additive;
    public int Priority { get; set; } = 0;

    // Dimensões em metros (combinadas com Transform.Scale)
    public float WidthMeters { get; set; } = 40f;
    public float LengthMeters { get; set; } = 40f;
    public float HeightMeters { get; set; } = 12f;

    // Aparência & Transparência
    public string ColorHex { get; set; } = "#EBF2FA";
    public float TransparencyPercent { get; set; } = 18f; // 0 = opaco pela densidade física, 100 = invisível
    public float Density { get; set; } = 0.032f;
    public float Intensity { get; set; } = 1.0f;
    public float Extinction { get; set; } = 1.0f;
    public float Absorption { get; set; } = 0.04f;
    public string EmissiveColorHex { get; set; } = "#000000";
    public float EmissiveIntensity { get; set; } = 0.0f;

    // Altura e Terreno
    public bool TerrainFollowing { get; set; } = true;
    public float BaseHeightMeters { get; set; } = 0.0f;
    public float HeightOffsetMeters { get; set; } = 0.0f;
    public float LayerThicknessMeters { get; set; } = 10.0f;
    public float MinAltitudeMeters { get; set; } = -50.0f;
    public float MaxAltitudeMeters { get; set; } = 600.0f;
    public float HeightFalloff { get; set; } = 0.16f;
    public float TerrainReliefInfluence { get; set; } = 1.0f;
    public float DepressionConcentration { get; set; } = 0.5f;
    public float ElevationDissipation { get; set; } = 0.4f;

    // Formato e Dissipação
    public float EdgeSoftness { get; set; } = 0.42f;
    public float HorizontalFalloff { get; set; } = 0.35f;
    public float VerticalFalloff { get; set; } = 0.35f;
    public float RadialFalloff { get; set; } = 0.30f;
    public float BottomFade { get; set; } = 0.08f;
    public float TopFade { get; set; } = 0.55f;
    public float FadeDistanceMeters { get; set; } = 6.0f;

    // Ruído Procedural 3D
    public bool NoiseEnabled { get; set; } = true;
    public float NoiseScale { get; set; } = 0.032f;
    public float NoiseStrength { get; set; } = 0.42f;
    public float NoiseContrast { get; set; } = 1.15f;
    public float DetailScale { get; set; } = 0.095f;
    public float DetailStrength { get; set; } = 0.25f;
    public float Turbulence { get; set; } = 0.35f;
    public int NoiseSeed { get; set; } = 1337;
    public int Octaves { get; set; } = 3;

    // Movimento e Vento (tempo em segundos em engine; não altera Transform.Position no disco)
    public bool AnimationEnabled { get; set; } = true;
    public bool AnimationPaused { get; set; } = false;
    public FogMovementMode MovementMode { get; set; } = FogMovementMode.InternalFlow;
    public float WindSpeedMps { get; set; } = 2.2f;
    public float WindDirectionDegrees { get; set; } = 35f;
    public float WindDirectionX { get; set; } = 0.819f;
    public float WindDirectionZ { get; set; } = 0.574f;
    public float VerticalMovement { get; set; } = 0.08f;
    public float TurbulenceSpeed { get; set; } = 0.65f;
    public float DetailAnimationSpeed { get; set; } = 1.25f;
    public float MovementScale { get; set; } = 1.0f;
    public float AnimationTimeScale { get; set; } = 1.0f;
    public bool UseGlobalWind { get; set; } = false;
    public bool LoopMovement { get; set; } = true;
    public float MaxDriftDistanceMeters { get; set; } = 30.0f;

    // Iluminação e God Rays
    public bool ReceiveSunLight { get; set; } = true;
    public bool ReceiveSkyLight { get; set; } = true;
    public bool ReceiveObjectShadows { get; set; } = true;
    public bool ReceiveCloudShadows { get; set; } = true;
    public bool AffectGodRays { get; set; } = true;
    public float Anisotropy { get; set; } = 0.72f;
    public float Scattering { get; set; } = 1.0f;
    public float MultipleScattering { get; set; } = 0.32f;

    // Desempenho
    public float MaxRenderDistanceMeters { get; set; } = 900.0f;
    public FogQualityPreset QualityPreset { get; set; } = FogQualityPreset.Gtx1650Optimized;
    public int LodLevel { get; set; } = 0;
    public bool TemporalReprojection { get; set; } = true;

    public FogVolumeComponentData Clone()
    {
        return (FogVolumeComponentData)MemberwiseClone();
    }

    public static FogVolumeComponentData CreateForType(FogVolumeKind kind, FogVolumeShape shape = FogVolumeShape.Box)
    {
        var d = new FogVolumeComponentData { Kind = kind, Shape = shape };
        switch (kind)
        {
            case FogVolumeKind.Global:
                d.Shape = FogVolumeShape.Box;
                d.CoverageMode = FogCoverageMode.WholeWorld;
                d.WidthMeters = 4000f;
                d.LengthMeters = 4000f;
                d.HeightMeters = 180f;
                d.Density = 0.0028f;
                d.TransparencyPercent = 10f;
                d.EdgeSoftness = 0.25f;
                d.HeightFalloff = 0.018f;
                d.MaxRenderDistanceMeters = 2500f;
                d.NoiseStrength = 0.22f;
                d.Preset = FogPreset.MorningMist;
                break;

            case FogVolumeKind.Ground:
                d.Shape = FogVolumeShape.Box;
                d.CoverageMode = FogCoverageMode.SelectedTerrain;
                d.WidthMeters = 180f;
                d.LengthMeters = 180f;
                d.HeightMeters = 6.5f;
                d.LayerThicknessMeters = 5.5f;
                d.TerrainFollowing = true;
                d.Density = 0.048f;
                d.TransparencyPercent = 16f;
                d.HeightFalloff = 0.38f;
                d.EdgeSoftness = 0.45f;
                d.TopFade = 0.68f;
                d.BottomFade = 0.05f;
                d.WindSpeedMps = 1.6f;
                d.Preset = FogPreset.SoftGroundFog;
                break;

            case FogVolumeKind.Height:
                d.Shape = FogVolumeShape.Box;
                d.CoverageMode = FogCoverageMode.WholeWorld;
                d.WidthMeters = 3000f;
                d.LengthMeters = 3000f;
                d.HeightMeters = 260f;
                d.Density = 0.0065f;
                d.HeightFalloff = 0.025f;
                d.NoiseStrength = 0.28f;
                d.Preset = FogPreset.MountainFog;
                break;

            case FogVolumeKind.Layered:
                d.Shape = FogVolumeShape.Box;
                d.CoverageMode = FogCoverageMode.SelectedTerrain;
                d.WidthMeters = 320f;
                d.LengthMeters = 320f;
                d.HeightMeters = 18f;
                d.BaseHeightMeters = 8f;
                d.LayerThicknessMeters = 12f;
                d.Density = 0.036f;
                d.BottomFade = 0.40f;
                d.TopFade = 0.45f;
                d.Preset = FogPreset.MountainFog;
                break;

            case FogVolumeKind.Local:
            default:
                d.Shape = shape;
                d.WidthMeters = 24f;
                d.LengthMeters = 24f;
                d.HeightMeters = 10f;
                d.Density = 0.055f;
                d.EdgeSoftness = 0.48f;
                d.HorizontalFalloff = 0.42f;
                d.VerticalFalloff = 0.42f;
                d.RadialFalloff = 0.42f;
                d.Preset = FogPreset.ForestFog;
                break;
        }
        return d;
    }

    public static void ApplyPreset(FogVolumeComponentData f, FogPreset preset)
    {
        f.Preset = preset;
        switch (preset)
        {
            case FogPreset.SoftGroundFog: // Névoa Rasteira Cinematográfica
                f.ColorHex = "#EDF3FA";
                f.TransparencyPercent = 20f;
                f.Density = 0.036f;
                f.Intensity = 1.15f;
                f.Extinction = 1.0f;
                f.Absorption = 0.03f;
                f.TerrainFollowing = true;
                f.HeightFalloff = 0.34f;
                f.LayerThicknessMeters = 6.5f;
                f.TopFade = 0.80f;
                f.EdgeSoftness = 0.52f;
                f.WindSpeedMps = 1.3f;
                f.NoiseEnabled = true;
                f.NoiseScale = 0.024f;
                f.NoiseStrength = 0.72f;
                f.NoiseContrast = 1.25f;
                f.DetailStrength = 0.35f;
                f.Turbulence = 0.55f;
                f.Anisotropy = 0.74f;
                f.MultipleScattering = 0.42f;
                break;

            case FogPreset.MorningMist: // Névoa Matinal Realista
                f.ColorHex = "#E8F0FC";
                f.TransparencyPercent = 14f;
                f.Density = 0.022f;
                f.Intensity = 1.18f;
                f.HeightFalloff = 0.06f;
                f.EdgeSoftness = 0.50f;
                f.WindSpeedMps = 1.1f;
                f.NoiseEnabled = true;
                f.NoiseScale = 0.022f;
                f.NoiseStrength = 0.65f;
                f.NoiseContrast = 1.18f;
                f.Turbulence = 0.45f;
                f.Anisotropy = 0.76f;
                f.MultipleScattering = 0.48f;
                break;

            case FogPreset.ForestFog: // Névoa de Floresta
                f.ColorHex = "#DDEAE4";
                f.TransparencyPercent = 10f;
                f.Density = 0.044f;
                f.Intensity = 1.28f;
                f.AffectGodRays = true;
                f.Anisotropy = 0.80f;
                f.Scattering = 1.35f;
                f.MultipleScattering = 0.45f;
                f.NoiseEnabled = true;
                f.NoiseScale = 0.028f;
                f.NoiseStrength = 0.74f;
                f.Turbulence = 0.52f;
                f.EdgeSoftness = 0.56f;
                f.WindSpeedMps = 0.9f;
                break;

            case FogPreset.RiverFog: // Névoa de Rio
                f.ColorHex = "#E2EFFA";
                f.TransparencyPercent = 15f;
                f.Density = 0.050f;
                f.Intensity = 1.20f;
                f.TerrainFollowing = true;
                f.HeightFalloff = 0.48f;
                f.LayerThicknessMeters = 5.2f;
                f.TopFade = 0.85f;
                f.EdgeSoftness = 0.58f;
                f.WindSpeedMps = 2.1f;
                f.MovementMode = FogMovementMode.InternalFlow;
                f.NoiseEnabled = true;
                f.NoiseScale = 0.026f;
                f.NoiseStrength = 0.76f;
                f.Turbulence = 0.60f;
                break;

            case FogPreset.MountainFog: // Névoa de Montanha
                f.ColorHex = "#DFE7F2";
                f.TransparencyPercent = 12f;
                f.Density = 0.026f;
                f.Intensity = 1.15f;
                f.HeightFalloff = 0.028f;
                f.EdgeSoftness = 0.54f;
                f.NoiseEnabled = true;
                f.NoiseScale = 0.019f;
                f.NoiseStrength = 0.68f;
                f.WindSpeedMps = 2.8f;
                f.Anisotropy = 0.72f;
                break;

            case FogPreset.DenseFog: // Névoa Densa
                f.ColorHex = "#D2DBE6";
                f.TransparencyPercent = 0f;
                f.Density = 0.090f;
                f.Extinction = 1.30f;
                f.Intensity = 1.15f;
                f.Anisotropy = 0.60f;
                f.MultipleScattering = 0.62f;
                f.NoiseEnabled = true;
                f.NoiseScale = 0.025f;
                f.NoiseStrength = 0.58f;
                f.EdgeSoftness = 0.52f;
                break;

            case FogPreset.RoadFog: // Névoa de Estrada
                f.ColorHex = "#E4EAF2";
                f.TransparencyPercent = 22f;
                f.Density = 0.036f;
                f.Intensity = 1.15f;
                f.TerrainFollowing = true;
                f.LayerThicknessMeters = 4.5f;
                f.HeightFalloff = 0.42f;
                f.TopFade = 0.84f;
                f.WindSpeedMps = 1.6f;
                f.NoiseEnabled = true;
                f.NoiseScale = 0.030f;
                f.NoiseStrength = 0.78f;
                f.Turbulence = 0.58f;
                break;

            case FogPreset.NightFog: // Névoa Noturna
                f.ColorHex = "#6B82A8";
                f.TransparencyPercent = 18f;
                f.Density = 0.038f;
                f.Intensity = 0.55f;
                f.Anisotropy = 0.46f;
                f.MultipleScattering = 0.22f;
                f.ReceiveSkyLight = true;
                f.NoiseEnabled = true;
                f.NoiseScale = 0.026f;
                f.NoiseStrength = 0.64f;
                break;

            case FogPreset.ColoredFog:
                f.ColorHex = "#8B5CF6";
                f.TransparencyPercent = 15f;
                f.Density = 0.062f;
                f.Intensity = 1.25f;
                f.Scattering = 1.15f;
                f.NoiseStrength = 0.45f;
                break;
        }
    }

    public void CoverTerrain(SceneEntity terrainEntity, float marginMeters)
    {
        if (terrainEntity.Terrain is null) return;
        CoverageMarginMeters = Math.Clamp(marginMeters, 0f, 1000f);
        WidthMeters = terrainEntity.Terrain.WidthMeters + CoverageMarginMeters * 2f;
        LengthMeters = terrainEntity.Terrain.LengthMeters + CoverageMarginMeters * 2f;
        CoverageMode = FogCoverageMode.SelectedTerrain;
        TargetTerrainId = terrainEntity.Id;
    }
}

public sealed class PrimitiveComponentData
{
    public PrimitiveKind Shape { get; set; } = PrimitiveKind.Cube;
    public string? GltfAssetPath { get; set; }
    public PbrMaterialData Material { get; set; } = new();
    public Dictionary<int, PbrMaterialData>? SubmeshOverrides { get; set; }
}

public sealed class TerrainComponentData
{
    public float WidthMeters { get; set; } = 2000f;
    public float LengthMeters { get; set; } = 2000f;
    public int Resolution { get; set; } = 129;
    public float MaxHeightMeters { get; set; } = 100f;
    public float MinHeightMeters { get; set; } = -500f;
    public int ChunkSizeQuads { get; set; } = 64;
    public string? HeightmapRelativePath { get; set; }
    public string? OriginalHeightmapRelativePath { get; set; }
    public float LodScreenErrorScale { get; set; } = 1.0f;
    public string MaterialName { get; set; } = "Quadriculado Procedural";
    public float TileSizeMeters { get; set; } = 8.0f;
    public string PrimaryColorHex { get; set; } = "#9EA6B2";
    public string SecondaryColorHex { get; set; } = "#525966";
    public float LineIntensity { get; set; } = 0.35f;
    public float Roughness { get; set; } = 0.78f;
    public float Metallic { get; set; } = 0.0f;
    public bool TriplanarCheckerboard { get; set; } = true;

    public TerrainMaterialParams ToMaterialParams()
    {
        return new TerrainMaterialParams
        {
            IsCheckerboard = true,
            Roughness = Math.Clamp(Roughness, 0.05f, 1f),
            Metallic = Math.Clamp(Metallic, 0f, 1f),
            TileSizeMeters = Math.Clamp(TileSizeMeters, 0.25f, 256f),
            PrimaryColor = ParseHexColor(PrimaryColorHex, new Vector3(0.62f, 0.65f, 0.70f)),
            SecondaryColor = ParseHexColor(SecondaryColorHex, new Vector3(0.32f, 0.35f, 0.40f)),
            LineIntensity = Math.Clamp(LineIntensity, 0f, 1f),
            CastShadows = true,
            IsStatic = true,
            TriplanarCheckerboard = TriplanarCheckerboard
        };
    }

    public static Vector3 ParseHexColor(string hex, Vector3 fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var s = hex.Trim().TrimStart('#');
        if (s.Length != 6) return fallback;
        if (byte.TryParse(s[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            byte.TryParse(s[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            byte.TryParse(s[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            // Convert sRGB hex color to linear space
            return new Vector3(
                MathF.Pow(r / 255f, 2.2f),
                MathF.Pow(g / 255f, 2.2f),
                MathF.Pow(b / 255f, 2.2f));
        }
        return fallback;
    }
}

public sealed class BakedLightingMetadata
{
    public bool HasBakedData { get; set; }
    public bool IsDirty { get; set; }
    public DateTime? LastBakedUtc { get; set; }
    public float BakedSunElevation { get; set; }
    public float BakedSunAzimuth { get; set; }
    public int LightmapResolution { get; set; } = 512;
    public int TexelsPerMeter { get; set; } = 4;
    public int SamplesPerTexel { get; set; } = 24;
    public int BounceCount { get; set; } = 2;
    public float MaxRayDistance { get; set; } = 120.0f;
    public bool Denoising { get; set; } = true;
    public int ProbeCount { get; set; }
}

public sealed class SceneEnvironmentData
{
    public GraphicsPreset Preset { get; set; } = GraphicsPreset.Gtx1650Optimized;
    public DebugViewMode DebugView { get; set; } = DebugViewMode.Lit;
    public AtmosphereSettings Atmosphere { get; set; } = AtmosphereSettings.CreateEarthDefaults();
    public SunSettings Sun { get; set; } = new();
    public GlobalIlluminationSettings GlobalIllumination { get; set; } = new();
    public AmbientOcclusionSettings AmbientOcclusion { get; set; } = new();
    public PostProcessingSettings PostProcessing { get; set; } = new();
    public VolumetricCloudSettings VolumetricClouds { get; set; } = new();
    public VolumetricLightingSettings VolumetricLighting { get; set; } = new();
    public BakedLightingMetadata BakedLighting { get; set; } = new();
}

public sealed class SceneEntity
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? ParentId { get; set; }
    public string Name { get; set; } = "Entidade";
    public EntityKind Kind { get; set; } = EntityKind.Terrain;
    public bool Visible { get; set; } = true;
    public TransformData Transform { get; set; } = new();
    public TerrainComponentData? Terrain { get; set; }
    public PrimitiveComponentData? Primitive { get; set; }
    public FogVolumeComponentData? FogVolume { get; set; }
}

public sealed class SceneCameraState
{
    public Vector3 Position { get; set; } = new(0f, 18f, 38f);
    public float YawDegrees { get; set; } = -90f;
    public float PitchDegrees { get; set; } = -12f;
    public float MoveSpeed { get; set; } = 35f;
    public float FovDegrees { get; set; } = 60f;
    public float NearPlane { get; set; } = 0.25f;
    public float FarPlane { get; set; } = 15000f;
}

public sealed class CarPose {
    public string TerrainId {get;set;}="";
    public float X{get;set;}
    public float Z{get;set;}
    public float Yaw{get;set;}
}
public sealed class SceneDocument
{
    public bool SerraRoad {get;set;}
    public CarPose? Porsche911 {get;set;}
    public Grove Grove {get;set;}=new();
    public int FormatVersion { get; set; } = 2;
    public string Name { get; set; } = "Cena Principal";
    public string? SelectedEntityId { get; set; }
    public SceneCameraState Camera { get; set; } = new();
    public SceneEnvironmentData Environment { get; set; } = new();
    public List<SceneEntity> Entities { get; set; } = new();
}

public static class SceneEnvironmentHelper
{
    public const string EnvFolderId = "env-root-folder";
    public const string SkyAtmosphereId = "env-sky-atmosphere";
    public const string SunEntityId = "env-sun";
    public const string SkyLightId = "env-sky-light";
    public const string VolumetricCloudsId = "env-volumetric-clouds";
    public const string VolumetricLightingId = "env-volumetric-lighting";
    public const string FogFolderId = "env-fog-folder";
    public const string PostProcessingId = "env-post-processing";

    /// <summary>
    /// Ensures Ambiente hierarchy entities exist exactly once (migrating Phase 1/2/3 scenes cleanly).
    /// </summary>
    public static void EnsureEnvironmentEntities(SceneDocument scene)
    {
        scene.Environment ??= new SceneEnvironmentData();
        scene.Environment.Atmosphere ??= AtmosphereSettings.CreateEarthDefaults();
        scene.Environment.Sun ??= new SunSettings();
        scene.Environment.GlobalIllumination ??= new GlobalIlluminationSettings();
        scene.Environment.AmbientOcclusion ??= new AmbientOcclusionSettings();
        scene.Environment.PostProcessing ??= new PostProcessingSettings();
        scene.Environment.VolumetricClouds ??= new VolumetricCloudSettings();
        scene.Environment.VolumetricLighting ??= new VolumetricLightingSettings();
        scene.Environment.BakedLighting ??= new BakedLightingMetadata();

        if (!scene.Entities.Any(e => e.Id == EnvFolderId || e.Kind == EntityKind.Folder && e.Name == "Ambiente"))
        {
            scene.Entities.Add(new SceneEntity
            {
                Id = EnvFolderId,
                Name = "Ambiente",
                Kind = EntityKind.Folder,
                Visible = true
            });
        }

        string folderId = scene.Entities.First(e => e.Id == EnvFolderId || (e.Kind == EntityKind.Folder && e.Name == "Ambiente")).Id;

        if (!scene.Entities.Any(e => e.Kind == EntityKind.Atmosphere))
        {
            scene.Entities.Add(new SceneEntity
            {
                Id = SkyAtmosphereId,
                ParentId = folderId,
                Name = "Atmosfera do Céu",
                Kind = EntityKind.Atmosphere,
                Visible = true
            });
        }

        if (!scene.Entities.Any(e => e.Kind == EntityKind.Sun))
        {
            scene.Entities.Add(new SceneEntity
            {
                Id = SunEntityId,
                ParentId = folderId,
                Name = "Sol",
                Kind = EntityKind.Sun,
                Visible = true
            });
        }

        if (!scene.Entities.Any(e => e.Kind == EntityKind.SkyLight))
        {
            scene.Entities.Add(new SceneEntity
            {
                Id = SkyLightId,
                ParentId = folderId,
                Name = "Luz do Céu",
                Kind = EntityKind.SkyLight,
                Visible = true
            });
        }

        if (!scene.Entities.Any(e => e.Kind == EntityKind.VolumetricClouds))
        {
            scene.Entities.Add(new SceneEntity
            {
                Id = VolumetricCloudsId,
                ParentId = folderId,
                Name = "Nuvens Volumétricas",
                Kind = EntityKind.VolumetricClouds,
                Visible = true
            });
        }

        if (!scene.Entities.Any(e => e.Kind == EntityKind.VolumetricLighting))
        {
            scene.Entities.Add(new SceneEntity
            {
                Id = VolumetricLightingId,
                ParentId = folderId,
                Name = "Iluminação Volumétrica",
                Kind = EntityKind.VolumetricLighting,
                Visible = true
            });
        }

        if (!scene.Entities.Any(e => e.Id == FogFolderId || (e.Kind == EntityKind.Folder && e.Name == "Névoas Volumétricas")))
        {
            scene.Entities.Add(new SceneEntity
            {
                Id = FogFolderId,
                ParentId = folderId,
                Name = "Névoas Volumétricas",
                Kind = EntityKind.Folder,
                Visible = true
            });
        }

        if (!scene.Entities.Any(e => e.Kind == EntityKind.PostProcessing))
        {
            scene.Entities.Add(new SceneEntity
            {
                Id = PostProcessingId,
                ParentId = folderId,
                Name = "Pós-Processamento",
                Kind = EntityKind.PostProcessing,
                Visible = true
            });
        }
    }

    public static void ApplyGraphicsPreset(SceneEnvironmentData env, GraphicsPreset preset)
    {
        env.Preset = preset;
        switch (preset)
        {
            case GraphicsPreset.Low:
                env.Sun.CascadeCount = 2;
                env.Sun.ShadowResolution = 1024;
                env.Sun.ShadowFilter = ShadowFilterMode.Pcf;
                env.Sun.ShadowDistance = 260f;
                env.GlobalIllumination.Mode = GlobalIlluminationMode.SkyIrradiance;
                env.AmbientOcclusion.Mode = AmbientOcclusionMode.Ssao;
                env.AmbientOcclusion.HalfResolution = true;
                env.Atmosphere.SkyQuality = 1;
                VolumetricCloudSettings.ApplyQualityPreset(env.VolumetricClouds, CloudQualityPreset.Low);
                VolumetricLightingSettings.ApplyQualityPreset(env.VolumetricLighting, VolumetricQualityPreset.Low);
                break;

            case GraphicsPreset.Medium:
                env.Sun.CascadeCount = 3;
                env.Sun.ShadowResolution = 1024;
                env.Sun.ShadowFilter = ShadowFilterMode.Pcf;
                env.Sun.ShadowDistance = 360f;
                env.GlobalIllumination.Mode = GlobalIlluminationMode.BakedProbes;
                env.AmbientOcclusion.Mode = AmbientOcclusionMode.Gtao;
                env.AmbientOcclusion.HalfResolution = true;
                env.Atmosphere.SkyQuality = 2;
                VolumetricCloudSettings.ApplyQualityPreset(env.VolumetricClouds, CloudQualityPreset.Medium);
                VolumetricLightingSettings.ApplyQualityPreset(env.VolumetricLighting, VolumetricQualityPreset.Medium);
                break;

            case GraphicsPreset.High:
                env.Sun.CascadeCount = 4;
                env.Sun.ShadowResolution = 2048;
                env.Sun.ShadowFilter = ShadowFilterMode.Pcf;
                env.Sun.ShadowDistance = 500f;
                env.GlobalIllumination.Mode = GlobalIlluminationMode.Hybrid;
                env.AmbientOcclusion.Mode = AmbientOcclusionMode.Gtao;
                env.AmbientOcclusion.HalfResolution = false;
                env.Atmosphere.SkyQuality = 2;
                VolumetricCloudSettings.ApplyQualityPreset(env.VolumetricClouds, CloudQualityPreset.High);
                VolumetricLightingSettings.ApplyQualityPreset(env.VolumetricLighting, VolumetricQualityPreset.High);
                break;

            case GraphicsPreset.Ultra:
                env.Sun.CascadeCount = 4;
                env.Sun.ShadowResolution = 4096;
                env.Sun.ShadowFilter = ShadowFilterMode.Pcss;
                env.Sun.ShadowDistance = 700f;
                env.GlobalIllumination.Mode = GlobalIlluminationMode.Hybrid;
                env.AmbientOcclusion.Mode = AmbientOcclusionMode.Gtao;
                env.AmbientOcclusion.HalfResolution = false;
                env.Atmosphere.SkyQuality = 3;
                VolumetricCloudSettings.ApplyQualityPreset(env.VolumetricClouds, CloudQualityPreset.Ultra);
                VolumetricLightingSettings.ApplyQualityPreset(env.VolumetricLighting, VolumetricQualityPreset.Ultra);
                break;

            case GraphicsPreset.Gtx1650Optimized:
                env.Sun.CascadeCount = 4;
                env.Sun.ShadowResolution = 2048;
                env.Sun.ShadowFilter = ShadowFilterMode.Pcf;
                env.Sun.ShadowDistance = 450f;
                env.GlobalIllumination.Mode = GlobalIlluminationMode.Hybrid;
                env.AmbientOcclusion.Mode = AmbientOcclusionMode.Gtao;
                env.AmbientOcclusion.HalfResolution = true;
                env.Atmosphere.SkyQuality = 2;
                VolumetricCloudSettings.ApplyQualityPreset(env.VolumetricClouds, CloudQualityPreset.Gtx1650Optimized);
                VolumetricLightingSettings.ApplyQualityPreset(env.VolumetricLighting, VolumetricQualityPreset.Gtx1650Optimized);
                break;

            case GraphicsPreset.Cinematic:
                env.Sun.CascadeCount = 4;
                env.Sun.ShadowResolution = 4096;
                env.Sun.ShadowFilter = ShadowFilterMode.Pcss;
                env.Sun.ShadowDistance = 850f;
                env.GlobalIllumination.Mode = GlobalIlluminationMode.Hybrid;
                env.AmbientOcclusion.Mode = AmbientOcclusionMode.Gtao;
                env.AmbientOcclusion.HalfResolution = false;
                env.Atmosphere.SkyQuality = 3;
                VolumetricCloudSettings.ApplyQualityPreset(env.VolumetricClouds, CloudQualityPreset.Ultra);
                VolumetricLightingSettings.ApplyQualityPreset(env.VolumetricLighting, VolumetricQualityPreset.Ultra);
                break;

            case GraphicsPreset.Custom:
                // Preserva todos os ajustes manuais do usuário
                break;
        }
    }
}
