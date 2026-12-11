using System.Numerics;

namespace Engine.Terrain;

public enum LandscapeEditorMode
{
    Select,
    Sculpt,
    Paint,
    Settings
}

public enum TerrainSculptTool
{
    Sculpt,
    Lower,
    Smooth,
    Flatten,
    Ramp,
    Noise,
    ThermalErosion,
    HydraulicErosion,
    Terrace,
    Restore,
    Select,
    Stamp
}

public enum TerrainBrushShape
{
    Circle,
    Square,
    Ellipse,
    AlphaBrush,
    PatternBrush
}

public enum TerrainBrushFalloffProfile
{
    Linear,
    Smooth,
    Spherical,
    Gaussian,
    BroadHill,
    Mountain,
    Plateau,
    Tip,
    Hard,
    CustomCurve
}

public enum TerrainFlattenMode
{
    Both,
    RaiseOnly,
    LowerOnly
}

public enum TerrainFlattenTarget
{
    FirstClick,
    ManualHeight,
    RegionAverage,
    Eyedropper
}

public enum TerrainNoiseKind
{
    Perlin,
    Simplex,
    Fbm,
    Ridged,
    Cellular,
    DomainWarp
}

public enum TerrainRestoreMode
{
    Original,
    Zero,
    CustomHeight
}

public enum TerrainSelectionMode
{
    Rectangle,
    Circle,
    Brush,
    Freehand
}

public enum TerrainStampType
{
    MountainPeak,
    Ridge,
    Crater,
    Mesa,
    Dune,
    Canyon
}

public enum TerrainProceduralPreset
{
    Mountains,
    Hills,
    Plains,
    Valleys,
    Island,
    Rocky,
    Custom
}

public sealed record TerrainBrushPreset(
    string Id,
    string Name,
    float RadiusMeters,
    float Strength,
    float Falloff,
    TerrainBrushFalloffProfile FalloffProfile,
    float RaiseSpeedMps,
    bool AutoSmoothEnabled,
    float AutoSmoothStrength,
    bool IsCustom = false);

public sealed class TerrainBrushHit
{
    public bool IsValid { get; set; }
    public Vector3 WorldPosition { get; set; }
    public Vector3 LocalPosition { get; set; }
    public float GridX { get; set; }
    public float GridZ { get; set; }
    public Vector3 Normal { get; set; } = Vector3.UnitY;
    public float SlopeDegrees { get; set; }
    public string TerrainId { get; set; } = string.Empty;
    public int ChunkX { get; set; }
    public int ChunkZ { get; set; }
    public float Distance { get; set; }
    public float MouseLocalX { get; set; }
    public float MouseLocalY { get; set; }
    public float NdcX { get; set; }
    public float NdcY { get; set; }
    public float ReprojectionErrorPx { get; set; }
}

public sealed class TerrainBrushSettings
{
    public string ActivePresetId { get; set; } = "colina_natural";
    public float RadiusMeters { get; set; } = 40f;
    public float Strength { get; set; } = 0.30f; // 0..1
    public float RaiseSpeedMps { get; set; } = 24f;
    public float Falloff { get; set; } = 0.85f; // 0..1
    public float Smoothness { get; set; } = 0.65f; // 0..1
    public float Spacing { get; set; } = 0.20f; // fraction of radius
    public float RotationDegrees { get; set; } = 0f;
    public float HorizontalScale { get; set; } = 1.0f;
    public float VerticalScale { get; set; } = 1.0f;
    public float PreviewOpacity { get; set; } = 0.85f;
    public float Pressure { get; set; } = 1.0f;

    public TerrainBrushShape Shape { get; set; } = TerrainBrushShape.Circle;
    public TerrainBrushFalloffProfile FalloffProfile { get; set; } = TerrainBrushFalloffProfile.Smooth;
    public float[] CustomCurvePoints { get; set; } = { 1.0f, 0.85f, 0.50f, 0.15f, 0.0f };
    public bool InvertMask { get; set; }
    public string ActiveAlphaMaskName { get; set; } = "Nenhum";
    public TerrainStampType StampType { get; set; } = TerrainStampType.MountainPeak;

    // Optional Auto-Smooth after Raise/Lower
    public bool AutoSmoothEnabled { get; set; } = true;
    public float AutoSmoothStrength { get; set; } = 0.22f;
    public float AutoSmoothRadiusScale { get; set; } = 1.15f;
    public int AutoSmoothIterations { get; set; } = 1;
    public float AutoSmoothDetailPreservation { get; set; } = 0.35f;
    public float AutoSmoothHeightPreservation { get; set; } = 0.85f;

    public bool ShowRaycastDebug { get; set; } = false;

    // Smooth
    public int SmoothIterations { get; set; } = 2;
    public int SmoothKernelSize { get; set; } = 5; // 3, 5, 7
    public float SmoothDetailPreservation { get; set; } = 0.25f;
    public float SmoothEdgePreservation { get; set; } = 0.20f;

    // Flatten
    public TerrainFlattenMode FlattenMode { get; set; } = TerrainFlattenMode.Both;
    public TerrainFlattenTarget FlattenTarget { get; set; } = TerrainFlattenTarget.FirstClick;
    public float FlattenHeightMeters { get; set; } = 0f;
    public float FlattenSoftness { get; set; } = 0.45f;

    // Ramp
    public float RampWidthMeters { get; set; } = 18f;
    public float RampSoftness { get; set; } = 0.45f;

    // Noise
    public TerrainNoiseKind NoiseKind { get; set; } = TerrainNoiseKind.Fbm;
    public int NoiseSeed { get; set; } = 1337;
    public float NoiseFrequency { get; set; } = 0.008f;
    public float NoiseAmplitude { get; set; } = 24f;
    public int NoiseOctaves { get; set; } = 4;
    public float NoiseLacunarity { get; set; } = 2.0f;
    public float NoiseGain { get; set; } = 0.5f;
    public float NoiseWarpStrength { get; set; } = 0.35f;
    public float NoiseDirectionAngle { get; set; } = 0f;

    // Erosion (Thermal & Hydraulic)
    public int ErosionIterations { get; set; } = 15000;
    public float ErosionRain { get; set; } = 1.0f;
    public float ErosionEvaporation { get; set; } = 0.025f;
    public float ErosionSedimentCapacity { get; set; } = 4.0f;
    public float ErosionDeposition { get; set; } = 0.32f;
    public float ErosionCriticalSlopeDeg { get; set; } = 32f;
    public float ErosionHardness { get; set; } = 0.30f;
    public float ErosionScale { get; set; } = 1.0f;

    // Terrace
    public float TerraceStepHeightMeters { get; set; } = 10f;
    public int TerraceLevels { get; set; } = 8;
    public float TerraceSoftness { get; set; } = 0.35f;
    public float TerraceSlope { get; set; } = 0.45f;

    // Restore
    public TerrainRestoreMode RestoreMode { get; set; } = TerrainRestoreMode.Original;
    public float RestoreCustomHeightMeters { get; set; } = 0f;

    // Selection
    public TerrainSelectionMode SelectionMode { get; set; } = TerrainSelectionMode.Brush;

    public TerrainBrushSettings Clone()
    {
        var copy = (TerrainBrushSettings)MemberwiseClone();
        copy.CustomCurvePoints = (float[])CustomCurvePoints.Clone();
        return copy;
    }
}

public struct TerrainDirtyRegion
{
    public int MinX;
    public int MinZ;
    public int MaxX;
    public int MaxZ;
    public bool IsDirty;

    public static TerrainDirtyRegion Empty => new() { MinX = int.MaxValue, MinZ = int.MaxValue, MaxX = int.MinValue, MaxZ = int.MinValue, IsDirty = false };

    public void Expand(int x, int z)
    {
        if (!IsDirty)
        {
            MinX = MaxX = x;
            MinZ = MaxZ = z;
            IsDirty = true;
            return;
        }
        if (x < MinX) MinX = x;
        if (x > MaxX) MaxX = x;
        if (z < MinZ) MinZ = z;
        if (z > MaxZ) MaxZ = z;
    }

    public void ExpandRect(int minX, int minZ, int maxX, int maxZ)
    {
        if (!IsDirty)
        {
            MinX = minX;
            MinZ = minZ;
            MaxX = maxX;
            MaxZ = maxZ;
            IsDirty = true;
            return;
        }
        MinX = Math.Min(MinX, minX);
        MinZ = Math.Min(MinZ, minZ);
        MaxX = Math.Max(MaxX, maxX);
        MaxZ = Math.Max(MaxZ, maxZ);
    }

    public void Clamp(int resolution)
    {
        if (!IsDirty) return;
        MinX = Math.Clamp(MinX, 0, resolution - 1);
        MaxX = Math.Clamp(MaxX, 0, resolution - 1);
        MinZ = Math.Clamp(MinZ, 0, resolution - 1);
        MaxZ = Math.Clamp(MaxZ, 0, resolution - 1);
    }
}

public interface ITerrainCollisionQuery
{
    float SampleHeight(float worldX, float worldZ);
    Vector3 SampleNormal(float worldX, float worldZ);
    float SampleSlopeDegrees(float worldX, float worldZ);
    bool Raycast(Vector3 origin, Vector3 dir, float maxDistance, out Vector3 hitPoint, out Vector3 hitNormal);
    float DistanceToSurface(Vector3 point);
}

public sealed record TerrainStats(
    int TotalChunks,
    int VisibleChunks,
    long RenderedTriangles,
    int ActiveLod0Chunks,
    int ActiveLod1Chunks,
    int ActiveLod2Chunks,
    int ActiveLod3Chunks,
    double LastUpdateMs,
    long RamBytes,
    long EstimatedVramBytes,
    int SelectedSamples,
    float SelectionAreaSqM,
    float SelectionMinY,
    float SelectionMaxY,
    float SelectionAvgY
);

public sealed record TerrainRampState(
    bool HasStart,
    bool HasEnd,
    Vector3 StartWorld,
    Vector3 EndWorld,
    float WidthMeters,
    float Softness
);
