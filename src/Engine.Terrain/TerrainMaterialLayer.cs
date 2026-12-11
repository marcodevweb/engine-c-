namespace Engine.Terrain;

/// <summary>
/// Independent terrain surface layer configuration supporting physical scale,
/// manual paint channel binding, world-space geological distribution rules,
/// height-blending priority, anti-tiling, and triplanar projection.
/// </summary>
public sealed class TerrainMaterialLayer
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Material Padrão";
    public string AssetId { get; set; } = "builtin.checkerboard";
    public string CategoryKey { get; set; } = "soil";
    public string? MaterialPath { get; set; }
    public string? ThumbnailDataUrl { get; set; }
    public string ResolutionLabel { get; set; } = "2K";

    public bool Visible { get; set; } = true;
    public bool Locked { get; set; }
    public float Intensity { get; set; } = 1.0f;

    // Physical dimensions & shading controls
    public float PhysicalScaleMeters { get; set; } = 4.0f;
    public float NormalStrength { get; set; } = 1.0f;
    public float RoughnessScale { get; set; } = 1.0f;
    public float HeightBlendContrast { get; set; } = 0.55f;
    public float HeightInfluence { get; set; } = 0.65f;

    // Manual paint & automatic distribution
    public int ManualPaintChannel { get; set; } = -1; // -1 = inferred from slot index (0..3)
    public float ManualPaintPriority { get; set; } = 0.85f;
    public bool AutoDistribution { get; set; }
    public float AltitudeMinMeters { get; set; } = -250.0f;
    public float AltitudeMaxMeters { get; set; } = 450.0f;
    public float SlopeMinDegrees { get; set; } = 0.0f;
    public float SlopeMaxDegrees { get; set; } = 90.0f;
    public float CurvatureInfluence { get; set; } = 0.0f; // >0 ridges, <0 depressions/basins
    public float RegionalVariationStrength { get; set; } = 0.35f;

    // Anti-tiling & projection
    public bool AntiTilingEnabled { get; set; } = true;
    public int AntiTilingQuality { get; set; } = 2;
    public bool TriplanarEnabled { get; set; } = true;
    public bool PreserveUvDirection { get; set; }
    public int BlendPriority { get; set; } = 0;
    public int DistributionSeed { get; set; } = 17;

    public TerrainMaterialLayer Clone() => new()
    {
        Id = Id,
        Name = Name,
        AssetId = AssetId,
        CategoryKey = CategoryKey,
        MaterialPath = MaterialPath,
        ThumbnailDataUrl = ThumbnailDataUrl,
        ResolutionLabel = ResolutionLabel,
        Visible = Visible,
        Locked = Locked,
        Intensity = Intensity,
        PhysicalScaleMeters = PhysicalScaleMeters,
        NormalStrength = NormalStrength,
        RoughnessScale = RoughnessScale,
        HeightBlendContrast = HeightBlendContrast,
        HeightInfluence = HeightInfluence,
        ManualPaintChannel = ManualPaintChannel,
        ManualPaintPriority = ManualPaintPriority,
        AutoDistribution = AutoDistribution,
        AltitudeMinMeters = AltitudeMinMeters,
        AltitudeMaxMeters = AltitudeMaxMeters,
        SlopeMinDegrees = SlopeMinDegrees,
        SlopeMaxDegrees = SlopeMaxDegrees,
        CurvatureInfluence = CurvatureInfluence,
        RegionalVariationStrength = RegionalVariationStrength,
        AntiTilingEnabled = AntiTilingEnabled,
        AntiTilingQuality = AntiTilingQuality,
        TriplanarEnabled = TriplanarEnabled,
        PreserveUvDirection = PreserveUvDirection,
        BlendPriority = BlendPriority,
        DistributionSeed = DistributionSeed
    };

    public void ApplyRecommendedDefaults(string? categoryKey = null)
    {
        string cat = (categoryKey ?? CategoryKey).Trim().ToLowerInvariant();
        CategoryKey = string.IsNullOrWhiteSpace(cat) ? "soil" : cat;

        switch (cat)
        {
            case "rock":
            case "rocha":
                PhysicalScaleMeters = 5.5f;
                NormalStrength = 1.15f;
                RoughnessScale = 1.0f;
                HeightInfluence = 0.80f;
                HeightBlendContrast = 0.72f;
                AutoDistribution = true;
                SlopeMinDegrees = 22.0f;
                SlopeMaxDegrees = 90.0f;
                AltitudeMinMeters = -100.0f;
                AltitudeMaxMeters = 800.0f;
                CurvatureInfluence = 0.45f;
                RegionalVariationStrength = 0.42f;
                AntiTilingEnabled = true;
                AntiTilingQuality = 2;
                TriplanarEnabled = true;
                PreserveUvDirection = false;
                BlendPriority = 3;
                break;

            case "gravel":
            case "cascalho":
                PhysicalScaleMeters = 3.2f;
                NormalStrength = 1.08f;
                RoughnessScale = 1.04f;
                HeightInfluence = 0.76f;
                HeightBlendContrast = 0.68f;
                AutoDistribution = true;
                SlopeMinDegrees = 6.0f;
                SlopeMaxDegrees = 38.0f;
                AltitudeMinMeters = -150.0f;
                AltitudeMaxMeters = 450.0f;
                CurvatureInfluence = 0.15f;
                RegionalVariationStrength = 0.55f;
                AntiTilingEnabled = true;
                AntiTilingQuality = 2;
                TriplanarEnabled = false;
                PreserveUvDirection = false;
                BlendPriority = 2;
                break;

            case "mud":
            case "sediment":
            case "sedimentos":
            case "sand":
                PhysicalScaleMeters = 3.6f;
                NormalStrength = 0.92f;
                RoughnessScale = 0.96f;
                HeightInfluence = 0.58f;
                HeightBlendContrast = 0.52f;
                AutoDistribution = true;
                SlopeMinDegrees = 0.0f;
                SlopeMaxDegrees = 18.0f;
                AltitudeMinMeters = -300.0f;
                AltitudeMaxMeters = 140.0f;
                CurvatureInfluence = -0.60f;
                RegionalVariationStrength = 0.48f;
                AntiTilingEnabled = true;
                AntiTilingQuality = 2;
                TriplanarEnabled = false;
                PreserveUvDirection = false;
                BlendPriority = 1;
                break;

            case "wood":
            case "madeira":
            case "brick":
            case "fabric":
                PhysicalScaleMeters = 2.0f;
                NormalStrength = 0.95f;
                RoughnessScale = 1.0f;
                HeightInfluence = 0.45f;
                HeightBlendContrast = 0.50f;
                AutoDistribution = false;
                AntiTilingEnabled = false;
                AntiTilingQuality = 0;
                TriplanarEnabled = false;
                PreserveUvDirection = true;
                BlendPriority = 0;
                break;

            default: // soil / ground / fine dirt
                PhysicalScaleMeters = 4.0f;
                NormalStrength = 1.0f;
                RoughnessScale = 1.0f;
                HeightInfluence = 0.65f;
                HeightBlendContrast = 0.58f;
                AutoDistribution = cat is "fine_soil" or "compacted_soil";
                SlopeMinDegrees = 0.0f;
                SlopeMaxDegrees = 32.0f;
                AltitudeMinMeters = -300.0f;
                AltitudeMaxMeters = 350.0f;
                CurvatureInfluence = -0.15f;
                RegionalVariationStrength = 0.40f;
                AntiTilingEnabled = true;
                AntiTilingQuality = 2;
                TriplanarEnabled = false;
                PreserveUvDirection = false;
                BlendPriority = 0;
                break;
        }
    }
}
