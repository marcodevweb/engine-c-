namespace Engine.Editor.Bridge;

/// <summary>
/// Configurable rigid-body, suspension, tire, steering and powertrain parameters for the Porsche 911 Turbo S.
/// Defaults preserve the validated Porsche 911 Turbo S handling baseline while allowing Inspector/preset tuning.
/// </summary>
public sealed class VehiclePhysicsConfig
{
    public float Mass { get; set; } = 1730f;
    public float Wheelbase { get; set; } = 2.45f;
    public float TrackWidth { get; set; } = 1.585f;
    public float CenterOfGravityHeight { get; set; } = 0.46f;
    public float PitchInertia { get; set; } = 2460f;
    public float RollInertia { get; set; } = 860f;
    public float YawInertia { get; set; } = 2460f;
    public float SpringStiffness { get; set; } = 37000f;
    public float CompressionDamping { get; set; } = 7600f;
    public float ReboundDamping { get; set; } = 5600f;
    public float MaxCompression { get; set; } = 0.122f;
    public float MaxDroop { get; set; } = 0.135f;
    public float FrontGrip { get; set; } = 1.10f;
    public float RearGrip { get; set; } = 1.12f;
    public float FrontCorneringStiffness { get; set; } = 88000f;
    public float RearCorneringStiffness { get; set; } = 112000f;
    public float MaxSteerAngle { get; set; } = 0.56f;
    public float AckermannFactor { get; set; } = 0.18f;
    public float MaxPowerWatts { get; set; } = 410000f;
    public float AwdFrontBias { get; set; } = 0.40f;
    public float StabilityAssist { get; set; } = 3.0f;

    public static VehiclePhysicsConfig Porsche911Default() => new();

    /// <summary>
    /// Maps existing terrain paint layer categories to longitudinal/lateral tire grip multipliers.
    /// </summary>
    public static float SurfaceGripForCategory(string? categoryKey)
    {
        if (string.IsNullOrWhiteSpace(categoryKey))
            return 1.0f;

        string key = categoryKey.Trim().ToLowerInvariant();
        if (key.Contains("asphalt") || key.Contains("road") || key.Contains("pave"))
            return 1.05f;
        if (key.Contains("concrete") || key.Contains("rock") || key.Contains("stone") || key.Contains("granite"))
            return 0.95f;
        if (key.Contains("dirt") || key.Contains("gravel") || key.Contains("ground") || key.Contains("soil") || key.Contains("sediment"))
            return 0.78f;
        if (key.Contains("grass") || key.Contains("moss") || key.Contains("foliage"))
            return 0.70f;
        if (key.Contains("sand") || key.Contains("mud"))
            return 0.62f;

        return 1.0f;
    }
}
