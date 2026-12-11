namespace Engine.Assets;

public sealed class AssetStoreCatalog
{
    public int SchemaVersion { get; set; } = 1;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public List<AssetCatalogEntry> Assets { get; set; } = new();
}

public sealed class AssetCatalogEntry
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "PBRMaterial";
    public string Category { get; set; } = "Materiais PBR / Superfícies / Solo";
    public string CategoryKey { get; set; } = "soil";
    public string Description { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string Resolution { get; set; } = "4K";
    public int WidthPx { get; set; }
    public int HeightPx { get; set; }
    public long PackageSizeBytes { get; set; }
    public long InstalledSizeBytes { get; set; }
    public string License { get; set; } = "CC0 / Domínio Público (conforme metadados do pacote)";
    public string Source { get; set; } = "Pacote local importado (Ground079S_4K-JPG)";
    public DateTime ImportedUtc { get; set; } = DateTime.UtcNow;
    public bool CompatibleWithLandscape { get; set; } = true;
    public bool CompatibleWith3DObjects { get; set; } = true;
    public bool IsFavorite { get; set; }
    public bool IsInstalledInActiveProject { get; set; }
    public string? InstalledProjectPath { get; set; }
    public string PackageRelativePath { get; set; } = string.Empty;
    public string MetadataRelativePath { get; set; } = string.Empty;
    public string ThumbnailRelativePath { get; set; } = string.Empty;
    public string? ThumbnailDataUrl { get; set; }
    public List<AssetPreviewItem> Previews { get; set; } = new();
    public Dictionary<string, AssetMapInfo> Maps { get; set; } = new();
    public List<string> Formats { get; set; } = new();
    public List<string> Tags { get; set; } = new();
    public List<string> AvailableResolutions { get; set; } = new() { "1K", "2K", "4K" };
    public Dictionary<string, string> DefaultPhysicalValues { get; set; } = new();
}

public sealed class AssetPreviewItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string? DataUrl { get; set; }
}

public sealed class AssetMapInfo
{
    public string MapType { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public string ColorSpace { get; set; } = "Linear";
    public int WidthPx { get; set; }
    public int HeightPx { get; set; }
    public long SizeBytes { get; set; }
    public bool IsDerived { get; set; }
}

public sealed class PbrMaterialAssetDocument
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string Resolution { get; set; } = "4K";
    public bool IsDerivedResolution { get; set; }
    public string MaterialCategory { get; set; } = "Custom";
    public string PbrWorkflow { get; set; } = "MetallicRoughness";
    public bool IsTileable { get; set; }
    public bool PreserveUvOrientation { get; set; } = true;
    public string NormalConvention { get; set; } = "DirectX";
    public Dictionary<string, string> Textures { get; set; } = new();
    public PbrMaterialStatistics Statistics { get; set; } = new();
    public PbrMaterialDerivedMetadata Derived { get; set; } = new();
    public PbrMaterialTuning Tuning { get; set; } = new();
}

/// <summary>Measured, linear-space properties of the source maps used to guide material processing.</summary>
public sealed class PbrMaterialStatistics
{
    public float[] MeanBaseColorLinear { get; set; } = new float[3];
    public float[] BaseColorStdDevLinear { get; set; } = new float[3];
    public float[] BaseColorLuminanceHistogram { get; set; } = new float[16];
    public float RoughnessMean { get; set; } = 0.5f;
    public float RoughnessP05 { get; set; } = 0.5f;
    public float RoughnessP95 { get; set; } = 0.5f;
    public float HeightP05 { get; set; } = 0.5f;
    public float HeightP95 { get; set; } = 0.5f;
    public float NormalMeanVectorLength { get; set; } = 1f;
    public float NormalVariance { get; set; }
    public float EdgeDifference { get; set; }
    public float PhysicalSizeMeters { get; set; }
    public bool PhysicalSizeKnown { get; set; }
    public int BaseColorWidth { get; set; }
    public int BaseColorHeight { get; set; }
    public int NormalWidth { get; set; }
    public int NormalHeight { get; set; }
    public int ProcessingVersion { get; set; }
    public Dictionary<string, string> SourceHashes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Paths and provenance for generated helper maps; source maps are never rewritten.</summary>
public sealed class PbrMaterialDerivedMetadata
{
    public int ProcessingVersion { get; set; }
    public Dictionary<string, string> Maps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Sha256 { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string NormalConvention { get; set; } = "DirectX";
    public string Workflow { get; set; } = "MetallicRoughness";
    public bool Tileable { get; set; }
    public bool PreserveUvOrientation { get; set; } = true;
    public bool PhysicalScaleKnown { get; set; }
    public float PhysicalScaleMeters { get; set; }
    public string Category { get; set; } = "Custom";
    public string Origin { get; set; } = "AssetStore";
    public string Provenance { get; set; } = "procedural_geological_synthesis";
    public float MesoScaleMeters { get; set; } = 16.0f;
    public float MacroScaleMeters { get; set; } = 128.0f;
    public Dictionary<string, string> MapProvenance { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class PbrMaterialTuning
{
    public string TintHex { get; set; } = "#FFFFFF";
    public float BaseColorStrength { get; set; } = 1.0f;
    public float Roughness { get; set; } = 0.85f;
    public float Metallic { get; set; } = 0.0f;
    public float Specular { get; set; } = 0.5f;
    public float AoStrength { get; set; } = 1.0f;
    public float NormalStrength { get; set; } = 1.0f;
    public float HeightStrength { get; set; } = 0.5f;
    public float ParallaxStrength { get; set; } = 0.035f;
    public float DisplacementStrength { get; set; } = 0.0f;
    public float PhysicalSizeMeters { get; set; } = 4.0f;
    public float ScaleX { get; set; } = 1.0f;
    public float ScaleY { get; set; } = 1.0f;
    public float RotationDegrees { get; set; } = 0.0f;
    public float OffsetX { get; set; } = 0.0f;
    public float OffsetY { get; set; } = 0.0f;
    public string MappingMode { get; set; } = "AutoSlopeTriplanar";
    public bool TriplanarEnabled { get; set; } = true;
    public float TriplanarSharpness { get; set; } = 4.0f;
    public bool AntiTilingEnabled { get; set; } = true;
    public string AntiTilingPreset { get; set; } = "Equilibrado";
    public float AntiTilingIntensity { get; set; } = 0.85f;
    public float StochasticBlend { get; set; } = 0.45f;
    public bool RandomRotation { get; set; } = true;
    public bool RandomOffset { get; set; } = true;
    public bool MacroVariationEnabled { get; set; } = true;
    public float MacroVariationStrength { get; set; } = 0.24f;
    public float MacroScaleMeters { get; set; } = 48.0f;
    public float MacroContrast { get; set; } = 1.15f;
    public int MacroSeed { get; set; } = 1337;
    public bool MicroVariationEnabled { get; set; } = true;
    public float MicroVariationStrength { get; set; } = 0.18f;
    public float TransitionDistanceMeters { get; set; } = 120.0f;
    public int PomSamples { get; set; } = 16;
    public float PomMaxDistanceMeters { get; set; } = 32.0f;
    public float MipBias { get; set; } = 0.0f;
    public int AnisotropicLevel { get; set; } = 8;
    public float Saturation { get; set; } = 1.0f;
    public float Contrast { get; set; } = 1.05f;
    public float MicroScaleMeters { get; set; } = 0.40f;
    public float MediumScaleMeters { get; set; } = 14.0f;
    public float MicroMaxDistanceMeters { get; set; } = 10.0f;
    public float NearFadeEndMeters { get; set; } = 45.0f;
    public float MediumFadeEndMeters { get; set; } = 220.0f;
    public float DetailNormalStrength { get; set; } = 0.55f;
    public float ContrastPreservation { get; set; } = 0.78f;
    public float DomainWarpStrength { get; set; } = 0.35f;
    public float SlopeVariationStrength { get; set; } = 0.25f;
    public bool PomSelfShadow { get; set; } = true;
    public bool DisplacementEnabled { get; set; } = false;
    public string QualityPreset { get; set; } = "GTX 1650 Otimizado";

    // Phase 2: Specular Diagnostics, Hierarchical Macro Material, Material Synthesis & LOD 2.0
    public float MacroMaterialStrength { get; set; } = 0.72f;
    public float MacroColorContrast { get; set; } = 1.24f;
    public float MacroNormalStrength { get; set; } = 0.58f;
    public float SedimentVariation { get; set; } = 0.52f;
    public float ErosionVariation { get; set; } = 0.48f;
    public float MediumDetailStrength { get; set; } = 0.72f;
    public float DistanceContrastPreservation { get; set; } = 0.78f;
    public float RoughnessMin { get; set; } = 0.68f;
    public float RoughnessMax { get; set; } = 0.95f;
    public float SpecularStrength { get; set; } = 0.30f;
    public float NormalVarianceStrength { get; set; } = 0.75f;
    public float MaterialLodBias { get; set; } = 0.0f;
    public float MesoNormalMaxDistanceMeters { get; set; } = 160.0f;
    public float MesoAlbedoAmplitude { get; set; } = 0.16f;
    public float RegionalAlbedoAmplitude { get; set; } = 0.14f;
    public float HeightBlendStrength { get; set; } = 0.65f;
    public float MultiLayerStrength { get; set; } = 0.58f;
    public float SlopeDistributionStrength { get; set; } = 0.52f;
    public float AltitudeDistributionStrength { get; set; } = 0.38f;
    public int AntiTilingQuality { get; set; } = 2;
    public int PomQuality { get; set; } = 2;
}

public sealed class AssetInstallProgress
{
    public string AssetId { get; set; } = string.Empty;
    public string Stage { get; set; } = string.Empty;
    public float Progress01 { get; set; }
    public bool Completed { get; set; }
    public bool Cancelled { get; set; }
    public string? Error { get; set; }
    public string? InstalledDirectory { get; set; }
}
