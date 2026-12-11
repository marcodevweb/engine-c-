using System.Numerics;
using System.Text.Json;
using Engine.Core;
using Engine.Graphics;
using Engine.Scene;
using Engine.Serialization;

namespace Engine.Lighting;

public static class LightingPersistence
{
    public static void SaveBakedLighting(string projectDir, BakedLightingMetadata metadata, BakedLightingResult result)
    {
        var lightingRoot = Path.Combine(projectDir, "Assets", "Lighting");
        var lightmapsDir = Path.Combine(lightingRoot, "Lightmaps");
        var probesDir = Path.Combine(lightingRoot, "LightProbes");
        var reflDir = Path.Combine(lightingRoot, "ReflectionProbes");

        Directory.CreateDirectory(lightmapsDir);
        Directory.CreateDirectory(probesDir);
        Directory.CreateDirectory(reflDir);

        // Save Lightmap HDR float32 binary + metadata
        var atlasPath = Path.Combine(lightmapsDir, "LightmapAtlas.hdrbin");
        var tempAtlas = atlasPath + ".tmp";
        using (var fs = new FileStream(tempAtlas, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write(result.Lightmap.Width);
            bw.Write(result.Lightmap.Height);
            foreach (var p in result.Lightmap.Pixels)
            {
                bw.Write(p.X);
                bw.Write(p.Y);
                bw.Write(p.Z);
            }
        }
        File.Move(tempAtlas, atlasPath, overwrite: true);

        // Save Light Probes JSON
        var probesPath = Path.Combine(probesDir, "Probes.json");
        ProjectFileSerializer.Save(probesPath, result.Probes);

        // Save LightingData.json
        var dataPath = Path.Combine(lightingRoot, "LightingData.json");
        ProjectFileSerializer.Save(dataPath, new
        {
            formatVersion = 1,
            metadata,
            entityLightmapRects = result.EntityLightmapRects.ToDictionary(
                k => k.Key,
                v => new { x = v.Value.X, y = v.Value.Y, z = v.Value.Z, w = v.Value.W })
        });

        EngineLogger.Info("Lighting", $"Saved baked lighting ({result.Probes.Count} probes, {result.Lightmap.Width}x{result.Lightmap.Height} lightmap) to '{lightingRoot}'.");
    }

    public static (List<GpuProbeData> Probes, GpuLightmapData? Lightmap) LoadBakedLighting(string projectDir)
    {
        var lightingRoot = Path.Combine(projectDir, "Assets", "Lighting");
        var probesPath = Path.Combine(lightingRoot, "LightProbes", "Probes.json");
        var atlasPath = Path.Combine(lightingRoot, "Lightmaps", "LightmapAtlas.hdrbin");

        List<GpuProbeData> probes = new();
        if (File.Exists(probesPath))
        {
            probes = ProjectFileSerializer.TryLoad<List<GpuProbeData>>(probesPath) ?? new();
        }

        GpuLightmapData? lightmap = null;
        if (File.Exists(atlasPath))
        {
            try
            {
                using var fs = new FileStream(atlasPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var br = new BinaryReader(fs);
                int w = br.ReadInt32();
                int h = br.ReadInt32();
                if (w > 0 && h > 0 && w <= 2048 && h <= 2048)
                {
                    var pixels = new Vector3[w * h];
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        pixels[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    }
                    lightmap = new GpuLightmapData { Width = w, Height = h, Pixels = pixels };
                }
            }
            catch (Exception ex)
            {
                EngineLogger.Warn("Lighting", $"Failed to load baked lightmap: {ex.Message}");
            }
        }

        return (probes, lightmap);
    }
}
