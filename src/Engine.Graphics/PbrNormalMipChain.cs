using System.Numerics;

namespace Engine.Graphics;

/// <summary>A normalized normal-map mip and its pre-normalization mean-vector length.</summary>
public sealed record PbrNormalMipLevel(int Width, int Height, byte[] Rgba, float[] MeanVectorLengths);

/// <summary>
/// Builds normal mips by filtering the original vector distribution. Mean-vector
/// lengths retain the lost slope variance for Toksvig roughness filtering.
/// </summary>
public static class PbrNormalMipChain
{
    public static IReadOnlyList<PbrNormalMipLevel> Build(byte[] rgba, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (width <= 0 || height <= 0 || rgba.Length < checked(width * height * 4))
            throw new ArgumentException("Normal map dimensions do not match its RGBA data.", nameof(rgba));

        int mipCount = Math.Max(1, (int)MathF.Floor(MathF.Log2(Math.Max(width, height))) + 1);
        var result = new List<PbrNormalMipLevel>(mipCount)
        {
            new(width, height, rgba, Array.Empty<float>())
        };

        // Keep the unnormalized mean vectors between levels. Re-encoding each
        // level as unit vectors before the next filter loses subpixel variance.
        var previousMeans = new Vector3[checked(width * height)];
        for (int i = 0; i < previousMeans.Length; i++)
        {
            int p = i * 4;
            float nx = rgba[p] * (2f / 255f) - 1f;
            float ny = rgba[p + 1] * (2f / 255f) - 1f;
            float nz = MathF.Sqrt(Math.Max(0f, 1f - nx * nx - ny * ny));
            previousMeans[i] = new Vector3(nx, ny, nz);
        }

        int previousWidth = width;
        int previousHeight = height;
        for (int mip = 1; mip < mipCount; mip++)
        {
            int nextWidth = Math.Max(1, previousWidth >> 1);
            int nextHeight = Math.Max(1, previousHeight >> 1);
            var nextRgba = new byte[checked(nextWidth * nextHeight * 4)];
            var nextLengths = new float[checked(nextWidth * nextHeight)];
            var nextMeans = new Vector3[nextLengths.Length];

            for (int y = 0; y < nextHeight; y++)
            {
                double y0 = y * (double)previousHeight / nextHeight;
                double y1 = (y + 1) * (double)previousHeight / nextHeight;
                for (int x = 0; x < nextWidth; x++)
                {
                    double x0 = x * (double)previousWidth / nextWidth;
                    double x1 = (x + 1) * (double)previousWidth / nextWidth;
                    var weightedMean = Vector3.Zero;
                    double totalWeight = 0.0;
                    for (int sy = (int)Math.Floor(y0); sy < (int)Math.Ceiling(y1); sy++)
                    {
                        double wy = Math.Max(0.0, Math.Min(y1, sy + 1.0) - Math.Max(y0, sy));
                        for (int sx = (int)Math.Floor(x0); sx < (int)Math.Ceiling(x1); sx++)
                        {
                            double wx = Math.Max(0.0, Math.Min(x1, sx + 1.0) - Math.Max(x0, sx));
                            double weight = wx * wy;
                            weightedMean += previousMeans[Math.Min(sy, previousHeight - 1) * previousWidth + Math.Min(sx, previousWidth - 1)] * (float)weight;
                            totalWeight += weight;
                        }
                    }
                    Vector3 mean = totalWeight > 0.0 ? weightedMean / (float)totalWeight : Vector3.UnitZ;
                    float length = mean.Length();
                    int index = y * nextWidth + x;
                    nextLengths[index] = Math.Clamp(length, 0.05f, 1f);
                    nextMeans[index] = mean;

                    Vector3 unit = length > 1e-6f ? mean / length : Vector3.UnitZ;
                    int dst = index * 4;
                    nextRgba[dst] = Encode(unit.X);
                    nextRgba[dst + 1] = Encode(unit.Y);
                    nextRgba[dst + 2] = Encode(unit.Z);
                    nextRgba[dst + 3] = 255;
                }
            }

            result.Add(new PbrNormalMipLevel(nextWidth, nextHeight, nextRgba, nextLengths));
            previousMeans = nextMeans;
            previousWidth = nextWidth;
            previousHeight = nextHeight;
        }

        return result;
    }

    private static byte Encode(float value) => (byte)Math.Clamp(
        (int)MathF.Round((Math.Clamp(value, -1f, 1f) * 0.5f + 0.5f) * 255f), 0, 255);
}
