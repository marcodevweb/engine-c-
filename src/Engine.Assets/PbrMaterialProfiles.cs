namespace Engine.Assets;

/// <summary>Material families used to choose safe physical, synthesis, and texture-mapping defaults.</summary>
public enum PbrMaterialCategory
{
    Soil, Grass, Sand, Gravel, Rock, Mud, Asphalt, Concrete, Brick, Wood,
    Metal, Glass, Plastic, Ceramic, Marble, Fabric, Leather, Foliage,
    AutomotivePaint, Architectural, Object, Custom
}

public sealed record PbrMaterialProfile(
    PbrMaterialCategory Category,
    float Roughness,
    float Metallic,
    float Specular,
    float NormalStrength,
    float HeightStrength,
    bool Tileable,
    bool PreserveUvOrientation,
    bool Triplanar,
    string MappingMode,
    bool AntiTilingEnabled,
    float StochasticBlend,
    float MacroVariationStrength,
    float MicroVariationStrength,
    float PhysicalScaleMeters = 4.0f,
    float MesoScaleMeters = 18.0f,
    float MacroScaleMeters = 96.0f,
    float MultiLayerDefaultStrength = 0.0f,
    float HeightBlendDefaultStrength = 0.55f,
    int AntiTilingQuality = 2)
{
    public string AssetFolder => Category == PbrMaterialCategory.Soil ? "Ground" : Category.ToString();

    public bool IsGeological => Category is PbrMaterialCategory.Soil or PbrMaterialCategory.Sand
        or PbrMaterialCategory.Gravel or PbrMaterialCategory.Rock or PbrMaterialCategory.Grass
        or PbrMaterialCategory.Mud;
}

/// <summary>Classifies imported material packages and provides category-specific starting values.</summary>
public static class PbrMaterialClassifier
{
    private static readonly (PbrMaterialCategory Category, string[] Terms)[] Categories =
    [
        (PbrMaterialCategory.AutomotivePaint, ["automotive", "carpaint", "car_paint", "vehicle paint"]),
        (PbrMaterialCategory.Foliage, ["foliage", "leaf", "leaves", "plant"]),
        (PbrMaterialCategory.Concrete, ["concrete", "cement"]),
        (PbrMaterialCategory.Asphalt, ["asphalt", "road", "pavement"]),
        (PbrMaterialCategory.Marble, ["marble"]),
        (PbrMaterialCategory.Ceramic, ["ceramic", "porcelain"]),
        (PbrMaterialCategory.Leather, ["leather"]),
        (PbrMaterialCategory.Fabric, ["fabric", "cloth", "textile", "cotton", "linen"]),
        (PbrMaterialCategory.Plastic, ["plastic", "polymer", "rubber"]),
        (PbrMaterialCategory.Glass, ["glass", "window", "transmission"]),
        (PbrMaterialCategory.Metal, ["metal", "steel", "iron", "aluminum", "aluminium", "copper", "brass"]),
        (PbrMaterialCategory.Wood, ["wood", "timber", "bark", "plank", "oak", "pine", "walnut", "cedar", "birch"]),
        (PbrMaterialCategory.Brick, ["brick", "tile", "roof_tile", "paver"]),
        (PbrMaterialCategory.Mud, ["mud", "clay", "dried_mud", "sediment", "sedimentos", "silt", "alluvial"]),
        (PbrMaterialCategory.Gravel, ["gravel", "pebble", "cobblestone", "cascalho"]),
        (PbrMaterialCategory.Sand, ["sand", "beach", "desert", "areia"]),
        (PbrMaterialCategory.Grass, ["grass", "lawn", "turf", "grama"]),
        (PbrMaterialCategory.Rock, ["rock", "stone", "mountain", "cliff", "rocha"]),
        (PbrMaterialCategory.Soil, ["soil", "ground", "dirt", "earth", "terrain", "terra", "compacted", "compactada"]),
        (PbrMaterialCategory.Architectural, ["architectural", "interior", "facade"])
    ];

    public static PbrMaterialCategory Classify(string? name, string? description = null, string? categoryKey = null)
    {
        string text = $" {Normalize(categoryKey)} {Normalize(name)} {Normalize(description)} ";
        foreach (var (category, terms) in Categories)
        {
            if (terms.Any(term => text.Contains($" {Normalize(term)} ", StringComparison.Ordinal)))
                return category;
        }

        return PbrMaterialCategory.Custom;
    }

    public static PbrMaterialProfile GetProfile(PbrMaterialCategory category) => category switch
    {
        // Geological / Natural outdoor surfaces (world-space multi-scale & multi-layer blending)
        PbrMaterialCategory.Soil => Make(category, roughness: 0.86f, normalStrength: 1.0f, heightStrength: 0.55f,
            tileable: true, triplanar: true, mapping: "AutoSlopeTriplanar", stochastic: 0.78f, macro: 0.42f, micro: 0.28f,
            physicalScaleMeters: 4.0f, mesoScaleMeters: 16.0f, macroScaleMeters: 128.0f, multiLayer: 0.58f, heightBlend: 0.65f, antiQuality: 2),
        PbrMaterialCategory.Sand => Make(category, roughness: 0.89f, normalStrength: 0.90f, heightStrength: 0.45f,
            tileable: true, triplanar: true, mapping: "AutoSlopeTriplanar", stochastic: 0.82f, macro: 0.36f, micro: 0.24f,
            physicalScaleMeters: 3.5f, mesoScaleMeters: 20.0f, macroScaleMeters: 140.0f, multiLayer: 0.48f, heightBlend: 0.60f, antiQuality: 2),
        PbrMaterialCategory.Gravel => Make(category, roughness: 0.84f, normalStrength: 1.05f, heightStrength: 0.65f,
            tileable: true, triplanar: true, mapping: "AutoSlopeTriplanar", stochastic: 0.74f, macro: 0.38f, micro: 0.26f,
            physicalScaleMeters: 3.0f, mesoScaleMeters: 14.0f, macroScaleMeters: 110.0f, multiLayer: 0.52f, heightBlend: 0.72f, antiQuality: 2),
        PbrMaterialCategory.Rock => Make(category, roughness: 0.76f, normalStrength: 1.10f, heightStrength: 0.70f,
            tileable: true, triplanar: true, mapping: "AutoSlopeTriplanar", stochastic: 0.70f, macro: 0.40f, micro: 0.25f,
            physicalScaleMeters: 6.0f, mesoScaleMeters: 24.0f, macroScaleMeters: 160.0f, multiLayer: 0.45f, heightBlend: 0.75f, antiQuality: 2),
        PbrMaterialCategory.Grass => Make(category, roughness: 0.91f, normalStrength: 0.85f, heightStrength: 0.40f,
            tileable: true, triplanar: true, mapping: "AutoSlopeTriplanar", stochastic: 0.72f, macro: 0.36f, micro: 0.30f,
            physicalScaleMeters: 4.5f, mesoScaleMeters: 18.0f, macroScaleMeters: 120.0f, multiLayer: 0.50f, heightBlend: 0.58f, antiQuality: 2),
        PbrMaterialCategory.Mud => Make(category, roughness: 0.58f, normalStrength: 0.95f, heightStrength: 0.50f,
            tileable: true, triplanar: true, mapping: "AutoSlopeTriplanar", stochastic: 0.70f, macro: 0.34f, micro: 0.22f,
            physicalScaleMeters: 3.5f, mesoScaleMeters: 14.0f, macroScaleMeters: 96.0f, multiLayer: 0.46f, heightBlend: 0.62f, antiQuality: 2),

        // Urban / Architectural surfaces
        PbrMaterialCategory.Asphalt => Make(category, roughness: 0.78f, normalStrength: 0.95f, heightStrength: 0.35f,
            tileable: true, directional: true, mapping: "UV", stochastic: 0.42f, macro: 0.24f, micro: 0.16f,
            physicalScaleMeters: 4.0f, mesoScaleMeters: 16.0f, macroScaleMeters: 64.0f, multiLayer: 0.18f, heightBlend: 0.45f, antiQuality: 1),
        PbrMaterialCategory.Concrete => Make(category, roughness: 0.74f, normalStrength: 0.90f, heightStrength: 0.35f,
            tileable: true, triplanar: false, mapping: "UV", stochastic: 0.58f, macro: 0.24f, micro: 0.18f,
            physicalScaleMeters: 3.0f, mesoScaleMeters: 12.0f, macroScaleMeters: 48.0f, multiLayer: 0.12f, heightBlend: 0.45f, antiQuality: 2),
        PbrMaterialCategory.Brick => Make(category, roughness: 0.79f, normalStrength: 1.05f, heightStrength: 0.55f,
            tileable: true, directional: true, mapping: "UV", stochastic: 0.35f, macro: 0.16f, micro: 0.10f,
            physicalScaleMeters: 2.0f, mesoScaleMeters: 8.0f, macroScaleMeters: 32.0f, multiLayer: 0.0f, heightBlend: 0.60f, antiQuality: 1),
        PbrMaterialCategory.Wood => Make(category, roughness: 0.58f, normalStrength: 0.92f, heightStrength: 0.38f,
            tileable: true, directional: true, mapping: "UV", stochastic: 0.35f, macro: 0.18f, micro: 0.10f,
            physicalScaleMeters: 2.0f, mesoScaleMeters: 6.0f, macroScaleMeters: 24.0f, multiLayer: 0.0f, heightBlend: 0.40f, antiQuality: 1),

        // Manufactured / Specular / Authored UV materials
        PbrMaterialCategory.Metal => Make(category, roughness: 0.34f, metallic: 1.0f, normalStrength: 0.85f, heightStrength: 0.22f,
            tileable: true, directional: true, mapping: "UV", antiTiling: false, stochastic: 0.0f, macro: 0.08f, micro: 0.06f,
            physicalScaleMeters: 2.0f, mesoScaleMeters: 6.0f, macroScaleMeters: 20.0f, multiLayer: 0.0f, heightBlend: 0.30f, antiQuality: 0),
        PbrMaterialCategory.Glass => Make(category, roughness: 0.07f, metallic: 0.0f, normalStrength: 0.45f, heightStrength: 0.05f,
            preserveOrientation: true, mapping: "UV", antiTiling: false,
            physicalScaleMeters: 2.0f, mesoScaleMeters: 4.0f, macroScaleMeters: 16.0f, multiLayer: 0.0f, heightBlend: 0.10f, antiQuality: 0),
        PbrMaterialCategory.Ceramic => Make(category, roughness: 0.26f, normalStrength: 0.75f, heightStrength: 0.25f,
            tileable: true, directional: true, mapping: "UV", stochastic: 0.30f, macro: 0.10f, micro: 0.08f,
            physicalScaleMeters: 1.5f, mesoScaleMeters: 5.0f, macroScaleMeters: 16.0f, multiLayer: 0.0f, heightBlend: 0.35f, antiQuality: 1),
        PbrMaterialCategory.Fabric => Make(category, roughness: 0.92f, normalStrength: 0.90f, heightStrength: 0.30f,
            tileable: true, directional: true, mapping: "UV", stochastic: 0.28f, macro: 0.10f, micro: 0.08f,
            physicalScaleMeters: 1.0f, mesoScaleMeters: 4.0f, macroScaleMeters: 12.0f, multiLayer: 0.0f, heightBlend: 0.30f, antiQuality: 1),
        PbrMaterialCategory.Plastic => Make(category, roughness: 0.40f, normalStrength: 0.70f, heightStrength: 0.18f,
            tileable: true, directional: true, mapping: "UV", stochastic: 0.18f, macro: 0.06f, micro: 0.05f,
            physicalScaleMeters: 1.5f, mesoScaleMeters: 4.0f, macroScaleMeters: 16.0f, multiLayer: 0.0f, heightBlend: 0.25f, antiQuality: 1),

        // Additional specialized profiles
        PbrMaterialCategory.Marble => Make(category, roughness: 0.28f, normalStrength: 0.80f, heightStrength: 0.20f,
            tileable: true, triplanar: true, mapping: "UV", stochastic: 0.45f, macro: 0.24f, micro: 0.12f,
            physicalScaleMeters: 2.5f, mesoScaleMeters: 10.0f, macroScaleMeters: 36.0f, multiLayer: 0.0f, heightBlend: 0.35f, antiQuality: 1),
        PbrMaterialCategory.Leather => Make(category, roughness: 0.62f, normalStrength: 0.90f, heightStrength: 0.28f,
            tileable: true, directional: true, mapping: "UV", stochastic: 0.25f, macro: 0.14f, micro: 0.10f,
            physicalScaleMeters: 1.2f, mesoScaleMeters: 4.0f, macroScaleMeters: 16.0f, multiLayer: 0.0f, heightBlend: 0.35f, antiQuality: 1),
        PbrMaterialCategory.Foliage => Make(category, roughness: 0.82f, preserveOrientation: true, mapping: "UV", antiTiling: false),
        PbrMaterialCategory.AutomotivePaint => Make(category, roughness: 0.22f, preserveOrientation: true, mapping: "UV", antiTiling: false),
        PbrMaterialCategory.Architectural => Make(category, roughness: 0.55f, tileable: true, directional: true, mapping: "UV", stochastic: 0.30f, macro: 0.16f, micro: 0.10f),
        PbrMaterialCategory.Object => Make(category, roughness: 0.50f, preserveOrientation: true, mapping: "UV", antiTiling: false),
        _ => Make(PbrMaterialCategory.Custom, roughness: 0.50f, preserveOrientation: true, mapping: "UV", antiTiling: false)
    };

    private static PbrMaterialProfile Make(
        PbrMaterialCategory category,
        float roughness,
        float metallic = 0f,
        float normalStrength = 1f,
        float heightStrength = 0.35f,
        bool tileable = false,
        bool directional = false,
        bool preserveOrientation = false,
        bool triplanar = false,
        string mapping = "AutoSlopeTriplanar",
        bool antiTiling = true,
        float stochastic = 0f,
        float macro = 0f,
        float micro = 0f,
        float physicalScaleMeters = 4.0f,
        float mesoScaleMeters = 16.0f,
        float macroScaleMeters = 64.0f,
        float multiLayer = 0.0f,
        float heightBlend = 0.5f,
        int antiQuality = 2) => new(
            category, roughness, metallic, 0.5f, normalStrength, heightStrength,
            tileable, directional || preserveOrientation, triplanar, mapping,
            antiTiling && tileable, stochastic, macro, micro,
            physicalScaleMeters, mesoScaleMeters, macroScaleMeters, multiLayer, heightBlend, antiQuality);

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : string.Join(' ', value.ToLowerInvariant()
                .Replace('-', ' ')
                .Replace('/', ' ')
                .Replace('_', ' ')
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>Idempotent migration of legacy material documents to the classified V3.2 schema.</summary>
public static class PbrMaterialDocumentMigration
{
    public const int CurrentSchemaVersion = 5;

    public static PbrMaterialAssetDocument Upgrade(PbrMaterialAssetDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.SchemaVersion >= CurrentSchemaVersion) return document;

        var category = PbrMaterialClassifier.Classify(document.Name, categoryKey: document.MaterialCategory);
        var profile = PbrMaterialClassifier.GetProfile(category);
        document.MaterialCategory = category.ToString();
        document.PbrWorkflow = string.IsNullOrWhiteSpace(document.PbrWorkflow) ? "MetallicRoughness" : document.PbrWorkflow;
        document.IsTileable = profile.Tileable;
        document.PreserveUvOrientation = profile.PreserveUvOrientation;
        document.Tuning ??= new PbrMaterialTuning
        {
            Roughness = profile.Roughness,
            Metallic = profile.Metallic,
            Specular = profile.Specular,
            NormalStrength = profile.NormalStrength,
            HeightStrength = profile.HeightStrength,
            PhysicalSizeMeters = profile.PhysicalScaleMeters,
            MediumScaleMeters = profile.MesoScaleMeters,
            MacroScaleMeters = profile.MacroScaleMeters,
            MappingMode = profile.MappingMode,
            TriplanarEnabled = profile.Triplanar,
            AntiTilingEnabled = profile.AntiTilingEnabled,
            AntiTilingPreset = profile.AntiTilingEnabled ? "Equilibrado" : "Desligado",
            AntiTilingQuality = profile.AntiTilingQuality,
            StochasticBlend = profile.StochasticBlend,
            RandomRotation = !profile.PreserveUvOrientation,
            RandomOffset = profile.Tileable && !profile.PreserveUvOrientation,
            MacroVariationEnabled = profile.MacroVariationStrength > 0f,
            MacroVariationStrength = profile.MacroVariationStrength,
            MacroMaterialStrength = profile.MacroVariationStrength,
            MicroVariationEnabled = profile.MicroVariationStrength > 0f,
            MicroVariationStrength = profile.MicroVariationStrength,
            MediumDetailStrength = profile.MicroVariationStrength,
            MultiLayerStrength = profile.MultiLayerDefaultStrength,
            HeightBlendStrength = profile.HeightBlendDefaultStrength,
            SlopeDistributionStrength = profile.IsGeological ? 0.52f : 0f,
            AltitudeDistributionStrength = profile.IsGeological ? 0.38f : 0f
        };
        if (document.SchemaVersion < 4)
        {
            document.Tuning.MultiLayerStrength = document.Tuning.MultiLayerStrength <= 0f ? profile.MultiLayerDefaultStrength : document.Tuning.MultiLayerStrength;
            document.Tuning.HeightBlendStrength = document.Tuning.HeightBlendStrength <= 0f ? profile.HeightBlendDefaultStrength : document.Tuning.HeightBlendStrength;
            if (!profile.IsGeological && document.PreserveUvOrientation)
            {
                document.Tuning.RandomRotation = false;
                document.Tuning.AntiTilingQuality = profile.AntiTilingQuality;
            }
        }
        document.SchemaVersion = CurrentSchemaVersion;
        return document;
    }
}
