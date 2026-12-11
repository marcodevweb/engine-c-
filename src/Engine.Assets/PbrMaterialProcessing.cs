using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Engine.Core;

namespace Engine.Assets;

/// <summary>Idempotently upgrades already-installed materials using a hash/version cache.</summary>
public static class PbrMaterialProcessing
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly string[] DerivedNames = ["MesoModulation.png", "RegionalModulation.png", "MacroModulation.png", "MesoNormal.png", "MaterialStatistics.json"];

    public static PbrMaterialAssetDocument? EnsureInstalledMaterialProcessed(string materialDirectory)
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
        var texturesDirectory = Path.Combine(materialDirectory, "Textures");
        var texturePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in document.Textures)
        {
            string path = Path.GetFullPath(Path.Combine(materialDirectory, pair.Value.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(path)) texturePaths[pair.Key] = path;
        }
        if (!texturePaths.ContainsKey("BaseColor") && File.Exists(Path.Combine(texturesDirectory, "BaseColor.png")))
            texturePaths["BaseColor"] = Path.Combine(texturesDirectory, "BaseColor.png");
        if (!texturePaths.ContainsKey("Height") && File.Exists(Path.Combine(texturesDirectory, "Height.png")))
            texturePaths["Height"] = Path.Combine(texturesDirectory, "Height.png");

        var physicalKnown = document.Statistics?.PhysicalSizeKnown == true || document.Derived?.PhysicalScaleKnown == true;
        float physicalSize = physicalKnown
            ? Math.Max(document.Statistics?.PhysicalSizeMeters ?? document.Derived?.PhysicalScaleMeters ?? 0f, 0f)
            : 0f;
        string normalConvention = string.IsNullOrWhiteSpace(document.NormalConvention) ? "DirectX" : document.NormalConvention;
        var stats = PbrMaterialAnalyzer.Analyze(texturePaths, normalConvention, physicalSize, physicalKnown);
        string cacheKey = BuildCacheKey(stats);
        string cacheDirectory = Path.Combine(EnginePaths.RootDirectory, "AssetStore", "Cache", "PbrMaterialProcessing", cacheKey);
        string derivedDirectory = Path.Combine(texturesDirectory, "Derived");

        bool alreadyCurrent = document.Derived?.ProcessingVersion == PbrMaterialSynthesis.ProcessingVersion &&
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
        if (DerivedNames.All(name => File.Exists(Path.Combine(cacheDirectory, name))) &&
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
            derived = BuildMetadata(derivedDirectory, document, profile, physicalKnown, physicalSize);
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

    private static string BuildCacheKey(PbrMaterialStatistics statistics)
    {
        string identity = $"pbr-processing:{PbrMaterialSynthesis.ProcessingVersion}|" +
            string.Join('|', statistics.SourceHashes.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => $"{x.Key}:{x.Value}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    private static PbrMaterialDerivedMetadata BuildMetadata(
        string derivedDirectory,
        PbrMaterialAssetDocument document,
        PbrMaterialProfile profile,
        bool physicalKnown,
        float physicalSize)
    {
        var metadata = new PbrMaterialDerivedMetadata
        {
            ProcessingVersion = PbrMaterialSynthesis.ProcessingVersion,
            Category = document.MaterialCategory,
            Workflow = document.PbrWorkflow,
            NormalConvention = document.NormalConvention,
            Tileable = document.IsTileable,
            PreserveUvOrientation = document.PreserveUvOrientation,
            PhysicalScaleKnown = physicalKnown,
            PhysicalScaleMeters = physicalKnown ? physicalSize : 0f,
            Provenance = "procedural_approximation"
        };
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
}
