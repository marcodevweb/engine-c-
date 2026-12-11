namespace Engine.Terrain;

/// <summary>
/// Global composition and optimization settings shared across a terrain's material layer stack.
/// </summary>
public sealed class TerrainMaterialBlendSettings
{
    public bool MultiLayerAutoEnabled { get; set; } = true;
    public float HeightBlendWidth { get; set; } = 0.18f;
    public float HeightInfluence { get; set; } = 0.68f;
    public float ManualPaintPriority { get; set; } = 0.85f;
    public float DistanceCullingThresholdMeters { get; set; } = 420.0f;
    public float MinLayerContribution { get; set; } = 0.005f;
    public float MesoScaleMeters { get; set; } = 16.0f;
    public float MacroScaleMeters { get; set; } = 96.0f;

    public TerrainMaterialBlendSettings Clone() => new()
    {
        MultiLayerAutoEnabled = MultiLayerAutoEnabled,
        HeightBlendWidth = Math.Clamp(HeightBlendWidth, 0.02f, 0.60f),
        HeightInfluence = Math.Clamp(HeightInfluence, 0.0f, 1.5f),
        ManualPaintPriority = Math.Clamp(ManualPaintPriority, 0.0f, 1.0f),
        DistanceCullingThresholdMeters = Math.Clamp(DistanceCullingThresholdMeters, 40.0f, 2000.0f),
        MinLayerContribution = Math.Clamp(MinLayerContribution, 0.0005f, 0.1f),
        MesoScaleMeters = Math.Clamp(MesoScaleMeters, 4.0f, 128.0f),
        MacroScaleMeters = Math.Clamp(MacroScaleMeters, 24.0f, 512.0f)
    };
}
