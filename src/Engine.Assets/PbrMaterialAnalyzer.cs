using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Engine.Assets;

/// <summary>Measures imported PBR maps without changing their source pixels.</summary>
public static class PbrMaterialAnalyzer
{
    public const int ProcessingVersion = 1;
    private const int AnalysisLimit = 512;

    public static PbrMaterialStatistics Analyze(
        IReadOnlyDictionary<string, string> texturePaths,
        string normalConvention,
        float physicalSizeMeters = 0f,
        bool physicalSizeKnown = false)
    {
        ArgumentNullException.ThrowIfNull(texturePaths);
        var stats = new PbrMaterialStatistics
        {
            PhysicalSizeMeters = physicalSizeKnown ? Math.Max(0f, physicalSizeMeters) : 0f,
            PhysicalSizeKnown = physicalSizeKnown && physicalSizeMeters > 0f,
            ProcessingVersion = ProcessingVersion
        };

        foreach (var pair in texturePaths)
        {
            if (!File.Exists(pair.Value)) continue;
            using var stream = File.OpenRead(pair.Value);
            stats.SourceHashes[pair.Key] = Convert.ToHexString(SHA256.HashData(stream));
        }

        if (TryGet(texturePaths, "BaseColor", out var colorPath))
        {
            using (var source = new Bitmap(colorPath))
            {
                stats.BaseColorWidth = source.Width;
                stats.BaseColorHeight = source.Height;
            }
            var image = ReadLinearImage(colorPath, srgb: true);
            var mean = new double[3];
            var m2 = new double[3];
            var histogram = new int[16];
            var luminances = new double[image.Pixels.Length / 4];
            double edgeDiff = 0;
            int edgeCount = 0;
            int count = 0;
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                int p = (y * image.Width + x) * 4;
                double r = image.Pixels[p] / 255d;
                double g = image.Pixels[p + 1] / 255d;
                double b = image.Pixels[p + 2] / 255d;
                double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                int index = count++;
                luminances[index] = luma;
                histogram[Math.Min(15, (int)(luma * 16))]++;
                double[] channels = [r, g, b];
                for (int c = 0; c < 3; c++)
                {
                    double delta = channels[c] - mean[c];
                    mean[c] += delta / count;
                    m2[c] += delta * (channels[c] - mean[c]);
                }
                if (x == 0)
                {
                    int q = (y * image.Width + image.Width - 1) * 4;
                    edgeDiff += Math.Abs(luma - Luma(image.Pixels, q, srgb: false)); edgeCount++;
                }
                if (y == 0)
                {
                    int q = ((image.Height - 1) * image.Width + x) * 4;
                    edgeDiff += Math.Abs(luma - Luma(image.Pixels, q, srgb: false)); edgeCount++;
                }
            }
            stats.MeanBaseColorLinear = mean.Select(v => (float)v).ToArray();
            stats.BaseColorStdDevLinear = Enumerable.Range(0, 3).Select(c => (float)Math.Sqrt(m2[c] / Math.Max(count, 1))).ToArray();
            stats.BaseColorLuminanceHistogram = histogram.Select(v => count == 0 ? 0f : v / (float)count).ToArray();
            stats.EdgeDifference = edgeCount == 0 ? 0f : (float)(edgeDiff / edgeCount);
        }

        if (TryGet(texturePaths, "Roughness", out var roughPath))
        {
            var values = ReadScalar(roughPath);
            stats.RoughnessMean = values.Length == 0 ? 0.5f : values.Average();
            stats.RoughnessP05 = Percentile(values, 0.05f);
            stats.RoughnessP95 = Percentile(values, 0.95f);
        }
        if (TryGet(texturePaths, "Height", out var heightPath))
        {
            var values = ReadScalar(heightPath);
            stats.HeightP05 = Percentile(values, 0.05f);
            stats.HeightP95 = Percentile(values, 0.95f);
        }
        if (TryGet(texturePaths, "NormalDX", out var normalPath) || TryGet(texturePaths, "Normal", out normalPath))
        {
            using (var source = new Bitmap(normalPath))
            {
                stats.NormalWidth = source.Width;
                stats.NormalHeight = source.Height;
            }
            var normal = ReadLinearImage(normalPath, srgb: false);
            Vector3 meanNormal = Vector3.Zero;
            int n = 0;
            for (int i = 0; i < normal.Pixels.Length; i += 4)
            {
                float x = normal.Pixels[i] / 127.5f - 1f;
                float y = normal.Pixels[i + 1] / 127.5f - 1f;
                if (normalConvention.Equals("OpenGL", StringComparison.OrdinalIgnoreCase) ||
                    normalConvention.Equals("GL", StringComparison.OrdinalIgnoreCase)) y = -y;
                float z = MathF.Sqrt(Math.Max(0f, 1f - x * x - y * y));
                meanNormal += new Vector3(x, y, z);
                n++;
            }
            stats.NormalMeanVectorLength = n == 0 ? 1f : (meanNormal / n).Length();
            stats.NormalVariance = Math.Clamp(1f - stats.NormalMeanVectorLength, 0f, 1f);
        }
        return stats;
    }

    private static bool TryGet(IReadOnlyDictionary<string, string> paths, string key, out string path)
    {
        if (paths.TryGetValue(key, out path!) && File.Exists(path)) return true;
        path = string.Empty;
        return false;
    }

    private static (int Width, int Height, byte[] Pixels) ReadLinearImage(string path, bool srgb)
    {
        using var source = new Bitmap(path);
        int width = Math.Min(AnalysisLimit, source.Width);
        int height = Math.Min(AnalysisLimit, source.Height);
        using var reduced = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = System.Drawing.Graphics.FromImage(reduced))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(source, 0, 0, width, height);
        }
        var rect = new Rectangle(0, 0, width, height);
        var data = reduced.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var bgra = new byte[checked(width * height * 4)];
        try { Marshal.Copy(data.Scan0, bgra, 0, bgra.Length); }
        finally { reduced.UnlockBits(data); }
        var rgba = new byte[bgra.Length];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = ToLinearByte(bgra[i + 2], srgb);
            rgba[i + 1] = ToLinearByte(bgra[i + 1], srgb);
            rgba[i + 2] = ToLinearByte(bgra[i], srgb);
            rgba[i + 3] = 255;
        }
        return (width, height, rgba);
    }

    private static byte ToLinearByte(byte value, bool srgb)
    {
        if (!srgb) return value;
        float c = value / 255f;
        float linear = c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        return (byte)Math.Clamp((int)MathF.Round(linear * 255f), 0, 255);
    }

    private static float Luma(byte[] rgba, int offset, bool srgb)
    {
        float r = rgba[offset] / 255f, g = rgba[offset + 1] / 255f, b = rgba[offset + 2] / 255f;
        if (srgb) { r = SrgbToLinear(r); g = SrgbToLinear(g); b = SrgbToLinear(b); }
        return 0.2126f * r + 0.7152f * g + 0.0722f * b;
    }

    private static float SrgbToLinear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);

    private static float[] ReadScalar(string path)
    {
        var (_, _, pixels) = ReadLinearImage(path, srgb: false);
        var values = new float[pixels.Length / 4];
        for (int i = 0; i < values.Length; i++) values[i] = pixels[i * 4] / 255f;
        Array.Sort(values);
        return values;
    }

    private static float Percentile(float[] sortedValues, float percentile)
    {
        if (sortedValues.Length == 0) return 0.5f;
        int index = Math.Clamp((int)MathF.Round((sortedValues.Length - 1) * percentile), 0, sortedValues.Length - 1);
        return sortedValues[index];
    }
}
