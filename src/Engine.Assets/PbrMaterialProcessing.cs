using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Engine.Core;
using Engine.Graphics;

namespace Engine.Assets;

/// <summary>Idempotently upgrades already-installed materials using a hash/version cache.</summary>
public static class PbrMaterialProcessing
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly string[] DerivedNames = ["MesoModulation.png", "RegionalModulation.png", "MacroModulation.png", "MesoNormal.png", "MaterialStatistics.json"];

    public static PbrMaterialAssetDocument? EnsureInstalledMaterialProcessed(string materialDirectory)
        => ProcessInstalledMaterial(materialDirectory, forceReprocess: false);

    public static PbrMaterialAssetDocument? ReprocessInstalledMaterial(string materialDirectory)
        => ProcessInstalledMaterial(materialDirectory, forceReprocess: true);

    private static PbrMaterialAssetDocument? ProcessInstalledMaterial(string materialDirectory, bool forceReprocess)
    {
        EngineLogger.Info("Material", $"PBR analysis requested for installed material: {materialDirectory}");
        if (string.IsNullOrWhiteSpace(materialDirectory) || !Directory.Exists(materialDirectory)) return null;
        var documentPath = Directory.EnumerateFiles(materialDirectory, "*.material.json", SearchOption.TopDirectoryOnly).FirstOrDefault();
        if (documentPath is null)
        {
            EngineLogger.Warn("Material", $"Material document was not found under '{materialDirectory}'.");
            return null;
        }
        var document = JsonSerializer.Deserialize<PbrMaterialAssetDocument>(File.ReadAllText(documentPath), JsonOptions);
        if (document is null) return null;
        document = PbrMaterialDocumentMigration.Upgrade(document);
        var texturesDirectory = Path.Combine(materialDirectory, "Textures");
        var texturePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in document.Textures)
        {
            string path = Path.GetFullPath(Path.Combine(materialDirectory, pair.Value.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(path)) texturePaths[pair.Key] = path;
        }
        if (!texturePaths.ContainsKey("BaseColor") && File.Exists(Path.Combine(texturesDirectory, "BaseColor.png")))
            texturePaths["BaseColor"] = Path.Combine(texturesDirectory, "BaseColor.png");
        if (!texturePaths.ContainsKey("NormalDX") && File.Exists(Path.Combine(texturesDirectory, "NormalDX.png")))
            texturePaths["NormalDX"] = Path.Combine(texturesDirectory, "NormalDX.png");
        if (!texturePaths.ContainsKey("NormalGL") && File.Exists(Path.Combine(texturesDirectory, "NormalGL.png")))
            texturePaths["NormalGL"] = Path.Combine(texturesDirectory, "NormalGL.png");
        if (!texturePaths.ContainsKey("Height") && File.Exists(Path.Combine(texturesDirectory, "Height.png")))
            texturePaths["Height"] = Path.Combine(texturesDirectory, "Height.png");

        var physicalKnown = document.Statistics?.PhysicalSizeKnown == true || document.Derived?.PhysicalScaleKnown == true;
        float physicalSize = physicalKnown
            ? Math.Max(document.Statistics?.PhysicalSizeMeters ?? document.Derived?.PhysicalScaleMeters ?? 0f, 0f)
            : 0f;
        string normalConvention = texturePaths.ContainsKey("NormalDX")
            ? "DirectX"
            : (texturePaths.ContainsKey("NormalGL") ? "OpenGL" : (string.IsNullOrWhiteSpace(document.NormalConvention) ? "DirectX" : document.NormalConvention));
        document.NormalConvention = normalConvention;
        var stats = PbrMaterialAnalyzer.Analyze(texturePaths, normalConvention, physicalSize, physicalKnown);
        string cacheKey = BuildCacheKey(stats, document.MaterialCategory);
        string cacheDirectory = Path.Combine(EnginePaths.RootDirectory, "AssetStore", "Cache", "PbrMaterialProcessing", cacheKey);
        string derivedDirectory = Path.Combine(texturesDirectory, "Derived");

        bool alreadyCurrent = !forceReprocess &&
            document.SchemaVersion >= PbrMaterialDocumentMigration.CurrentSchemaVersion &&
            document.Derived?.ProcessingVersion == PbrMaterialSynthesis.ProcessingVersion &&
            document.Statistics?.ProcessingVersion == PbrMaterialAnalyzer.ProcessingVersion &&
            document.Statistics.SourceHashes.Count == stats.SourceHashes.Count &&
            stats.SourceHashes.All(pair => document.Statistics.SourceHashes.TryGetValue(pair.Key, out var oldHash) &&
                oldHash.Equals(pair.Value, StringComparison.OrdinalIgnoreCase)) &&
            DerivedNames.All(name => File.Exists(Path.Combine(derivedDirectory, name)));
        if (alreadyCurrent)
        {
            EngineLogger.Info("Material", $"PBR derived maps are current for '{document.Name}'.");
            return document;
        }

        Directory.CreateDirectory(derivedDirectory);
        PbrMaterialProfile profile = PbrMaterialClassifier.GetProfile(
            Enum.TryParse<PbrMaterialCategory>(document.MaterialCategory, true, out var category) ? category : PbrMaterialCategory.Custom);
        PbrMaterialDerivedMetadata derived;
        if (!forceReprocess && DerivedNames.All(name => File.Exists(Path.Combine(cacheDirectory, name))) &&
            int.TryParse(File.ReadAllText(Path.Combine(cacheDirectory, "processing.version")).Trim(), out int cachedVersion) &&
            cachedVersion == PbrMaterialSynthesis.ProcessingVersion)
        {
            foreach (string name in DerivedNames)
                File.Copy(Path.Combine(cacheDirectory, name), Path.Combine(derivedDirectory, name), overwrite: true);
            var cachedStats = JsonSerializer.Deserialize<PbrMaterialStatistics>(File.ReadAllText(Path.Combine(derivedDirectory, "MaterialStatistics.json")), JsonOptions);
            if (cachedStats is not null)
            {
                cachedStats.SourceHashes = stats.SourceHashes;
                cachedStats.PhysicalSizeKnown = physicalKnown;
                cachedStats.PhysicalSizeMeters = physicalSize;
                stats = cachedStats;
            }
            derived = BuildMetadata(derivedDirectory, document, profile, stats, physicalKnown, physicalSize);
        }
        else
        {
            derived = PbrMaterialSynthesis.Generate(
                derivedDirectory,
                texturePaths.GetValueOrDefault("BaseColor"),
                texturePaths.GetValueOrDefault("Height"),
                stats,
                document.MaterialCategory,
                normalConvention,
                document.IsTileable,
                document.PreserveUvOrientation,
                physicalSize,
                physicalKnown);
            Directory.CreateDirectory(cacheDirectory);
            foreach (string name in DerivedNames)
                File.Copy(Path.Combine(derivedDirectory, name), Path.Combine(cacheDirectory, name), overwrite: true);
            File.WriteAllText(Path.Combine(cacheDirectory, "processing.version"), PbrMaterialSynthesis.ProcessingVersion.ToString());
        }

        document.SchemaVersion = PbrMaterialDocumentMigration.CurrentSchemaVersion;
        document.Statistics = stats;
        document.Derived = derived;
        string temp = documentPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(document, JsonOptions));
        File.Move(temp, documentPath, overwrite: true);
        EngineLogger.Info("Material", $"PBR analysis and derived maps updated for '{document.Name}' ({stats.BaseColorWidth}x{stats.BaseColorHeight}).");
        return document;
    }

    private static string BuildCacheKey(PbrMaterialStatistics statistics, string category)
    {
        string identity = $"pbr-processing:{PbrMaterialSynthesis.ProcessingVersion}|cat:{category}|" +
            string.Join('|', statistics.SourceHashes.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => $"{x.Key}:{x.Value}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    private static PbrMaterialDerivedMetadata BuildMetadata(
        string derivedDirectory,
        PbrMaterialAssetDocument document,
        PbrMaterialProfile profile,
        PbrMaterialStatistics statistics,
        bool physicalKnown,
        float physicalSize)
    {
        string provenance = profile.IsGeological
            ? "procedural_geological_synthesis"
            : (profile.PreserveUvOrientation ? "procedural_directional_wear" : "procedural_subtle_variation");
        var metadata = new PbrMaterialDerivedMetadata
        {
            ProcessingVersion = PbrMaterialSynthesis.ProcessingVersion,
            Category = document.MaterialCategory,
            Workflow = document.PbrWorkflow,
            NormalConvention = document.NormalConvention,
            Tileable = document.IsTileable,
            PreserveUvOrientation = document.PreserveUvOrientation,
            PhysicalScaleKnown = physicalKnown,
            PhysicalScaleMeters = physicalKnown ? physicalSize : profile.PhysicalScaleMeters,
            MesoScaleMeters = profile.MesoScaleMeters,
            MacroScaleMeters = profile.MacroScaleMeters,
            Provenance = provenance
        };
        foreach (var src in statistics.SourceHashes.Keys)
        {
            bool is4k = statistics.BaseColorWidth >= 4096 || statistics.NormalWidth >= 4096;
            metadata.MapProvenance[src] = is4k ? "original_4k" : "original_source";
        }
        metadata.MapProvenance["MesoModulation"] = provenance;
        metadata.MapProvenance["RegionalModulation"] = provenance;
        metadata.MapProvenance["MacroModulation"] = provenance;
        metadata.MapProvenance["MesoNormal"] = "derived_from_source_height_and_synthesis";
        foreach (string name in new[] { "MesoModulation", "RegionalModulation", "MacroModulation", "MesoNormal" })
        {
            string file = Path.Combine(derivedDirectory, name + ".png");
            if (!File.Exists(file)) continue;
            metadata.Maps[name] = Path.Combine("Textures", "Derived", name + ".png").Replace('\\', '/');
            using var stream = File.OpenRead(file);
            metadata.Sha256[name] = Convert.ToHexString(SHA256.HashData(stream));
        }
        return metadata;
    }

    public static ObjectPbrTextureSet? ResolveObjectTextureSet(string materialDirectory, string? explicitMaterialId = null)
    {
        if (string.IsNullOrWhiteSpace(materialDirectory) || !Directory.Exists(materialDirectory))
            return null;

        var doc = EnsureInstalledMaterialProcessed(materialDirectory);
        string texDir = Path.Combine(materialDirectory, "Textures");

        string? FindMap(string key, params string[] candidates)
        {
            if (doc is not null && doc.Textures.TryGetValue(key, out var rel) && !string.IsNullOrWhiteSpace(rel))
            {
                var abs = Path.GetFullPath(Path.Combine(materialDirectory, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (File.Exists(abs)) return abs;
            }
            foreach (var c in candidates)
            {
                var p = Path.Combine(texDir, c);
                if (File.Exists(p)) return p;
                var pRoot = Path.Combine(materialDirectory, c);
                if (File.Exists(pRoot)) return pRoot;
            }
            return null;
        }

        string? bc = FindMap("BaseColor", "BaseColor.png", "BaseColor.jpg", "Albedo.png", "Color.png");
        string? nDx = FindMap("NormalDX", "NormalDX.png", "NormalDX.jpg", "Normal.png", "Normal.jpg");
        string? nGl = FindMap("NormalGL", "NormalGL.png", "NormalGL.jpg");
        string? normalPath = nDx ?? nGl;
        bool isOpenGl = nDx is null && (nGl is not null || string.Equals(doc?.NormalConvention, "OpenGL", StringComparison.OrdinalIgnoreCase));

        string? rough = FindMap("Roughness", "Roughness.png", "Roughness.jpg");
        string? ao = FindMap("AmbientOcclusion", "AmbientOcclusion.png", "AO.png", "AmbientOcclusion.jpg");
        string? height = FindMap("Height", "Height.png", "Displacement.png", "Height.jpg");
        string? metal = FindMap("Metallic", "Metallic.png", "Metallic.jpg");
        string? emissive = FindMap("Emissive", "Emissive.png", "Emissive.jpg");
        string? clearCoat = FindMap("ClearCoat", "ClearCoat.png");
        string? clearCoatRough = FindMap("ClearCoatRoughness", "ClearCoatRoughness.png");

        if (bc is null && normalPath is null && rough is null && metal is null && ao is null && emissive is null)
            return null;

        string id = !string.IsNullOrWhiteSpace(explicitMaterialId)
            ? explicitMaterialId
            : (doc?.Id ?? Path.GetFullPath(materialDirectory));

        return new ObjectPbrTextureSet(
            MaterialId: id,
            BaseColorPath: bc,
            NormalPath: normalPath,
            RoughnessPath: rough,
            AoPath: ao,
            HeightPath: height,
            MetallicPath: metal,
            EmissivePath: emissive,
            ClearCoatPath: clearCoat,
            ClearCoatRoughnessPath: clearCoatRough,
            NormalIsOpenGL: isOpenGl,
            TextureResolution: ParseResolutionPixels(doc?.Resolution));
    }

    private static int ParseResolutionPixels(string? resolution) => resolution?.Trim().ToUpperInvariant() switch
    {
        "1K" => 1024,
        "2K" => 2048,
        "4K" => 4096,
        _ => 0
    };
}
