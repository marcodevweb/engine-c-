namespace Engine.Terrain;

/// <summary>
/// Procedural noise & relief generator adapted from Auburn FastNoiseLite (MIT License).
/// </summary>
public static class TerrainNoise
{
    public static float Evaluate(
        float x,
        float z,
        TerrainNoiseKind kind,
        int seed,
        float frequency,
        int octaves,
        float lacunarity,
        float gain,
        float warpStrength,
        float directionAngleDeg)
    {
        float rad = directionAngleDeg * (MathF.PI / 180f);
        float c = MathF.Cos(rad);
        float s = MathF.Sin(rad);
        float rx = x * c - z * s;
        float rz = x * s + z * c;

        if (kind == TerrainNoiseKind.DomainWarp && warpStrength > 0.001f)
        {
            float wx = FbmValue(rx * frequency * 0.7f + 13.7f, rz * frequency * 0.7f - 9.2f, seed + 17, 3, 2f, 0.5f);
            float wz = FbmValue(rx * frequency * 0.7f - 41.1f, rz * frequency * 0.7f + 27.4f, seed + 53, 3, 2f, 0.5f);
            rx += wx * (warpStrength / Math.Max(frequency, 1e-4f));
            rz += wz * (warpStrength / Math.Max(frequency, 1e-4f));
        }

        float sx = rx * frequency;
        float sz = rz * frequency;

        return kind switch
        {
            TerrainNoiseKind.Perlin => GradientNoise(sx, sz, seed),
            TerrainNoiseKind.Simplex => Simplex2D(sx, sz, seed),
            TerrainNoiseKind.Ridged => RidgedFbm(sx, sz, seed, octaves, lacunarity, gain),
            TerrainNoiseKind.Cellular => Cellular2D(sx, sz, seed) * 2f - 1f,
            _ => FbmValue(sx, sz, seed, octaves, lacunarity, gain)
        };
    }

    public static float FbmValue(float x, float z, int seed, int octaves, float lacunarity, float gain)
    {
        float sum = 0f;
        float amp = 1f;
        float norm = 0f;
        float freq = 1f;
        int oct = Math.Clamp(octaves, 1, 8);
        for (int i = 0; i < oct; i++)
        {
            sum += GradientNoise(x * freq, z * freq, seed + i * 101) * amp;
            norm += amp;
            freq *= lacunarity;
            amp *= gain;
        }
        return sum / Math.Max(norm, 1e-4f);
    }

    public static float RidgedFbm(float x, float z, int seed, int octaves, float lacunarity, float gain)
    {
        float sum = 0f;
        float amp = 0.5f;
        float weight = 1f;
        float freq = 1f;
        float norm = 0f;
        int oct = Math.Clamp(octaves, 1, 8);
        for (int i = 0; i < oct; i++)
        {
            float n = 1f - MathF.Abs(GradientNoise(x * freq, z * freq, seed + i * 131));
            n *= n * weight;
            weight = Math.Clamp(n * 1.8f, 0f, 1f);
            sum += n * amp;
            norm += amp;
            freq *= lacunarity;
            amp *= gain;
        }
        return (sum / Math.Max(norm, 1e-4f)) * 2f - 1f;
    }

    public static float Simplex2D(float x, float y, int seed)
    {
        const float F2 = 0.366025403784f;
        const float G2 = 0.211324865405f;
        float s = (x + y) * F2;
        int i = FastFloor(x + s);
        int j = FastFloor(y + s);
        float t = (i + j) * G2;
        float x0 = x - (i - t);
        float y0 = y - (j - t);
        int i1 = x0 > y0 ? 1 : 0;
        int j1 = x0 > y0 ? 0 : 1;
        float x1 = x0 - i1 + G2;
        float y1 = y0 - j1 + G2;
        float x2 = x0 - 1f + 2f * G2;
        float y2 = y0 - 1f + 2f * G2;

        float n0 = GradSimplex(i, j, x0, y0, seed);
        float n1 = GradSimplex(i + i1, j + j1, x1, y1, seed);
        float n2 = GradSimplex(i + 1, j + 1, x2, y2, seed);
        return 45f * (n0 + n1 + n2);
    }

    private static float GradSimplex(int ix, int iy, float dx, float dy, int seed)
    {
        float t = 0.5f - dx * dx - dy * dy;
        if (t <= 0f) return 0f;
        t *= t;
        var (gx, gz) = HashGrad(ix, iy, seed);
        return t * t * (gx * dx + gz * dy);
    }

    public static float GradientNoise(float x, float y, int seed)
    {
        int x0 = FastFloor(x);
        int y0 = FastFloor(y);
        float fx = x - x0;
        float fy = y - y0;
        float u = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
        float v = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);

        float n00 = DotGrad(x0, y0, fx, fy, seed);
        float n10 = DotGrad(x0 + 1, y0, fx - 1f, fy, seed);
        float n01 = DotGrad(x0, y0 + 1, fx, fy - 1f, seed);
        float n11 = DotGrad(x0 + 1, y0 + 1, fx - 1f, fy - 1f, seed);

        float nx0 = n00 + (n10 - n00) * u;
        float nx1 = n01 + (n11 - n01) * u;
        return Math.Clamp((nx0 + (nx1 - nx0) * v) * 1.4f, -1f, 1f);
    }

    public static float Cellular2D(float x, float y, int seed)
    {
        int xi = FastFloor(x);
        int yi = FastFloor(y);
        float minDist = 999f;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int cx = xi + dx;
                int cy = yi + dy;
                float px = cx + Hash01(cx, cy, seed);
                float py = cy + Hash01(cx, cy, seed + 911);
                float ddx = px - x;
                float ddy = py - y;
                float d = ddx * ddx + ddy * ddy;
                if (d < minDist) minDist = d;
            }
        }
        return Math.Clamp(MathF.Sqrt(minDist), 0f, 1f);
    }

    public static float[] GenerateReliefHeights(
        TerrainHeightmap hm,
        TerrainProceduralPreset preset,
        int seed,
        float maxHeightMeters,
        float frequency,
        float scale,
        float roughness,
        int octaves,
        bool applyThermalPass)
    {
        int res = hm.Resolution;
        var outH = new float[res * res];
        float freq = Math.Max(frequency / Math.Max(scale, 0.05f), 1e-5f);
        float lac = 1.95f + roughness * 0.35f;
        float gain = Math.Clamp(0.32f + roughness * 0.36f, 0.2f, 0.72f);

        for (int z = 0; z < res; z++)
        {
            hm.GridToWorld(0, z, out _, out float wz);
            for (int x = 0; x < res; x++)
            {
                hm.GridToWorld(x, z, out float wx, out _);
                float nx = wx / Math.Max(hm.HalfWidth, 1f);
                float nz = wz / Math.Max(hm.HalfLength, 1f);
                float radDist = MathF.Sqrt(nx * nx + nz * nz);

                float h = preset switch
                {
                    TerrainProceduralPreset.Mountains =>
                        (RidgedFbm(wx * freq, wz * freq, seed, octaves, lac, gain) * 0.5f + 0.5f) * maxHeightMeters *
                        (0.45f + 0.55f * (FbmValue(wx * freq * 0.45f, wz * freq * 0.45f, seed + 9, 3, 2f, 0.5f) * 0.5f + 0.5f)),

                    TerrainProceduralPreset.Hills =>
                        (FbmValue(wx * freq * 1.15f, wz * freq * 1.15f, seed, octaves, lac, gain) * 0.5f + 0.42f) * (maxHeightMeters * 0.48f),

                    TerrainProceduralPreset.Plains =>
                        FbmValue(wx * freq * 0.55f, wz * freq * 0.55f, seed, Math.Min(octaves, 3), 2f, 0.4f) * (maxHeightMeters * 0.08f),

                    TerrainProceduralPreset.Valleys =>
                        (MathF.Abs(FbmValue(wx * freq * 0.9f, wz * freq * 0.9f, seed, octaves, lac, gain)) * 0.85f - 0.18f) * (maxHeightMeters * 0.65f),

                    TerrainProceduralPreset.Island =>
                        Math.Max(0f, ((FbmValue(wx * freq, wz * freq, seed, octaves, lac, gain) * 0.5f + 0.55f) - MathF.Pow(Math.Clamp(radDist, 0f, 1.3f), 1.85f) * 0.88f)) * maxHeightMeters - maxHeightMeters * 0.06f,

                    TerrainProceduralPreset.Rocky =>
                        (RidgedFbm(wx * freq * 1.5f, wz * freq * 1.5f, seed, octaves, 2.25f, 0.56f) * 0.45f +
                         Cellular2D(wx * freq * 2.1f, wz * freq * 2.1f, seed + 77) * 0.35f) * (maxHeightMeters * 0.72f),

                    _ => (FbmValue(wx * freq, wz * freq, seed, octaves, lac, gain) * 0.5f + 0.3f) * (maxHeightMeters * 0.55f)
                };

                outH[z * res + x] = Math.Clamp(h, hm.MinHeightMeters, hm.MaxHeightMeters);
            }
        }

        if (applyThermalPass)
        {
            var tmp = (float[])outH.Clone();
            float talus = hm.StepX * MathF.Tan(35f * MathF.PI / 180f);
            for (int iter = 0; iter < 4; iter++)
            {
                Array.Copy(outH, tmp, outH.Length);
                for (int z = 1; z < res - 1; z++)
                {
                    for (int x = 1; x < res - 1; x++)
                    {
                        int idx = z * res + x;
                        float hC = tmp[idx];
                        float maxDiff = 0f;
                        int bestIdx = -1;
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dz == 0) continue;
                                int nIdx = (z + dz) * res + (x + dx);
                                float d = hC - tmp[nIdx];
                                if (d > maxDiff) { maxDiff = d; bestIdx = nIdx; }
                            }
                        }
                        if (bestIdx >= 0 && maxDiff > talus)
                        {
                            float move = (maxDiff - talus) * 0.25f;
                            outH[idx] -= move;
                            outH[bestIdx] += move;
                        }
                    }
                }
            }
        }

        return outH;
    }

    private static int FastFloor(float v) => v >= 0f ? (int)v : (int)v - 1;

    private static float DotGrad(int ix, int iy, float dx, float dy, int seed)
    {
        var (gx, gz) = HashGrad(ix, iy, seed);
        return gx * dx + gz * dy;
    }

    private static (float, float) HashGrad(int x, int y, int seed)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
        h = (h ^ (h >> 13)) * 1274126177u;
        float angle = (h & 4095u) * (MathF.PI * 2f / 4096f);
        return (MathF.Cos(angle), MathF.Sin(angle));
    }

    private static float Hash01(int x, int y, int seed)
    {
        uint h = (uint)(x * 1619 + y * 31337 + seed * 6971);
        h = (h * h * 60493u + 19990303u) & 0x7FFFFFFFu;
        return (h % 10000u) / 10000f;
    }
}
