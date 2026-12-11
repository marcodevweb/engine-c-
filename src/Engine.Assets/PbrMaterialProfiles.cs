namespace Engine.Assets;

/// <summary>Material families used to choose safe physical and texture-mapping defaults.</summary>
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
    float MicroVariationStrength)
{
    public string AssetFolder => Category == PbrMaterialCategory.Soil ? "Ground" : Category.ToString();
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
        (PbrMaterialCategory.Mud, ["mud", "clay", "dried_mud"]),
        (PbrMaterialCategory.Gravel, ["gravel", "pebble", "cobblestone"]),
        (PbrMaterialCategory.Sand, ["sand", "beach", "desert"]),
        (PbrMaterialCategory.Grass, ["grass", "lawn", "turf"]),
        (PbrMaterialCategory.Rock, ["rock", "stone", "mountain", "cliff"]),
        (PbrMaterialCategory.Soil, ["soil", "ground", "dirt", "earth", "terrain", "terra"]),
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
        PbrMaterialCategory.Soil => Make(category, 0.85f, tileable: true, triplanar: true, stochastic: 0.75f, macro: 0.40f, micro: 0.25f),
        PbrMaterialCategory.Grass => Make(category, 0.90f, tileable: true, triplanar: true, stochastic: 0.70f, macro: 0.35f, micro: 0.30f),
        PbrMaterialCategory.Sand => Make(category, 0.88f, tileable: true, triplanar: true, stochastic: 0.80f, macro: 0.32f, micro: 0.25f),
        PbrMaterialCategory.Gravel => Make(category, 0.82f, tileable: true, triplanar: true, stochastic: 0.72f, macro: 0.36f, micro: 0.24f),
        PbrMaterialCategory.Rock => Make(category, 0.76f, tileable: true, triplanar: true, stochastic: 0.72f, macro: 0.34f, micro: 0.22f),
        PbrMaterialCategory.Mud => Make(category, 0.62f, tileable: true, triplanar: true, stochastic: 0.70f, macro: 0.32f, micro: 0.22f),
        PbrMaterialCategory.Asphalt => Make(category, 0.78f, tileable: true, directional: true, mapping: "UV", stochastic: 0.45f, macro: 0.24f, micro: 0.18f),
        PbrMaterialCategory.Concrete => Make(category, 0.72f, tileable: true, stochastic: 0.60f, macro: 0.24f, micro: 0.18f),
        PbrMaterialCategory.Brick => Make(category, 0.78f, tileable: true, directional: true, mapping: "UV", stochastic: 0.40f, macro: 0.18f, micro: 0.14f),
        PbrMaterialCategory.Wood => Make(category, 0.58f, tileable: true, directional: true, mapping: "UV", stochastic: 0.35f, macro: 0.20f, micro: 0.12f),
        PbrMaterialCategory.Metal => Make(category, 0.36f, metallic: 1f, stochastic: 0.20f, macro: 0.08f, micro: 0.08f),
        PbrMaterialCategory.Glass => Make(category, 0.08f, preserveOrientation: true, mapping: "UV", antiTiling: false),
        PbrMaterialCategory.Plastic => Make(category, 0.42f, stochastic: 0.18f, macro: 0.08f, micro: 0.08f),
        PbrMaterialCategory.Ceramic => Make(category, 0.28f, tileable: true, directional: true, mapping: "UV", stochastic: 0.32f, macro: 0.12f, micro: 0.10f),
        PbrMaterialCategory.Marble => Make(category, 0.30f, tileable: true, triplanar: true, stochastic: 0.50f, macro: 0.25f, micro: 0.12f),
        PbrMaterialCategory.Fabric => Make(category, 0.92f, tileable: true, directional: true, mapping: "UV", stochastic: 0.30f, macro: 0.12f, micro: 0.10f),
        PbrMaterialCategory.Leather => Make(category, 0.62f, tileable: true, stochastic: 0.35f, macro: 0.16f, micro: 0.12f),
        PbrMaterialCategory.Foliage => Make(category, 0.82f, preserveOrientation: true, mapping: "UV", antiTiling: false),
        PbrMaterialCategory.AutomotivePaint => Make(category, 0.24f, preserveOrientation: true, mapping: "UV", antiTiling: false),
        PbrMaterialCategory.Architectural => Make(category, 0.55f, tileable: true, stochastic: 0.40f, macro: 0.18f, micro: 0.12f),
        PbrMaterialCategory.Object => Make(category, 0.50f, preserveOrientation: true, mapping: "UV", antiTiling: false),
        _ => Make(PbrMaterialCategory.Custom, 0.50f, preserveOrientation: true, mapping: "UV", antiTiling: false)
    };

    private static PbrMaterialProfile Make(
        PbrMaterialCategory category,
        float roughness,
        float metallic = 0f,
        bool tileable = false,
        bool directional = false,
        bool preserveOrientation = false,
        bool triplanar = false,
        string mapping = "AutoSlopeTriplanar",
        bool antiTiling = true,
        float stochastic = 0f,
        float macro = 0f,
        float micro = 0f) => new(
            category, roughness, metallic, 0.5f, 1f, 0.35f,
            tileable, directional || preserveOrientation, triplanar, mapping,
            antiTiling && tileable, stochastic, macro, micro);

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : string.Join(' ', value.ToLowerInvariant()
                .Replace('-', ' ')
                .Replace('/', ' ')
                .Replace('_', ' ')
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>Idempotent migration of legacy material documents to the classified schema.</summary>
public static class PbrMaterialDocumentMigration
{
    public const int CurrentSchemaVersion = 3;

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
            MappingMode = profile.MappingMode,
            TriplanarEnabled = profile.Triplanar,
            AntiTilingEnabled = profile.AntiTilingEnabled,
            AntiTilingPreset = profile.AntiTilingEnabled ? "Equilibrado" : "Desligado",
            StochasticBlend = profile.StochasticBlend,
            RandomRotation = !profile.PreserveUvOrientation,
            MacroVariationEnabled = profile.MacroVariationStrength > 0f,
            MacroVariationStrength = profile.MacroVariationStrength,
            MacroMaterialStrength = profile.MacroVariationStrength,
            MicroVariationEnabled = profile.MicroVariationStrength > 0f,
            MicroVariationStrength = profile.MicroVariationStrength,
            MediumDetailStrength = profile.MicroVariationStrength
        };
        document.SchemaVersion = CurrentSchemaVersion;
        return document;
    }
}
