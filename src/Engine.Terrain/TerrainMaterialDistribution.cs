using System.Numerics;

namespace Engine.Terrain;

/// <summary>
/// World-space deterministic surface distribution and multi-layer height-blending helpers
/// aligned mathematically with Shaders/TerrainMaterialDistribution.hlsli and PbrMaterialSampling.hlsli.
/// Uses Y-up world coordinates consistent with Engine.Terrain.
/// </summary>
public static class TerrainMaterialDistribution
{
    public static float Saturate(float v) => Math.Clamp(v, 0f, 1f);

    public static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Saturate((x - edge0) / MathF.Max(edge1 - edge0, 1e-5f));
        return t * t * (3f - 2f * t);
    }

    public static float ComputeSlope01(Vector3 geometricNormal)
    {
        float lenSq = geometricNormal.LengthSquared();
        if (lenSq <= 1e-8f) return 0f;
        Vector3 n = geometricNormal / MathF.Sqrt(lenSq);
        return 1f - Saturate(n.Y);
    }

    public static float ComputeSlopeDegrees(Vector3 geometricNormal)
    {
        float cosTheta = Saturate(1f - ComputeSlope01(geometricNormal));
        return MathF.Acos(cosTheta) * (180f / MathF.PI);
    }

    public static float ComputeNormalizedAltitude(float worldY, float minHeightY, float maxHeightY)
        => Saturate((worldY - minHeightY) / MathF.Max(maxHeightY - minHeightY, 1f));

    /// <summary>
    /// Computes finite-difference heightfield curvature at grid coordinate (gx, gz):
    /// positive = convex ridge, negative = concave valley/depression, 0 = flat plane.
    /// Normalized to [-1, +1] for GPU packing.
    /// </summary>
    public static float ComputeHeightfieldCurvature(TerrainHeightmap heightmap, int gx, int gz)
    {
        int res = heightmap.Resolution;
        int xm = Math.Clamp(gx - 1, 0, res - 1);
        int xp = Math.Clamp(gx + 1, 0, res - 1);
        int zm = Math.Clamp(gz - 1, 0, res - 1);
        int zp = Math.Clamp(gz + 1, 0, res - 1);

        float hc = heightmap.Heights[gz * res + gx];
        float avg = 0.25f * (
            heightmap.Heights[gz * res + xm] +
            heightmap.Heights[gz * res + xp] +
            heightmap.Heights[zm * res + gx] +
            heightmap.Heights[zp * res + gx]);

        float cellSpan = MathF.Max(0.5f * (heightmap.StepX + heightmap.StepZ), 0.25f);
        // Second-order normalized Laplacian relative to cell size
        float laplacian = (hc - avg) / cellSpan;
        return Math.Clamp(laplacian * 2.5f, -1f, 1f);
    }

    /// <summary>
    /// Builds an RGBA8 world-space curvature/basin/ridge/flow lookup texture directly from the heightmap
    /// so shader masks remain immune to screen-space derivatives, chunk borders, and LOD transitions.
    /// </summary>
    public static byte[] BuildGpuCurvatureTexture(TerrainHeightmap heightmap, int texSize = 256)
    {
        var rgba = new byte[texSize * texSize * 4];
        int res = heightmap.Resolution;

        for (int z = 0; z < texSize; z++)
        {
            float fz = (float)z / Math.Max(texSize - 1, 1) * (res - 1);
            int gz = Math.Clamp((int)MathF.Round(fz), 0, res - 1);

            for (int x = 0; x < texSize; x++)
            {
                float fx = (float)x / Math.Max(texSize - 1, 1) * (res - 1);
                int gx = Math.Clamp((int)MathF.Round(fx), 0, res - 1);

                float curv = ComputeHeightfieldCurvature(heightmap, gx, gz); // [-1, 1]
                float concavity = Saturate(-curv * 1.35f);
                float ridge = Saturate(curv * 1.35f);

                var n = heightmap.ComputeGridNormal(gx, gz);
                float slope = ComputeSlope01(n);
                float hVal = heightmap.Heights[gz * res + gx];
                float flow = Saturate(concavity * 0.65f + (1f - slope) * 0.35f * (1f - ComputeNormalizedAltitude(hVal, heightmap.MinHeightMeters, heightmap.MaxHeightMeters)));

                int idx = (z * texSize + x) * 4;
                rgba[idx + 0] = (byte)Math.Clamp((int)MathF.Round((curv * 0.5f + 0.5f) * 255f), 0, 255);
                rgba[idx + 1] = (byte)Math.Clamp((int)MathF.Round(concavity * 255f), 0, 255);
                rgba[idx + 2] = (byte)Math.Clamp((int)MathF.Round(ridge * 255f), 0, 255);
                rgba[idx + 3] = (byte)Math.Clamp((int)MathF.Round(flow * 255f), 0, 255);
            }
        }
        return rgba;
    }

    public static float Hash2D(float x, float z, int seed)
    {
        float p = x * 127.1f + z * 311.7f + seed * 19.31f;
        float s = MathF.Sin(p) * 43758.5453123f;
        return s - MathF.Floor(s);
    }

    public static float ValueNoise2D(float x, float z, int seed)
    {
        float ix = MathF.Floor(x);
        float iz = MathF.Floor(z);
        float fx = x - ix;
        float fz = z - iz;
        float ux = fx * fx * (3f - 2f * fx);
        float uz = fz * fz * (3f - 2f * fz);

        float a = Hash2D(ix, iz, seed);
        float b = Hash2D(ix + 1f, iz, seed);
        float c = Hash2D(ix, iz + 1f, seed);
        float d = Hash2D(ix + 1f, iz + 1f, seed);

        return (a * (1f - ux) + b * ux) * (1f - uz) + (c * (1f - ux) + d * ux) * uz;
    }

    /// <summary>
    /// Deterministic world-space suitability score in [0, 1] for an automatic terrain material layer.
    /// </summary>
    public static float EvaluateLayerAutoMask(
        TerrainMaterialLayer layer,
        Vector3 worldPos,
        float slopeDeg,
        float curvatureSigned)
    {
        if (!layer.AutoDistribution || !layer.Visible)
            return 0f;

        float slopeFade = 8.0f;
        float slopeIn = SmoothStep(layer.SlopeMinDegrees - slopeFade, layer.SlopeMinDegrees + slopeFade, slopeDeg);
        float slopeOut = 1f - SmoothStep(layer.SlopeMaxDegrees - slopeFade, layer.SlopeMaxDegrees + slopeFade, slopeDeg);
        float slopeMask = layer.SlopeMaxDegrees >= 89.5f ? slopeIn : slopeIn * slopeOut;

        float altSpan = MathF.Max((layer.AltitudeMaxMeters - layer.AltitudeMinMeters) * 0.15f, 8.0f);
        float altIn = SmoothStep(layer.AltitudeMinMeters - altSpan, layer.AltitudeMinMeters + altSpan, worldPos.Y);
        float altOut = 1f - SmoothStep(layer.AltitudeMaxMeters - altSpan, layer.AltitudeMaxMeters + altSpan, worldPos.Y);
        float altMask = altIn * altOut;

        float curvMask = 1.0f;
        if (MathF.Abs(layer.CurvatureInfluence) > 0.01f)
        {
            float target = layer.CurvatureInfluence > 0f
                ? Saturate(curvatureSigned * 1.8f + 0.35f)
                : Saturate(-curvatureSigned * 1.8f + 0.35f);
            curvMask = 1f + (target - 1f) * Saturate(MathF.Abs(layer.CurvatureInfluence));
        }

        // Deterministic domain-warped world-space regional variation (identical across chunks & camera angles)
        float wx = worldPos.X * 0.012f;
        float wz = worldPos.Z * 0.012f;
        float warpX = (ValueNoise2D(wx * 0.6f + 3.1f, wz * 0.6f + 7.4f, layer.DistributionSeed) - 0.5f) * 2.2f;
        float warpZ = (ValueNoise2D(wx * 0.6f + 9.2f, wz * 0.6f + 2.8f, layer.DistributionSeed + 5) - 0.5f) * 2.2f;
        float regional = ValueNoise2D(wx + warpX, wz + warpZ, layer.DistributionSeed + 11);
        float regFactor = 1f + (regional - 0.5f) * 1.4f * Saturate(layer.RegionalVariationStrength);

        return Saturate(slopeMask * altMask * curvMask * regFactor * layer.Intensity);
    }

    /// <summary>
    /// Recalculates only procedural layers. Manually painted samples are kept as a priority override;
    /// untouched portions of the base layer remain the fallback. Coordinates and noise are world-space,
    /// so neighboring terrain chunks evaluate the same values at shared edges.
    /// </summary>
    public static void RecalculateAutoLandscape(
        TerrainHeightmap heightmap,
        TerrainPaintMask mask,
        TerrainAutoLandscapeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(heightmap);
        ArgumentNullException.ThrowIfNull(mask);
        ArgumentNullException.ThrowIfNull(settings);
        if (mask.Resolution != heightmap.Resolution)
            throw new ArgumentException("A resolução da máscara precisa corresponder à resolução do heightmap.", nameof(mask));

        mask.AutoLandscape = settings.Clone();
        if (mask.LayerCount <= 1) return;

        ApplyPresetDistribution(mask, settings.Preset);

        int res = heightmap.Resolution;
        var slope = new float[res * res];
        var curvature = new float[res * res];
        var manual = new float[mask.LayerCount][];
        var auto = new float[mask.LayerCount][];
        for (int layer = 0; layer < mask.LayerCount; layer++)
        {
            manual[layer] = (float[])mask.Weights[layer].Clone();
            auto[layer] = new float[res * res];
        }

        for (int z = 0; z < res; z++)
        for (int x = 0; x < res; x++)
        {
            int idx = z * res + x;
            slope[idx] = ComputeSlopeDegrees(heightmap.ComputeGridNormal(x, z));
            curvature[idx] = ComputeHeightfieldCurvature(heightmap, x, z);
        }

        for (int z = 0; z < res; z++)
        for (int x = 0; x < res; x++)
        {
            int idx = z * res + x;
            heightmap.GridToWorld(x, z, out float wx, out float wz);
            float y = heightmap.WorldOffset.Y + heightmap.Heights[idx];
            var world = new Vector3(wx, y, wz);

            float manualPaintSum = 0f;
            for (int layer = 1; layer < mask.LayerCount; layer++)
                manualPaintSum += manual[layer][idx];
            float autoRoom = 1f - Saturate(manualPaintSum);

            for (int layer = 1; layer < mask.LayerCount; layer++)
            {
                var descriptor = mask.Layers[layer];
                if (!settings.Enabled || !descriptor.AutoDistribution || !descriptor.Visible) continue;

                float maskValue = EvaluateLayerAutoMask(descriptor, world, slope[idx], curvature[idx]);
                if (settings.NoiseStrength > 0f)
                {
                    float n = ValueNoise2D(wx * settings.NoiseScale, wz * settings.NoiseScale, settings.Seed + descriptor.DistributionSeed);
                    maskValue *= 1f + (n - 0.5f) * 2f * Saturate(settings.NoiseStrength);
                }
                auto[layer][idx] = Saturate(maskValue) * autoRoom;
            }
        }

        for (int idx = 0; idx < res * res; idx++)
        {
            float overrideSum = 0f;
            for (int layer = 1; layer < mask.LayerCount; layer++) overrideSum += manual[layer][idx];
            float remaining = MathF.Max(0f, 1f - overrideSum);
            float autoSum = 0f;
            for (int layer = 1; layer < mask.LayerCount; layer++) autoSum += auto[layer][idx];
            float autoScale = autoSum > remaining && autoSum > 1e-5f ? remaining / autoSum : 1f;

            float sum = manual[0][idx] * remaining;
            for (int layer = 1; layer < mask.LayerCount; layer++)
            {
                float w = manual[layer][idx] + auto[layer][idx] * autoScale;
                mask.Weights[layer][idx] = w;
                sum += w;
            }
            mask.Weights[0][idx] = manual[0][idx] * remaining;

            if (sum <= 1e-5f)
            {
                mask.Weights[0][idx] = 1f;
                for (int layer = 1; layer < mask.LayerCount; layer++) mask.Weights[layer][idx] = 0f;
            }
            else
            {
                float inv = 1f / sum;
                for (int layer = 0; layer < mask.LayerCount; layer++) mask.Weights[layer][idx] *= inv;
            }
        }
    }

    public static void ApplyPresetDistribution(TerrainPaintMask mask, TerrainAutoLandscapePreset preset, float noiseStrength = 0.35f, float curvatureStrength = 0.35f, int? seed = null)
    {
        for (int index = 1; index < mask.LayerCount; index++)
        {
            var layer = mask.Layers[index];
            // Slot 1 is the native base material; procedural candidates occupy slots 2–5.
            if (index == 1)
            {
                layer.AutoDistribution = false;
                layer.Intensity = 1f;
                continue;
            }
            string category = layer.CategoryKey.Trim().ToLowerInvariant();
            string identity = $"{category} {layer.AssetId} {layer.Id} {layer.Name}".ToLowerInvariant();
            bool rock = category is "rock" or "rocha" || identity.Contains("rock", StringComparison.Ordinal) || identity.Contains("rocha", StringComparison.Ordinal);
            bool grass = category is "grass" or "grama" || identity.Contains("grass", StringComparison.Ordinal) || identity.Contains("grama", StringComparison.Ordinal);
            bool soil = category is "soil" or "ground" or "ground085" or "ground037" or "dirt" or "terra" ||
                        identity.Contains("ground", StringComparison.Ordinal) || identity.Contains("terra", StringComparison.Ordinal) ||
                        identity.Contains("soil", StringComparison.Ordinal) || identity.Contains("dirt", StringComparison.Ordinal);
            layer.AutoDistribution = rock || grass || soil;
            layer.TriplanarEnabled = rock || grass || soil;
            layer.DistributionSeed = seed ?? mask.AutoLandscape.Seed;

            switch (preset)
            {
                case TerrainAutoLandscapePreset.MontanhasRochosas:
                    layer.Intensity = rock ? 1.35f : grass ? 0.48f : 0.82f;
                    layer.SlopeMinDegrees = rock ? 16f : grass ? 0f : 8f;
                    layer.SlopeMaxDegrees = rock ? 90f : grass ? 28f : 52f;
                    layer.CurvatureInfluence = rock ? 0.55f : grass ? -0.2f : 0.05f;
                    break;
                case TerrainAutoLandscapePreset.ColinasVerdes:
                    layer.Intensity = grass ? 1.15f : rock ? 0.45f : 0.40f;
                    layer.SlopeMinDegrees = rock ? 34f : 0f;
                    layer.SlopeMaxDegrees = grass ? 30f : rock ? 90f : 38f;
                    layer.CurvatureInfluence = grass ? -0.35f : rock ? 0.3f : -0.1f;
                    break;
                case TerrainAutoLandscapePreset.ValeNatural:
                    layer.Intensity = rock ? 0.9f : grass ? 0.95f : 0.8f;
                    layer.SlopeMinDegrees = rock ? 28f : 0f;
                    layer.SlopeMaxDegrees = rock ? 90f : grass ? 24f : 44f;
                    layer.CurvatureInfluence = grass ? -0.55f : rock ? 0.35f : -0.3f;
                    break;
                case TerrainAutoLandscapePreset.TerrenoArido:
                    layer.Intensity = grass ? 0.12f : rock ? 0.78f : 1.2f;
                    layer.SlopeMinDegrees = rock ? 28f : 0f;
                    layer.SlopeMaxDegrees = rock ? 90f : 58f;
                    layer.CurvatureInfluence = rock ? 0.35f : -0.08f;
                    break;
                default:
                    layer.Intensity = grass ? 1.0f : rock ? 0.9f : 0.7f;
                    layer.SlopeMinDegrees = rock ? 30f : 0f;
                    layer.SlopeMaxDegrees = rock ? 90f : grass ? 30f : 55f;
                    layer.CurvatureInfluence = grass ? -0.25f : rock ? 0.4f : -0.05f;
                    break;
            }
            layer.RegionalVariationStrength = Math.Clamp(noiseStrength, 0f, 1f);
            layer.CurvatureInfluence *= Math.Clamp(curvatureStrength, 0f, 1f);
        }
    }

    /// <summary>
    /// Shared 4-layer Height Blend matching ComputeHeightBlendWeights4 in Shaders/PbrMaterialSampling.hlsli.
    /// Explicitly falls back to Layer 0 if all input weights are zero.
    /// </summary>
    public static Vector4 ComputeHeightBlendWeights4(
        Vector4 layerWeights,
        Vector4 layerHeights,
        Vector4 layerPriorities,
        float heightInfluence,
        float blendWidth)
    {
        float wSum = layerWeights.X + layerWeights.Y + layerWeights.Z + layerWeights.W;
        if (wSum <= 1e-4f)
            return new Vector4(1f, 0f, 0f, 0f);

        float width = MathF.Max(blendWidth, 0.02f);
        float hInf = MathF.Max(heightInfluence, 0f);

        float s0 = layerWeights.X > 1e-4f ? layerWeights.X + layerHeights.X * hInf + layerPriorities.X * 0.03f : -10f;
        float s1 = layerWeights.Y > 1e-4f ? layerWeights.Y + layerHeights.Y * hInf + layerPriorities.Y * 0.03f : -10f;
        float s2 = layerWeights.Z > 1e-4f ? layerWeights.Z + layerHeights.Z * hInf + layerPriorities.Z * 0.03f : -10f;
        float s3 = layerWeights.W > 1e-4f ? layerWeights.W + layerHeights.W * hInf + layerPriorities.W * 0.03f : -10f;

        float maxScore = MathF.Max(MathF.Max(s0, s1), MathF.Max(s2, s3));
        float b0 = layerWeights.X > 1e-4f ? MathF.Max(s0 - maxScore + width, 0f) : 0f;
        float b1 = layerWeights.Y > 1e-4f ? MathF.Max(s1 - maxScore + width, 0f) : 0f;
        float b2 = layerWeights.Z > 1e-4f ? MathF.Max(s2 - maxScore + width, 0f) : 0f;
        float b3 = layerWeights.W > 1e-4f ? MathF.Max(s3 - maxScore + width, 0f) : 0f;

        float bSum = b0 + b1 + b2 + b3;
        if (bSum <= 1e-5f)
            return new Vector4(1f, 0f, 0f, 0f);

        float inv = 1f / bSum;
        return new Vector4(b0 * inv, b1 * inv, b2 * inv, b3 * inv);
    }
}
