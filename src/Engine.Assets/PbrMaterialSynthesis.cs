using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Engine.Assets;

/// <summary>
/// Creates low-amplitude, periodic helper maps from measured source statistics.
/// Originals are read-only; generated data is stored beside the installed material.
/// </summary>
public static class PbrMaterialSynthesis
{
    public const int ProcessingVersion = 1;
    public const int DefaultResolution = 512;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static PbrMaterialDerivedMetadata Generate(
        string outputDirectory,
        string? baseColorPath,
        string? heightPath,
        PbrMaterialStatistics statistics,
        string category,
        string normalConvention,
        bool tileable,
        bool preserveUvOrientation,
        float physicalScaleMeters,
        bool physicalScaleKnown,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistics);
        Directory.CreateDirectory(outputDirectory);
        string seedText = string.Join('|', statistics.SourceHashes.OrderBy(x => x.Key).Select(x => x.Value));
        int seed = seedText.Length == 0 ? 17 : BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(seedText)), 0);
        var color = ReadMap(baseColorPath, DefaultResolution, linearizeSrgb: true, fallback: (0.5f, 0.5f, 0.5f));
        var height = ReadMap(heightPath, DefaultResolution, linearizeSrgb: false, fallback: (0.5f, 0.5f, 0.5f));

        var meso = new byte[DefaultResolution * DefaultResolution * 4];
        var regional = new byte[meso.Length];
        var macro = new byte[meso.Length];
        var mesoNormal = new byte[meso.Length];
        float colorDeviation = Math.Clamp(statistics.BaseColorStdDevLinear.DefaultIfEmpty(0.1f).Average(), 0.01f, 0.35f);
        float heightRange = Math.Clamp(statistics.HeightP95 - statistics.HeightP05, 0f, 1f);
        bool geological = category is "Soil" or "Rock" or "Sand" or "Gravel" or "Mud" or "Grass";
        float materialAmplitude = geological ? 1f : 0.25f;

        for (int y = 0; y < DefaultResolution; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int x = 0; x < DefaultResolution; x++)
            {
                int i = (y * DefaultResolution + x) * 4;
                float u = x / (float)DefaultResolution;
                float v = y / (float)DefaultResolution;
                var c = color[y * DefaultResolution + x];
                var h = height[y * DefaultResolution + x];
                float luma = c.R * 0.2126f + c.G * 0.7152f + c.B * 0.0722f;

                // Periodic value noise keeps helper maps seamless. Their low amplitudes
                // modulate the source statistics rather than painting a second albedo.
                float nFine = PeriodicFbm(u, v, seed, 6, 0.52f);
                float nMeso = PeriodicFbm(u, v, seed ^ 0x2d31, 2, 0.58f);
                float nRegion = PeriodicFbm(u, v, seed ^ 0x6a09, 1, 0.62f);
                float sourceSignal = Math.Clamp((luma - 0.5f) * 0.18f + (h.R - 0.5f) * heightRange * 0.12f, -0.06f, 0.06f);
                float mesoFactor = Math.Clamp(0.5f + materialAmplitude * (nFine * 0.11f + nMeso * 0.055f + sourceSignal), 0.34f, 0.66f);
                float regionFactor = Math.Clamp(0.5f + materialAmplitude * (nMeso * 0.09f + nRegion * 0.12f + (nMeso * nRegion) * 0.035f), 0.36f, 0.64f);
                float macroFactor = Math.Clamp(0.5f + materialAmplitude * (nRegion * 0.18f + nMeso * 0.045f), 0.38f, 0.62f);
                WriteNeutralModulation(meso, i, mesoFactor, Math.Clamp(0.5f + nMeso * 0.08f, 0.42f, 0.58f));
                WriteNeutralModulation(regional, i, regionFactor, Math.Clamp(0.5f + nRegion * 0.07f, 0.42f, 0.58f));
                WriteNeutralModulation(macro, i, macroFactor, Math.Clamp(0.5f + nRegion * 0.05f, 0.44f, 0.56f));

                float left = height[y * DefaultResolution + Math.Max(0, x - 1)].R;
                float right = height[y * DefaultResolution + Math.Min(DefaultResolution - 1, x + 1)].R;
                float up = height[Math.Max(0, y - 1) * DefaultResolution + x].R;
                float down = height[Math.Min(DefaultResolution - 1, y + 1) * DefaultResolution + x].R;
                float strength = heightRange > 0.005f ? Math.Clamp(heightRange * 2.25f, 0f, 0.16f) : 0f;
                float nx = Math.Clamp((left - right) * strength, -0.16f, 0.16f);
                float ny = Math.Clamp((up - down) * strength, -0.16f, 0.16f);
                float nz = MathF.Sqrt(Math.Max(0f, 1f - nx * nx - ny * ny));
                mesoNormal[i] = Encode(nx * 0.5f + 0.5f);
                mesoNormal[i + 1] = Encode(ny * 0.5f + 0.5f);
                mesoNormal[i + 2] = Encode(nz * 0.5f + 0.5f);
                mesoNormal[i + 3] = 255;
            }
        }

        string[] names = ["MesoModulation.png", "RegionalModulation.png", "MacroModulation.png", "MesoNormal.png"];
        byte[][] maps = [meso, regional, macro, mesoNormal];
        var metadata = new PbrMaterialDerivedMetadata
        {
            ProcessingVersion = ProcessingVersion,
            NormalConvention = normalConvention,
            Category = category,
            Tileable = tileable,
            PreserveUvOrientation = preserveUvOrientation,
            PhysicalScaleMeters = physicalScaleKnown ? physicalScaleMeters : 0f,
            PhysicalScaleKnown = physicalScaleKnown,
            Provenance = "procedural_approximation"
        };
        for (int mapIndex = 0; mapIndex < names.Length; mapIndex++)
        {
            string full = Path.Combine(outputDirectory, names[mapIndex]);
            WritePng(full, maps[mapIndex], DefaultResolution, DefaultResolution);
            string key = Path.GetFileNameWithoutExtension(names[mapIndex]);
            metadata.Maps[key] = Path.Combine("Textures", "Derived", names[mapIndex]).Replace('\\', '/');
            metadata.Sha256[key] = Convert.ToHexString(SHA256.HashData(maps[mapIndex]));
        }
        File.WriteAllText(Path.Combine(outputDirectory, "MaterialStatistics.json"), JsonSerializer.Serialize(statistics, JsonOptions));
        return metadata;
    }

    private static (float R, float G, float B)[] ReadMap(string? path, int size, bool linearizeSrgb, (float R, float G, float B) fallback)
    {
        var output = new (float R, float G, float B)[size * size];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Array.Fill(output, fallback);
            return output;
        }
        using var source = new Bitmap(path);
        using var reduced = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(reduced))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(source, 0, 0, size, size);
        }
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Color c = reduced.GetPixel(x, y);
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            if (linearizeSrgb) { r = SrgbToLinear(r); g = SrgbToLinear(g); b = SrgbToLinear(b); }
            output[y * size + x] = (r, g, b);
        }
        return output;
    }

    private static float PeriodicFbm(float u, float v, int seed, int octaves, float persistence)
    {
        float total = 0f, amplitude = 1f, weight = 0f;
        for (int octave = 0; octave < octaves; octave++)
        {
            int period = Math.Max(1, 1 << octave);
            total += PeriodicNoise(u * period, v * period, period, seed + octave * 7919) * amplitude;
            weight += amplitude;
            amplitude *= persistence;
        }
        return weight > 0f ? total / weight : 0f;
    }

    private static float PeriodicNoise(float x, float y, int period, int seed)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float tx = Smooth(frac(x)), ty = Smooth(frac(y));
        float a = Hash(Mod(x0, period), Mod(y0, period), seed), b = Hash(Mod(x0 + 1, period), Mod(y0, period), seed);
        float c = Hash(Mod(x0, period), Mod(y0 + 1, period), seed), d = Hash(Mod(x0 + 1, period), Mod(y0 + 1, period), seed);
        return Lerp(Lerp(a, b, tx), Lerp(c, d, tx), ty) * 2f - 1f;
    }

    private static int Mod(int value, int modulus) => (value % modulus + modulus) % modulus;

    private static float Hash(int x, int y, int seed)
    {
        uint h = unchecked((uint)(x * 0x8da6b343) ^ (uint)(y * 0xd8163841) ^ (uint)seed);
        h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16;
        return (h & 0x00ffffff) / 16777215f;
    }

    private static float frac(float x) => x - MathF.Floor(x);
    private static float Smooth(float x) => x * x * (3f - 2f * x);
    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    private static float SrgbToLinear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    private static byte Encode(float x) => (byte)Math.Clamp((int)MathF.Round(Math.Clamp(x, 0f, 1f) * 255f), 0, 255);

    private static void WriteNeutralModulation(byte[] rgba, int offset, float modulation, float roughness)
    {
        byte m = Encode(modulation), r = Encode(roughness);
        rgba[offset] = m; rgba[offset + 1] = r; rgba[offset + 2] = 128; rgba[offset + 3] = 255;
    }

    private static void WritePng(string path, byte[] rgba, int width, int height)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var rect = new Rectangle(0, 0, width, height);
        var data = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        var bgra = new byte[rgba.Length];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            bgra[i] = rgba[i + 2]; bgra[i + 1] = rgba[i + 1]; bgra[i + 2] = rgba[i]; bgra[i + 3] = rgba[i + 3];
        }
        try { Marshal.Copy(bgra, 0, data.Scan0, bgra.Length); }
        finally { bitmap.UnlockBits(data); }
        bitmap.Save(path, ImageFormat.Png);
    }
}
