using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Engine.Assets;

/// <summary>
/// Generates correlated multi-scale geological and surface helper maps from measured source statistics.
/// Source 4K/2K/1K textures are never modified; derived textures carry explicit provenance metadata.
/// </summary>
public static class PbrMaterialSynthesis
{
    public const int ProcessingVersion = 2;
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
        var mesoHeightField = new float[DefaultResolution * DefaultResolution];

        float heightRange = Math.Clamp(statistics.HeightP95 - statistics.HeightP05, 0f, 1f);
        bool geological = category is "Soil" or "Rock" or "Sand" or "Gravel" or "Mud" or "Grass";
        bool directional = category is "Wood" or "Brick" or "Asphalt" or "Ceramic" or "Fabric";
        float materialAmplitude = geological ? 1.0f : (directional ? 0.30f : 0.15f);

        var parsedCategory = Enum.TryParse<PbrMaterialCategory>(category, true, out var catEnum)
            ? catEnum
            : PbrMaterialCategory.Custom;
        var profile = PbrMaterialClassifier.GetProfile(parsedCategory);

        for (int y = 0; y < DefaultResolution; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int x = 0; x < DefaultResolution; x++)
            {
                int idx = y * DefaultResolution + x;
                int i = idx * 4;
                float u = x / (float)DefaultResolution;
                float v = y / (float)DefaultResolution;
                var c = color[idx];
                var h = height[idx];
                float luma = c.R * 0.2126f + c.G * 0.7152f + c.B * 0.0722f;

                // Domain warping breaks axis alignment and circular blobs cleanly across periodic boundaries.
                float warpU = PeriodicFbm(u, v, seed ^ 0x1041, 3, 0.5f) * (directional ? 0.025f : 0.085f);
                float warpV = PeriodicFbm(u + 0.37f, v + 0.61f, seed ^ 0x2083, 3, 0.5f) * (directional ? 0.008f : 0.085f);
                float wu = Wrap01(u + warpU);
                float wv = Wrap01(v + warpV);

                // Mesoscale: gravel concentration pockets + sediment drainage channels correlated with source signal
                float nFine = PeriodicFbm(wu, wv, seed, 5, 0.54f);
                float nGravelRidge = PeriodicRidgedFbm(wu, wv, seed ^ 0x4b1d, 4, 0.52f);
                float nSedimentFlow = PeriodicFbm(wu * (directional ? 0.5f : 1f), wv, seed ^ 0x2d31, 3, 0.58f);
                float gravelConcentration = Clamp01(0.5f + 0.65f * (nGravelRidge - 0.38f) + 0.35f * nFine);
                float sedimentMask = Clamp01(0.5f - 0.55f * nSedimentFlow + 0.20f * (0.5f - luma));
                float sourceSignal = Math.Clamp((luma - 0.5f) * 0.16f + (h.R - 0.5f) * heightRange * 0.14f, -0.08f, 0.08f);

                float mesoAlbedoMod = Math.Clamp(
                    0.5f + materialAmplitude * ((gravelConcentration - 0.5f) * 0.20f - (sedimentMask - 0.5f) * 0.14f + nFine * 0.08f + sourceSignal),
                    0.22f, 0.78f);
                // Compacted sediment tends to be slightly smoother; gravel pockets slightly rougher
                float mesoRoughDelta = Math.Clamp(
                    0.5f + materialAmplitude * ((gravelConcentration - 0.5f) * 0.18f - (sedimentMask - 0.5f) * 0.16f),
                    0.30f, 0.70f);
                float mesoHeight = Clamp01(
                    0.5f + materialAmplitude * ((gravelConcentration - 0.5f) * 0.38f - (sedimentMask - 0.5f) * 0.24f + (h.R - 0.5f) * Math.Max(heightRange, 0.25f) * 0.45f));
                mesoHeightField[idx] = mesoHeight;

                WritePackedModulation(meso, i, mesoAlbedoMod, mesoRoughDelta, mesoHeight);

                // Macroscale & Regional: geological zones (compacted earth, loose sediment, gravel bed, rocky strata)
                float nRegion = PeriodicFbm(wu, wv, seed ^ 0x6a09, 2, 0.62f);
                float nMacroStrata = PeriodicRidgedFbm(Wrap01(wu + 0.19f), Wrap01(wv + 0.43f), seed ^ 0x9e37, 2, 0.58f);
                float regionFactor = Math.Clamp(
                    0.5f + materialAmplitude * (nRegion * 0.20f + (nMacroStrata - 0.45f) * 0.18f + nSedimentFlow * 0.08f),
                    0.24f, 0.76f);
                float regionMask = Clamp01(0.5f + 0.65f * (nRegion + (nMacroStrata - 0.42f) * 0.65f));
                WritePackedModulation(regional, i, regionFactor,
                    Math.Clamp(0.5f + materialAmplitude * (nRegion * 0.14f - nSedimentFlow * 0.08f), 0.32f, 0.68f),
                    regionMask);

                float macroFactor = Math.Clamp(
                    0.5f + materialAmplitude * ((nMacroStrata - 0.45f) * 0.24f + nRegion * 0.14f),
                    0.26f, 0.74f);
                float macroRockMask = Clamp01((nMacroStrata - 0.35f) * 1.35f + 0.25f * nRegion);
                WritePackedModulation(macro, i, macroFactor,
                    Math.Clamp(0.5f + materialAmplitude * ((nMacroStrata - 0.45f) * 0.12f), 0.34f, 0.66f),
                    macroRockMask);
            }
        }

        // Compute seamless periodic meso normal across wrap-around neighbors
        float reliefStrength = geological
            ? Math.Clamp(Math.Max(heightRange, 0.32f) * 2.8f, 0.35f, 1.35f)
            : (directional ? 0.45f : 0.18f);

        for (int y = 0; y < DefaultResolution; y++)
        for (int x = 0; x < DefaultResolution; x++)
        {
            int xm = (x - 1 + DefaultResolution) % DefaultResolution;
            int xp = (x + 1) % DefaultResolution;
            int ym = (y - 1 + DefaultResolution) % DefaultResolution;
            int yp = (y + 1) % DefaultResolution;

            float left = mesoHeightField[y * DefaultResolution + xm];
            float right = mesoHeightField[y * DefaultResolution + xp];
            float up = mesoHeightField[ym * DefaultResolution + x];
            float down = mesoHeightField[yp * DefaultResolution + x];

            float nx = Math.Clamp((left - right) * reliefStrength, -0.45f, 0.45f);
            float ny = Math.Clamp((up - down) * reliefStrength, -0.45f, 0.45f);
            float nz = MathF.Sqrt(Math.Max(1e-4f, 1f - nx * nx - ny * ny));
            int i = (y * DefaultResolution + x) * 4;
            mesoNormal[i] = Encode(nx * 0.5f + 0.5f);
            mesoNormal[i + 1] = Encode(ny * 0.5f + 0.5f);
            mesoNormal[i + 2] = Encode(nz * 0.5f + 0.5f);
            mesoNormal[i + 3] = 255;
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
            PhysicalScaleMeters = physicalScaleKnown ? physicalScaleMeters : profile.PhysicalScaleMeters,
            PhysicalScaleKnown = physicalScaleKnown,
            MesoScaleMeters = profile.MesoScaleMeters,
            MacroScaleMeters = profile.MacroScaleMeters,
            Provenance = geological
                ? "procedural_geological_synthesis"
                : (directional ? "procedural_directional_wear" : "procedural_subtle_variation")
        };

        foreach (var src in statistics.SourceHashes.Keys)
        {
            bool is4k = statistics.BaseColorWidth >= 4096 || statistics.NormalWidth >= 4096;
            metadata.MapProvenance[src] = is4k ? "original_4k" : "original_source";
        }
        metadata.MapProvenance["MesoModulation"] = metadata.Provenance;
        metadata.MapProvenance["RegionalModulation"] = metadata.Provenance;
        metadata.MapProvenance["MacroModulation"] = metadata.Provenance;
        metadata.MapProvenance["MesoNormal"] = "derived_from_source_height_and_synthesis";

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
        using (var graphics = System.Drawing.Graphics.FromImage(reduced))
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
            int period = Math.Max(1, 2 << octave);
            total += PeriodicNoise(u * period, v * period, period, seed + octave * 7919) * amplitude;
            weight += amplitude;
            amplitude *= persistence;
        }
        return weight > 0f ? total / weight : 0f;
    }

    private static float PeriodicRidgedFbm(float u, float v, int seed, int octaves, float persistence)
    {
        float total = 0f, amplitude = 1f, weight = 0f;
        for (int octave = 0; octave < octaves; octave++)
        {
            int period = Math.Max(2, 2 << octave);
            float ridge = 1f - MathF.Abs(PeriodicNoise(u * period, v * period, period, seed + octave * 4999));
            total += ridge * ridge * amplitude;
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

    private static float Wrap01(float x) => x - MathF.Floor(x);
    private static float Clamp01(float x) => Math.Clamp(x, 0f, 1f);
    private static float frac(float x) => x - MathF.Floor(x);
    private static float Smooth(float x) => x * x * (3f - 2f * x);
    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    private static float SrgbToLinear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    private static byte Encode(float x) => (byte)Math.Clamp((int)MathF.Round(Math.Clamp(x, 0f, 1f) * 255f), 0, 255);

    private static void WritePackedModulation(byte[] rgba, int offset, float modulation, float roughness, float structureMask)
    {
        rgba[offset] = Encode(modulation);
        rgba[offset + 1] = Encode(roughness);
        rgba[offset + 2] = Encode(structureMask);
        rgba[offset + 3] = 255;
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
