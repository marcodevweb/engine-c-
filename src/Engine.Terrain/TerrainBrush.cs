namespace Engine.Terrain;

public sealed class TerrainAlphaMask
{
    public string Name { get; }
    public int Width { get; }
    public int Height { get; }
    public float[] Pixels { get; }

    public TerrainAlphaMask(string name, int width, int height, float[] pixels)
    {
        Name = name;
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public float SampleBilinear(float u, float v)
    {
        if (u < 0f || u > 1f || v < 0f || v > 1f) return 0f;
        float sx = u * (Width - 1);
        float sy = v * (Height - 1);
        int x0 = Math.Clamp((int)MathF.Floor(sx), 0, Width - 1);
        int y0 = Math.Clamp((int)MathF.Floor(sy), 0, Height - 1);
        int x1 = Math.Min(x0 + 1, Width - 1);
        int y1 = Math.Min(y0 + 1, Height - 1);
        float fx = sx - x0;
        float fy = sy - y0;

        float a = Pixels[y0 * Width + x0];
        float b = Pixels[y0 * Width + x1];
        float c = Pixels[y1 * Width + x0];
        float d = Pixels[y1 * Width + x1];
        float ab = a + (b - a) * fx;
        float cd = c + (d - c) * fx;
        return ab + (cd - ab) * fy;
    }

    public static TerrainAlphaMask LoadFromPng(string filePath)
    {
        var (w, h, norm) = Png16Codec.ReadGrayNormalizedPng(filePath);
        return new TerrainAlphaMask(Path.GetFileName(filePath), w, h, norm);
    }
}

/// <summary>
/// Evaluates brush shape, falloff profile, alpha masks, pattern tiling, and relief stamps.
/// </summary>
public sealed class TerrainBrush
{
    public TerrainAlphaMask? AlphaMask { get; set; }

    public float EvaluateWeight(float offsetX, float offsetZ, TerrainBrushSettings settings)
    {
        float radius = Math.Max(settings.RadiusMeters, 0.25f);
        float radRot = -settings.RotationDegrees * (MathF.PI / 180f);
        float c = MathF.Cos(radRot);
        float s = MathF.Sin(radRot);

        float rx = (offsetX * c - offsetZ * s) / Math.Max(settings.HorizontalScale, 0.1f);
        float rz = (offsetX * s + offsetZ * c) / Math.Max(settings.VerticalScale, 0.1f);

        float nx = rx / radius;
        float nz = rz / radius;

        float distNorm;
        float shapeMask = 1f;
        switch (settings.Shape)
        {
            case TerrainBrushShape.Square:
                distNorm = MathF.Max(MathF.Abs(nx), MathF.Abs(nz));
                break;

            case TerrainBrushShape.Ellipse:
                float ex = nx * 0.78f;
                float ez = nz * 1.28f;
                distNorm = MathF.Sqrt(ex * ex + ez * ez);
                break;

            case TerrainBrushShape.AlphaBrush:
                distNorm = MathF.Sqrt(nx * nx + nz * nz);
                if (AlphaMask is not null)
                {
                    float u = nx * 0.5f + 0.5f;
                    float v = nz * 0.5f + 0.5f;
                    shapeMask = AlphaMask.SampleBilinear(u, v);
                    if (settings.InvertMask) shapeMask = 1f - shapeMask;
                }
                else
                {
                    // Procedural radial alpha preview if no PNG imported yet
                    float angle = MathF.Atan2(nz, nx);
                    float lobe = 0.8f + 0.2f * MathF.Sin(angle * 5f);
                    shapeMask = distNorm < 1f ? Math.Clamp(lobe, 0f, 1f) : 0f;
                    if (settings.InvertMask) shapeMask = 1f - shapeMask;
                }
                break;

            case TerrainBrushShape.PatternBrush:
                distNorm = MathF.Sqrt(nx * nx + nz * nz);
                float p = (MathF.Sin(nx * MathF.PI * 4f) * MathF.Cos(nz * MathF.PI * 4f)) * 0.5f + 0.5f;
                shapeMask = settings.InvertMask ? 1f - p : p;
                break;

            default: // Circle
                distNorm = MathF.Sqrt(nx * nx + nz * nz);
                break;
        }

        if (distNorm >= 1f) return 0f;

        float falloffWeight = EvaluateFalloffProfile(distNorm, settings);
        return Math.Clamp(falloffWeight * shapeMask * settings.Pressure, 0f, 1f);
    }

    public static float EvaluateFalloffProfile(float distNorm, TerrainBrushSettings settings)
    {
        distNorm = Math.Clamp(distNorm, 0f, 1f);
        if (distNorm >= 1f) return 0f;

        float falloffSpan = Math.Clamp(settings.Falloff, 0.01f, 1f);
        float innerRadius = Math.Clamp(1f - falloffSpan, 0f, 0.99f);
        if (distNorm <= innerRadius) return 1f;

        float t = Math.Clamp((distNorm - innerRadius) / Math.Max(1f - innerRadius, 1e-4f), 0f, 1f);
        float u = 1f - t; // 1 at inner core -> 0 at outer edge

        static float QuinticWeight(float x)
        {
            float s = x * x * x * (x * (x * 6f - 15f) + 10f);
            return 1f - s;
        }

        float prof = settings.FalloffProfile switch
        {
            TerrainBrushFalloffProfile.Linear => u,
            TerrainBrushFalloffProfile.Smooth => QuinticWeight(t),
            TerrainBrushFalloffProfile.Spherical => MathF.Sqrt(Math.Max(1f - t * t, 0f)),
            TerrainBrushFalloffProfile.Gaussian =>
                Math.Clamp((MathF.Exp(-t * t * 4.2f) - 0.01499558f) / 0.9850044f, 0f, 1f),
            TerrainBrushFalloffProfile.BroadHill =>
                MathF.Pow(MathF.Cos(t * MathF.PI * 0.5f), 1.35f),
            TerrainBrushFalloffProfile.Mountain =>
                MathF.Pow(Math.Max(1f - t * t, 0f), 1.85f) * (0.65f + 0.35f * u),
            TerrainBrushFalloffProfile.Plateau =>
                t < 0.35f ? 1f : QuinticWeight((t - 0.35f) / 0.65f),
            TerrainBrushFalloffProfile.Tip => u * u * u,
            TerrainBrushFalloffProfile.Hard => t < 0.90f ? 1f : Math.Clamp((1f - t) / 0.10f, 0f, 1f),
            TerrainBrushFalloffProfile.CustomCurve => EvalCustomCurve(t, settings.CustomCurvePoints),
            _ => QuinticWeight(t)
        };

        return Math.Clamp(prof, 0f, 1f);
    }

    public static float EvaluateStampProfile(float offsetX, float offsetZ, TerrainBrushSettings settings)
    {
        float radius = Math.Max(settings.RadiusMeters, 0.25f);
        float radRot = -settings.RotationDegrees * (MathF.PI / 180f);
        float c = MathF.Cos(radRot);
        float s = MathF.Sin(radRot);
        float nx = (offsetX * c - offsetZ * s) / (radius * Math.Max(settings.HorizontalScale, 0.1f));
        float nz = (offsetX * s + offsetZ * c) / (radius * Math.Max(settings.VerticalScale, 0.1f));
        float r = MathF.Sqrt(nx * nx + nz * nz);
        if (r >= 1f) return 0f;

        float env = MathF.Pow(1f - r * r, 1.5f);
        float ridgeNoise = TerrainNoise.FbmValue(nx * 2.8f + 3.1f, nz * 2.8f - 1.7f, settings.NoiseSeed, 3, 2f, 0.5f) * 0.22f;

        return settings.StampType switch
        {
            TerrainStampType.MountainPeak => env * Math.Clamp(1f - MathF.Pow(r, 0.85f) * 0.65f + ridgeNoise, 0f, 1.3f),
            TerrainStampType.Ridge => env * Math.Clamp(MathF.Exp(-nz * nz * 9f) * (1f - MathF.Abs(nx) * 0.65f) + ridgeNoise * 0.6f, 0f, 1.2f),
            TerrainStampType.Crater => env * ((r < 0.55f ? -0.8f * (1f - r / 0.55f) : 0.65f * MathF.Exp(-MathF.Pow((r - 0.62f) * 5.5f, 2f))) + ridgeNoise * 0.3f),
            TerrainStampType.Mesa => env * Math.Clamp(1f - MathF.Pow(Math.Clamp((r - 0.45f) / 0.55f, 0f, 1f), 2.5f) + ridgeNoise * 0.2f, 0f, 1.1f),
            TerrainStampType.Dune => env * Math.Clamp((0.55f + 0.45f * MathF.Sin(nx * 4.2f + nz * 1.3f)) * (1f - r * 0.5f), 0f, 1.1f),
            TerrainStampType.Canyon => -env * MathF.Exp(-nz * nz * 11f) * (1f - MathF.Abs(nx) * 0.4f),
            _ => env
        };
    }

    private static float EvalCustomCurve(float t, float[] pts)
    {
        if (pts.Length < 2) return 1f - t;
        float pos = Math.Clamp(t, 0f, 1f) * (pts.Length - 1);
        int i0 = Math.Clamp((int)MathF.Floor(pos), 0, pts.Length - 2);
        float f = pos - i0;
        return Math.Clamp(pts[i0] + (pts[i0 + 1] - pts[i0]) * f, 0f, 1f);
    }
}
