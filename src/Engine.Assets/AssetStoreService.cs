using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using Engine.Core;

namespace Engine.Assets;

/// <summary>
/// Manages the central engine Asset Store library, real ZIP package inspection/import,
/// PBR sphere thumbnail & 8-shot gallery generation, and atomic installation into active projects.
/// </summary>
public sealed class AssetStoreService
{
    public const string DefaultDownloadsZipPath = @"C:\Users\Cliente Xpert\Downloads\Ground079S_4K-JPG (1).zip";
    public const string Ground079sId = "material.ground079s";
    public static readonly (string Id, string Slug, string Name, string Category, string CategoryKey, string Description, string ZipPath, string[] Tags)[] LocalLandscapeMaterials =
    [
        ("material.ground085", "ground085", "Terra — Ground085", "Materiais PBR / Superfícies / Terra", "soil", "Superfície PBR Ground085 importada do pacote local 4K. Mapas originais preservados.", Path.Combine(EnginePaths.RootDirectory, "Assets", "AutoLandscape", "SourcePackages", "Ground085", "Ground085_4K-JPG.zip"), ["Terra", "Solo", "Ground085", "PBR", "Terrain"]),
        ("material.ground037", "ground037", "TerraFina", "Materiais PBR / Superfícies / Terra", "soil", "Superfície PBR Ground037 4K. A versão anterior 2K é atualizada a partir do pacote local, preservando o ID do asset.", Path.Combine(EnginePaths.RootDirectory, "Assets", "AutoLandscape", "SourcePackages", "Ground037", "Ground037_4K-JPG.zip"), ["Terra", "Solo", "Ground037", "PBR", "Terrain"]),
        ("material.rock060", "rock060", "Rocha", "Materiais PBR / Superfícies / Rocha", "rock", "Superfície PBR Rock060 4K, categoria Rocha.", Path.Combine(EnginePaths.RootDirectory, "Assets", "AutoLandscape", "SourcePackages", "Rock060", "Rock060_4K-JPG (1).zip"), ["Rocha", "Rock060", "PBR", "Terrain"])
    ];
    private const long MaxExtractEntryBytes = 256L * 1024L * 1024L;
    private const long MaxTotalExtractBytes = 1024L * 1024L * 1024L;
    private static readonly object PreviewGenerationLock = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public string StoreRootDirectory { get; }
    public string CatalogPath => Path.Combine(StoreRootDirectory, "Catalog", "catalog.json");
    public string PackagesDirectory => Path.Combine(StoreRootDirectory, "Packages");
    public string MetadataDirectory => Path.Combine(StoreRootDirectory, "Metadata");
    public string ThumbnailsDirectory => Path.Combine(StoreRootDirectory, "Thumbnails");
    public string PreviewsDirectory => Path.Combine(StoreRootDirectory, "Previews");
    public string CacheDirectory => Path.Combine(StoreRootDirectory, "Cache");
    public string DatabaseDirectory => Path.Combine(StoreRootDirectory, "Database");

    private AssetStoreCatalog _catalog = new();
    private readonly bool _importLocalLandscapePackages;

    public AssetStoreService(string? customRoot = null)
    {
        StoreRootDirectory = customRoot ?? Path.Combine(EnginePaths.RootDirectory, "AssetStore");
        _importLocalLandscapePackages = string.Equals(Path.GetFullPath(StoreRootDirectory), Path.GetFullPath(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase);
        EnsureDirectories();
        LoadOrInitializeCatalog();
    }

    private void EnsureDirectories()
    {
        Directory.CreateDirectory(Path.Combine(StoreRootDirectory, "Catalog"));
        Directory.CreateDirectory(PackagesDirectory);
        Directory.CreateDirectory(MetadataDirectory);
        Directory.CreateDirectory(ThumbnailsDirectory);
        Directory.CreateDirectory(PreviewsDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(DatabaseDirectory);
    }

    public void LoadOrInitializeCatalog()
    {
        if (File.Exists(CatalogPath))
        {
            try
            {
                var json = File.ReadAllText(CatalogPath);
                var loaded = JsonSerializer.Deserialize<AssetStoreCatalog>(json, JsonOpts);
                if (loaded is not null)
                {
                    _catalog = loaded;
                }
            }
            catch (Exception ex)
            {
                EngineLogger.Error("AssetStore", "Falha ao ler catalog.json", ex);
            }
        }

        // Ensure Ground079S ("Terra") is imported into the central library if present in Downloads or Packages
        var centralZip = Path.Combine(PackagesDirectory, "ground079s", "package.zip");
        if (!File.Exists(centralZip) && File.Exists(DefaultDownloadsZipPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(centralZip)!);
            // Atomic, concurrency-safe copy: write to a unique temp file, then move into place.
            var tmpZip = centralZip + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(DefaultDownloadsZipPath, tmpZip, overwrite: true);
                if (!File.Exists(centralZip))
                    File.Move(tmpZip, centralZip);
            }
            catch (IOException)
            {
                // Another instance completed the import concurrently; reuse its file.
            }
            finally
            {
                try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch (IOException) { }
            }
        }

        if (File.Exists(centralZip) && !_catalog.Assets.Any(a => a.Id == Ground079sId))
        {
            ImportGround079sFromCentralPackage(centralZip);
        }
        else if (File.Exists(centralZip))
        {
            var existing = _catalog.Assets.First(a => a.Id == Ground079sId);
            var thumbFull = Path.Combine(StoreRootDirectory, existing.ThumbnailRelativePath);
            if (!File.Exists(thumbFull) || existing.Previews.Count < 8)
            {
                ImportGround079sFromCentralPackage(centralZip);
            }
        }

        if (!_importLocalLandscapePackages) return;
        foreach (var local in LocalLandscapeMaterials)
        {
            if (!File.Exists(local.ZipPath)) continue;
            var entry = _catalog.Assets.FirstOrDefault(a => a.Id == local.Id);
            string canonicalZip = Path.Combine(PackagesDirectory, local.Slug, "package.zip");
            bool missing = entry is null || !File.Exists(canonicalZip) ||
                !File.Exists(Path.Combine(StoreRootDirectory, entry.ThumbnailRelativePath));
            bool upgradeGround037To4K = local.Id == "material.ground037" && entry is not null &&
                int.TryParse(new string(entry.Resolution.Where(char.IsDigit).ToArray()), out int currentK) && currentK < 4;
            if (upgradeGround037To4K && File.Exists(canonicalZip))
            {
                string archive = Path.Combine(CacheDirectory, "SourcePackageArchive");
                Directory.CreateDirectory(archive);
                File.Copy(canonicalZip, Path.Combine(archive, "ground037-before-4k.zip"), overwrite: true);
            }
            if (!missing && !upgradeGround037To4K) continue;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(canonicalZip)!);
                File.Copy(local.ZipPath, canonicalZip, overwrite: true);
                ImportPackageIntoLibrary(local.Id, local.Slug, local.Name, local.Category, local.CategoryKey,
                    local.Description, entry?.License ?? "Licença não especificada no arquivo; verifique a origem do pacote.",
                    Path.GetFileNameWithoutExtension(local.ZipPath) + " (Biblioteca Central)", canonicalZip,
                    compatibleWithLandscape: true, compatibleWith3D: true, local.Tags.ToList());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
            {
                EngineLogger.Warn("AssetStore", $"Não foi possível importar o material local '{local.Id}': {ex.Message}");
            }
        }
    }

    private void SaveCatalog()
    {
        _catalog.UpdatedUtc = DateTime.UtcNow;
        var tmp = CatalogPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_catalog, JsonOpts));
        File.Move(tmp, CatalogPath, overwrite: true);
    }

    public IReadOnlyList<AssetCatalogEntry> GetCatalog(string? activeProjectDirectory, bool includeVegetation=true)
    {
        foreach (var entry in _catalog.Assets)
        {
            var thumbFull = Path.Combine(StoreRootDirectory, entry.ThumbnailRelativePath);
            if (string.IsNullOrEmpty(entry.ThumbnailDataUrl) && File.Exists(thumbFull))
            {
                entry.ThumbnailDataUrl = ToDataUrl(thumbFull, "image/png");
            }

            if (!string.IsNullOrWhiteSpace(activeProjectDirectory))
            {
                var profile = PbrMaterialClassifier.GetProfile(PbrMaterialClassifier.Classify(entry.Name, entry.Description, entry.CategoryKey));
                var categoryDirectory = profile.AssetFolder;
                var matJson = Path.Combine(activeProjectDirectory, "Assets", "Materials", categoryDirectory, entry.Name, $"{entry.Name}.material.json");
                entry.IsInstalledInActiveProject = File.Exists(matJson);
                entry.InstalledProjectPath = entry.IsInstalledInActiveProject
                    ? Path.Combine("Assets", "Materials", categoryDirectory, entry.Name).Replace('\\', '/')
                    : null;
            }
            else
            {
                entry.IsInstalledInActiveProject = false;
                entry.InstalledProjectPath = null;
            }
        }
        if(!includeVegetation)return _catalog.Assets;
        var result=_catalog.Assets.ToList();
        var kit=Path.Combine(PackagesDirectory,"hercilio","package.zip");
        if(File.Exists(kit)){
            const string rel="Assets/Models/Hercilio/Hercilio.obj";
            var preview=Path.Combine(StoreRootDirectory,"Thumbnails","hercilio.png");
            bool present=activeProjectDirectory!=null&&File.Exists(Path.Combine(activeProjectDirectory,rel));
            result.Add(new AssetCatalogEntry{Id="model.hercilio",Type="Model3D",Name="Ponte Hercílio Luz · Baía",Category="Modelos 3D / Serra do Vale",CategoryKey="models",
                Tags=["Florianópolis","Ponte","Baía"],License="Original local",Source="Serra do Vale",Description="Conjunto OBJ em metros com ponte, acessos, orla e plano de água. Materiais Serra do Vale e Luz disponíveis separadamente. Ondas animadas na cena nativa.",
                CompatibleWithLandscape=false,Resolution="OBJ",Formats=["OBJ"],PackageRelativePath="Packages/hercilio/package.zip",PackageSizeBytes=new FileInfo(kit).Length,
                ThumbnailDataUrl=File.Exists(preview)?ToDataUrl(preview,"image/png"):null,IsInstalledInActiveProject=present,InstalledProjectPath=present?rel:null});
        }
        foreach(var species in Engine.Graphics.Grove.Defaults()){
            string id="flora.mega."+species.Model;
            string path=Path.Combine("Assets","Vegetation",id+".flora.json");
            string thumb=Path.Combine(AppContext.BaseDirectory,"MegaPlants",species.Model+".png");
            bool installed=activeProjectDirectory!=null && File.Exists(Path.Combine(activeProjectDirectory,path));
            result.Add(new AssetCatalogEntry{Id=id,Type="Vegetation",Name=species.Name,Category="Vegetação / "+(species.Model>=8?"Árvores":"Matos"),CategoryKey="vegetation",
                License="Consultar licença original do pacote USD",Source="MegaPlants USD",Description="Modelo USD otimizado para a ferramenta Folhagem. Três níveis de detalhe e vento.",Resolution="LOD 0–2",
                Tags=["Vegetação","Folhagem"],ThumbnailDataUrl=File.Exists(thumb)?ToDataUrl(thumb,"image/png"):null,IsInstalledInActiveProject=installed,InstalledProjectPath=installed?path:null});
        }
        return result;
    }

    public AssetCatalogEntry? GetAssetDetails(string assetId, string? activeProjectDirectory)
    {
        var entry = GetCatalog(activeProjectDirectory).FirstOrDefault(a => a.Id == assetId);
        if (entry is null) return null;

        foreach (var prev in entry.Previews)
        {
            if (string.IsNullOrEmpty(prev.DataUrl))
            {
                var pFull = Path.Combine(StoreRootDirectory, prev.RelativePath);
                if (File.Exists(pFull))
                {
                    prev.DataUrl = ToDataUrl(pFull, "image/png");
                }
            }
        }
        return entry;
    }

    public bool ToggleFavorite(string assetId)
    {
        var entry = _catalog.Assets.FirstOrDefault(a => a.Id == assetId);
        if (entry is null) return false;
        entry.IsFavorite = !entry.IsFavorite;
        SaveCatalog();
        return entry.IsFavorite;
    }

    private void ImportGround079sFromCentralPackage(string centralZipPath)
    {
        ImportPackageIntoLibrary(
            assetId: Ground079sId,
            slug: "ground079s",
            name: "Terra",
            category: "Materiais PBR / Superfícies / Solo",
            categoryKey: "soil",
            description: "Material PBR de solo natural (Ground079S) com terra compactada, grânulos orgânicos e micro-relevo. Ideal para terrenos, trilhas, estradas de terra e superfícies externas com iluminação fisicamente baseada.",
            license: "CC0 1.0 Universal (AmbientCG Ground079S)",
            sourceLabel: "Ground079S_4K-JPG (Biblioteca Central)",
            centralZipPath: centralZipPath,
            compatibleWithLandscape: true,
            compatibleWith3D: true,
            tags: new List<string> { "Terra", "Ground", "Soil", "Dirt", "Natural", "Landscape", "Terrain", "PBR" });
    }

    public AssetCatalogEntry ImportPackageFromZip(
        string assetId,
        string slug,
        string name,
        string category,
        string categoryKey,
        string description,
        string license,
        string sourceZipPath,
        bool compatibleWithLandscape,
        bool compatibleWith3D,
        IEnumerable<string> tags)
    {
        if (!File.Exists(sourceZipPath))
            throw new FileNotFoundException($"Pacote ZIP não encontrado: '{sourceZipPath}'.", sourceZipPath);

        var centralZip = Path.Combine(PackagesDirectory, slug, "package.zip");
        if (!string.Equals(Path.GetFullPath(sourceZipPath), Path.GetFullPath(centralZip), StringComparison.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(centralZip)!);
            if (!File.Exists(centralZip))
                File.Copy(sourceZipPath, centralZip, overwrite: false);
        }

        return ImportPackageIntoLibrary(
            assetId, slug, name, category, categoryKey, description, license,
            $"{Path.GetFileNameWithoutExtension(sourceZipPath)} (Biblioteca Central)",
            centralZip, compatibleWithLandscape, compatibleWith3D, tags.ToList());
    }

    private AssetCatalogEntry ImportPackageIntoLibrary(
        string assetId,
        string slug,
        string name,
        string category,
        string categoryKey,
        string description,
        string license,
        string sourceLabel,
        string centralZipPath,
        bool compatibleWithLandscape,
        bool compatibleWith3D,
        List<string> tags)
    {
        using var zip = ZipFile.OpenRead(centralZipPath);
        var maps = new Dictionary<string, AssetMapInfo>(StringComparer.OrdinalIgnoreCase);
        long totalUncompressed = 0;
        var formats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int maxW = 0, maxH = 0;

        byte[]? colorBytes = null, normalBytes = null, roughBytes = null, aoBytes = null, heightBytes = null;

        foreach (var e in zip.Entries)
        {
            if (string.IsNullOrEmpty(e.Name)) continue;
            totalUncompressed += e.Length;
            var ext = Path.GetExtension(e.Name).TrimStart('.').ToUpperInvariant();
            if (ext is "JPG" or "JPEG" or "PNG" or "TGA") formats.Add(ext);

            string? mapType = DetectMapType(e.Name);
            if (mapType is null) continue;

            using var ms = new MemoryStream();
            using (var es = e.Open()) es.CopyTo(ms);
            var bytes = ms.ToArray();

            int w = 0, h = 0;
            try
            {
                using var imgMs = new MemoryStream(bytes);
                using var img = Image.FromStream(imgMs, useEmbeddedColorManagement: false, validateImageData: false);
                w = img.Width;
                h = img.Height;
            }
            catch { }

            if (w > maxW) maxW = w;
            if (h > maxH) maxH = h;

            string colorSpace = IsSrgbMap(mapType) ? "sRGB" : "Linear";
            maps[mapType] = new AssetMapInfo
            {
                MapType = mapType,
                FileName = e.Name,
                Format = ext,
                ColorSpace = colorSpace,
                WidthPx = w,
                HeightPx = h,
                SizeBytes = e.Length,
                IsDerived = false
            };

            if (mapType == "BaseColor") colorBytes = bytes;
            else if (mapType == "NormalDX") normalBytes = bytes;
            else if (mapType == "NormalGL" && normalBytes is null) normalBytes = bytes;
            else if (mapType == "Roughness") roughBytes = bytes;
            else if (mapType == "AmbientOcclusion") aoBytes = bytes;
            else if (mapType == "Height") heightBytes = bytes;
        }

        string resLabel = maxW >= 3840 ? "4K" : maxW >= 1920 ? "2K" : "1K";
        var defaultPhys = new Dictionary<string, string>();
        if (!maps.ContainsKey("Metallic")) defaultPhys["Metallic"] = "0.0 (dielétrico padrão)";
        if (!maps.ContainsKey("Opacity")) defaultPhys["Opacity"] = "1.0 (opaco)";

        var thumbRel = Path.Combine("Thumbnails", $"{slug}.png").Replace('\\', '/');
        var thumbFull = Path.Combine(StoreRootDirectory, thumbRel);
        var prevDir = Path.Combine(PreviewsDirectory, slug);
        Directory.CreateDirectory(prevDir);

        var previews = GenerateGalleryAndSphereThumbnail(
            colorBytes, normalBytes, roughBytes, aoBytes, heightBytes,
            thumbFull, prevDir);
        string packageSlug = Path.GetFileName(Path.GetDirectoryName(centralZipPath)) ?? "material";
        foreach (var preview in previews)
            preview.RelativePath = preview.RelativePath.Replace("ground079s", packageSlug, StringComparison.OrdinalIgnoreCase);

        var entry = new AssetCatalogEntry
        {
            Id = assetId,
            Name = name,
            Type = "PBRMaterial",
            Category = category,
            CategoryKey = categoryKey,
            Description = description,
            Version = "1.0.0",
            Resolution = resLabel,
            WidthPx = maxW,
            HeightPx = maxH,
            PackageSizeBytes = new FileInfo(centralZipPath).Length,
            InstalledSizeBytes = totalUncompressed,
            License = license,
            Source = sourceLabel,
            ImportedUtc = DateTime.UtcNow,
            CompatibleWithLandscape = compatibleWithLandscape,
            CompatibleWith3DObjects = compatibleWith3D,
            PackageRelativePath = Path.Combine("Packages", slug, "package.zip").Replace('\\', '/'),
            MetadataRelativePath = Path.Combine("Metadata", $"{slug}.json").Replace('\\', '/'),
            ThumbnailRelativePath = thumbRel,
            Previews = previews,
            Maps = maps,
            Formats = formats.OrderBy(f => f).ToList(),
            Tags = tags,
            AvailableResolutions = maxW >= 3840 ? new List<string> { "1K", "2K", "4K" } : new List<string> { "1K", "2K" },
            DefaultPhysicalValues = defaultPhys
        };

        var metaFull = Path.Combine(StoreRootDirectory, entry.MetadataRelativePath);
        File.WriteAllText(metaFull, JsonSerializer.Serialize(entry, JsonOpts));

        _catalog.Assets.RemoveAll(a => a.Id == assetId);
        _catalog.Assets.Add(entry);
        SaveCatalog();
        return entry;
    }

    private static string? DetectMapType(string fileName)
    {
        var n = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
        if (n.Contains("clearcoatroughness") || n.Contains("coatroughness")) return "ClearCoatRoughness";
        if (n.Contains("clearcoat") || n.Contains("coatweight")) return "ClearCoat";
        if (n.Contains("normaldx")) return "NormalDX";
        if (n.Contains("normalgl")) return "NormalGL";
        if (n.Contains("normal")) return "NormalDX";
        if (n.Contains("basecolor") || n.Contains("albedo") || n.Contains("diffuse") || n.EndsWith("color", StringComparison.Ordinal)) return "BaseColor";
        if (n.Contains("ambientocclusion") || n.Contains("occlusion") || n.EndsWith("ao", StringComparison.Ordinal)) return "AmbientOcclusion";
        if (n.Contains("roughness")) return "Roughness";
        if (n.Contains("metallic") || n.Contains("metalness")) return "Metallic";
        if (n.Contains("displacement") || n.Contains("height") || n.Contains("bump")) return "Height";
        if (n.Contains("emissive") || n.Contains("emission") || n.Contains("glow")) return "Emissive";
        if (n.Contains("opacity") || n.Contains("transparency") || n.EndsWith("alpha", StringComparison.Ordinal)) return "Opacity";
        if (n.Contains("anisotropy")) return "Anisotropy";
        if (n.Contains("transmission")) return "Transmission";
        if (n.Contains("subsurface") || n.Contains("thickness")) return "Thickness";
        if (n.Contains("glossiness") || n.Contains("gloss")) return "Glossiness";
        if (n.Contains("specular")) return "Specular";
        return null;
    }

    private static bool IsSrgbMap(string mapType) =>
        mapType is "BaseColor" or "Emissive" or "Specular";

    /// <summary>
    /// Renders a real PBR-lit sphere thumbnail + 8 gallery previews directly from the package's real texture maps.
    /// </summary>
    private List<AssetPreviewItem> GenerateGalleryAndSphereThumbnail(
        byte[]? colorBytes,
        byte[]? normalBytes,
        byte[]? roughBytes,
        byte[]? aoBytes,
        byte[]? heightBytes,
        string thumbOutPath,
        string prevDir)
    {
        // Controllers created by parallel tests can share the process-wide AssetStore root.
        // Protect the fixed preview filenames from concurrent writers in this process.
        lock (PreviewGenerationLock)
        {
            return GenerateGalleryAndSphereThumbnailCore(colorBytes, normalBytes, roughBytes, aoBytes, heightBytes, thumbOutPath, prevDir);
        }
    }

    private List<AssetPreviewItem> GenerateGalleryAndSphereThumbnailCore(
        byte[]? colorBytes,
        byte[]? normalBytes,
        byte[]? roughBytes,
        byte[]? aoBytes,
        byte[]? heightBytes,
        string thumbOutPath,
        string prevDir)
    {
        using var bmpColor = LoadSampleBitmap(colorBytes, 512);
        using var bmpNormal = LoadSampleBitmap(normalBytes, 512);
        using var bmpRough = LoadSampleBitmap(roughBytes, 512);
        using var bmpAo = LoadSampleBitmap(aoBytes, 512);
        using var bmpHeight = LoadSampleBitmap(heightBytes, 512);

        // 1. Esfera PBR (Thumbnail + Galeria 1)
        var spherePath = Path.Combine(prevDir, "01_esfera_pbr.png");
        RenderPbrSphere(bmpColor, bmpNormal, bmpRough, bmpAo, thumbOutPath, 384);
        File.Copy(thumbOutPath, spherePath, overwrite: true);

        // 2. Plano horizontal
        var flatPath = Path.Combine(prevDir, "02_plano_horizontal.png");
        RenderTexturedPlane(bmpColor, bmpNormal, bmpRough, bmpAo, flatPath, 512, 320, tilt: 0f, zoom: 1.0f);

        // 3. Plano inclinado
        var tiltedPath = Path.Combine(prevDir, "03_plano_inclinado.png");
        RenderTexturedPlane(bmpColor, bmpNormal, bmpRough, bmpAo, tiltedPath, 512, 320, tilt: 0.45f, zoom: 1.0f);

        // 4. Superfície de terreno
        var terrainPath = Path.Combine(prevDir, "04_superficie_terreno.png");
        RenderTexturedPlane(bmpColor, bmpNormal, bmpRough, bmpAo, terrainPath, 512, 320, tilt: 0.30f, zoom: 1.6f);

        // 5. Close-up de detalhes
        var closePath = Path.Combine(prevDir, "05_closeup_detalhes.png");
        RenderTexturedPlane(bmpColor, bmpNormal, bmpRough, bmpAo, closePath, 512, 320, tilt: 0f, zoom: 0.45f);

        // 6-8: Mapas individuais reais (Normal, Roughness, Height)
        var normPrev = Path.Combine(prevDir, "06_normal_map.png");
        SavePreviewCopy(bmpNormal, normPrev, 384);

        var roughPrev = Path.Combine(prevDir, "07_roughness_map.png");
        SavePreviewCopy(bmpRough, roughPrev, 384);

        var heightPrev = Path.Combine(prevDir, "08_height_map.png");
        SavePreviewCopy(bmpHeight, heightPrev, 384);

        return new List<AssetPreviewItem>
        {
            new() { Id = "sphere", Title = "Esfera PBR", Kind = "pbr", RelativePath = "Previews/ground079s/01_esfera_pbr.png" },
            new() { Id = "plane", Title = "Plano Horizontal", Kind = "pbr", RelativePath = "Previews/ground079s/02_plano_horizontal.png" },
            new() { Id = "tilted", Title = "Plano Inclinado", Kind = "pbr", RelativePath = "Previews/ground079s/03_plano_inclinado.png" },
            new() { Id = "terrain", Title = "Superfície de Terreno", Kind = "pbr", RelativePath = "Previews/ground079s/04_superficie_terreno.png" },
            new() { Id = "closeup", Title = "Close-up Detalhes", Kind = "pbr", RelativePath = "Previews/ground079s/05_closeup_detalhes.png" },
            new() { Id = "normal", Title = "Normal Map", Kind = "map", RelativePath = "Previews/ground079s/06_normal_map.png" },
            new() { Id = "roughness", Title = "Roughness Map", Kind = "map", RelativePath = "Previews/ground079s/07_roughness_map.png" },
            new() { Id = "height", Title = "Height / Displacement", Kind = "map", RelativePath = "Previews/ground079s/08_height_map.png" }
        };
    }

    private static Bitmap LoadSampleBitmap(byte[]? bytes, int size)
    {
        if (bytes is null || bytes.Length == 0)
        {
            var fallback = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = System.Drawing.Graphics.FromImage(fallback);
            g.Clear(Color.FromArgb(128, 128, 128));
            return fallback;
        }
        using var ms = new MemoryStream(bytes);
        using var src = new Bitmap(ms);
        var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var gr = System.Drawing.Graphics.FromImage(dst);
        gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
        gr.DrawImage(src, 0, 0, size, size);
        return dst;
    }

    private static void SavePreviewCopy(Bitmap src, string outPath, int size)
    {
        using var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var gr = System.Drawing.Graphics.FromImage(dst);
        gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
        gr.DrawImage(src, 0, 0, size, size);
        dst.Save(outPath, ImageFormat.Png);
    }

    private static unsafe void RenderPbrSphere(
        Bitmap colorMap,
        Bitmap normalMap,
        Bitmap roughMap,
        Bitmap aoMap,
        string outPath,
        int size)
    {
        using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var cData = colorMap.LockBits(new Rectangle(0, 0, colorMap.Width, colorMap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var nData = normalMap.LockBits(new Rectangle(0, 0, normalMap.Width, normalMap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var rData = roughMap.LockBits(new Rectangle(0, 0, roughMap.Width, roughMap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var aData = aoMap.LockBits(new Rectangle(0, 0, aoMap.Width, aoMap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var outData = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

        try
        {
            int mw = colorMap.Width, mh = colorMap.Height;
            var lightDir = Vector3.Normalize(new Vector3(0.58f, 0.72f, 0.38f));
            var rimDir = Vector3.Normalize(new Vector3(-0.7f, 0.35f, -0.55f));
            byte* pOut = (byte*)outData.Scan0;
            byte* pC = (byte*)cData.Scan0;
            byte* pN = (byte*)nData.Scan0;
            byte* pR = (byte*)rData.Scan0;
            byte* pA = (byte*)aData.Scan0;

            for (int py = 0; py < size; py++)
            {
                float ny = 1f - 2f * (py + 0.5f) / size;
                for (int px = 0; px < size; px++)
                {
                    float nx = 2f * (px + 0.5f) / size - 1f;
                    float r2 = nx * nx + ny * ny;
                    int oIdx = py * outData.Stride + px * 4;

                    if (r2 > 0.86f * 0.86f)
                    {
                        // Soft studio shadow underneath sphere
                        float shadow = MathF.Exp(-((nx * 1.1f) * (nx * 1.1f) + ((ny + 0.85f) * 3.5f) * ((ny + 0.85f) * 3.5f)) * 4f);
                        byte bg = (byte)Math.Clamp(22 - shadow * 12, 8, 28);
                        pOut[oIdx] = (byte)(bg + 4);
                        pOut[oIdx + 1] = bg;
                        pOut[oIdx + 2] = (byte)(bg - 2);
                        pOut[oIdx + 3] = 255;
                        continue;
                    }

                    float rad = 0.86f;
                    float sx = nx / rad;
                    float sy = ny / rad;
                    float sz = MathF.Sqrt(MathF.Max(0f, 1f - sx * sx - sy * sy));

                    var N = new Vector3(sx, sy, sz);
                    float u = (MathF.Atan2(sx, sz) / (2f * MathF.PI) + 0.5f) * 2.0f;
                    float v = (0.5f - MathF.Asin(Math.Clamp(sy, -1f, 1f)) / MathF.PI) * 2.0f;
                    int tx = ((int)(u * mw) % mw + mw) % mw;
                    int ty = ((int)(v * mh) % mh + mh) % mh;
                    int mIdx = ty * cData.Stride + tx * 4;

                    float bcR = MathF.Pow(pC[mIdx + 2] / 255f, 2.2f);
                    float bcG = MathF.Pow(pC[mIdx + 1] / 255f, 2.2f);
                    float bcB = MathF.Pow(pC[mIdx] / 255f, 2.2f);

                    float tnx = pN[mIdx + 2] / 255f * 2f - 1f;
                    float tny = -(pN[mIdx + 1] / 255f * 2f - 1f);
                    float tnz = pN[mIdx] / 255f * 2f - 1f;

                    var up = MathF.Abs(N.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX;
                    var T = Vector3.Normalize(Vector3.Cross(up, N));
                    var B = Vector3.Cross(N, T);
                    var worldN = Vector3.Normalize(T * tnx + B * tny + N * MathF.Max(tnz, 0.25f));

                    float rough = Math.Clamp(pR[mIdx + 1] / 255f, 0.08f, 1f);
                    float ao = Math.Clamp(pA[mIdx + 1] / 255f, 0.2f, 1f);

                    float ndotl = MathF.Max(Vector3.Dot(worldN, lightDir), 0f);
                    float rim = MathF.Max(Vector3.Dot(worldN, rimDir), 0f) * 0.22f;
                    var V = Vector3.UnitZ;
                    var H = Vector3.Normalize(lightDir + V);
                    float specPow = MathF.Pow(MathF.Max(Vector3.Dot(worldN, H), 0f), MathF.Max(2f, (1f - rough) * 64f)) * (1f - rough) * 0.18f;

                    float lit = (0.14f + ndotl * 1.15f + rim) * ao;
                    float outR = MathF.Pow(Math.Clamp(bcR * lit + specPow, 0f, 1f), 1f / 2.2f);
                    float outG = MathF.Pow(Math.Clamp(bcG * lit + specPow, 0f, 1f), 1f / 2.2f);
                    float outB = MathF.Pow(Math.Clamp(bcB * lit + specPow, 0f, 1f), 1f / 2.2f);

                    pOut[oIdx] = (byte)(outB * 255f);
                    pOut[oIdx + 1] = (byte)(outG * 255f);
                    pOut[oIdx + 2] = (byte)(outR * 255f);
                    pOut[oIdx + 3] = 255;
                }
            }
        }
        finally
        {
            colorMap.UnlockBits(cData);
            normalMap.UnlockBits(nData);
            roughMap.UnlockBits(rData);
            aoMap.UnlockBits(aData);
            bmp.UnlockBits(outData);
        }

        bmp.Save(outPath, ImageFormat.Png);
    }

    private static unsafe void RenderTexturedPlane(
        Bitmap colorMap,
        Bitmap normalMap,
        Bitmap roughMap,
        Bitmap aoMap,
        string outPath,
        int w,
        int h,
        float tilt,
        float zoom)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var cData = colorMap.LockBits(new Rectangle(0, 0, colorMap.Width, colorMap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var nData = normalMap.LockBits(new Rectangle(0, 0, normalMap.Width, normalMap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var aData = aoMap.LockBits(new Rectangle(0, 0, aoMap.Width, aoMap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var outData = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

        try
        {
            int mw = colorMap.Width, mh = colorMap.Height;
            var lightDir = Vector3.Normalize(new Vector3(0.45f, 0.78f, 0.42f));
            byte* pOut = (byte*)outData.Scan0;
            byte* pC = (byte*)cData.Scan0;
            byte* pN = (byte*)nData.Scan0;
            byte* pA = (byte*)aData.Scan0;

            for (int py = 0; py < h; py++)
            {
                float vNorm = (float)py / h;
                float persp = 1f + tilt * (1f - vNorm) * 1.4f;
                for (int px = 0; px < w; px++)
                {
                    float uNorm = ((float)px / w - 0.5f) * persp + 0.5f;
                    int tx = ((int)(uNorm * zoom * mw) % mw + mw) % mw;
                    int ty = ((int)(vNorm * zoom * mh) % mh + mh) % mh;
                    int mIdx = ty * cData.Stride + tx * 4;
                    int oIdx = py * outData.Stride + px * 4;

                    float bcR = MathF.Pow(pC[mIdx + 2] / 255f, 2.2f);
                    float bcG = MathF.Pow(pC[mIdx + 1] / 255f, 2.2f);
                    float bcB = MathF.Pow(pC[mIdx] / 255f, 2.2f);

                    float tnx = pN[mIdx + 2] / 255f * 2f - 1f;
                    float tnz = -(pN[mIdx + 1] / 255f * 2f - 1f);
                    float tny = MathF.Max(pN[mIdx] / 255f * 2f - 1f, 0.25f);
                    var worldN = Vector3.Normalize(new Vector3(tnx, tny, tnz));
                    float ao = Math.Clamp(pA[mIdx + 1] / 255f, 0.25f, 1f);
                    float lit = (0.18f + MathF.Max(Vector3.Dot(worldN, lightDir), 0f) * 1.05f) * ao;

                    pOut[oIdx] = (byte)(MathF.Pow(Math.Clamp(bcB * lit, 0f, 1f), 1f / 2.2f) * 255f);
                    pOut[oIdx + 1] = (byte)(MathF.Pow(Math.Clamp(bcG * lit, 0f, 1f), 1f / 2.2f) * 255f);
                    pOut[oIdx + 2] = (byte)(MathF.Pow(Math.Clamp(bcR * lit, 0f, 1f), 1f / 2.2f) * 255f);
                    pOut[oIdx + 3] = 255;
                }
            }
        }
        finally
        {
            colorMap.UnlockBits(cData);
            normalMap.UnlockBits(nData);
            aoMap.UnlockBits(aData);
            bmp.UnlockBits(outData);
        }
        bmp.Save(outPath, ImageFormat.Png);
    }

    public async Task<AssetInstallProgress> InstallToProjectAsync(
        string assetId,
        string projectDirectory,
        string targetResolution,
        Action<AssetInstallProgress> onProgress,
        CancellationToken cancellationToken)
    {
        if(assetId=="model.hercilio"){
            if(!Directory.Exists(projectDirectory))throw new InvalidOperationException("Abra um projeto.");
            var dir=Path.Combine(projectDirectory,"Assets","Models","Hercilio");
            Directory.CreateDirectory(dir);
            using var archive=System.IO.Compression.ZipFile.OpenRead(Path.Combine(PackagesDirectory,"hercilio","package.zip"));
            var obj=archive.GetEntry("Hercilio.obj")??throw new InvalidDataException();
            System.IO.Compression.ZipFileExtensions.ExtractToFile(obj,Path.Combine(dir,"Hercilio.obj"),true);
            var done=new AssetInstallProgress{AssetId=assetId,Completed=true,InstalledDirectory=dir,Stage="Instalado",Progress01=1};
            onProgress(done);return done;
        }
        if(Engine.Graphics.Grove.Defaults().FirstOrDefault(s=>"flora.mega."+s.Model==assetId) is {} species){
            if(!Directory.Exists(projectDirectory))throw new InvalidOperationException("Abra um projeto.");
            var folder=Path.Combine(projectDirectory,"Assets","Vegetation");
            Directory.CreateDirectory(folder);
            for(int lod=0;lod<3;lod++)File.Copy(Engine.Graphics.Botany.FilePath(species.Model,lod),Path.Combine(folder,assetId+"-"+lod+".bin"),true);
            await File.WriteAllTextAsync(Path.Combine(folder,assetId+".flora.json"),JsonSerializer.Serialize(species,JsonOpts),cancellationToken);
            var installed=new AssetInstallProgress{AssetId=assetId,Completed=true,InstalledDirectory=folder,Stage="Instalado",Progress01=1};
            onProgress(installed);return installed;
        }
        var entry = _catalog.Assets.FirstOrDefault(a => a.Id == assetId)
            ?? throw new InvalidOperationException($"Recurso '{assetId}' não encontrado na Asset Store.");

        if (string.IsNullOrWhiteSpace(projectDirectory) || !Directory.Exists(projectDirectory))
            throw new InvalidOperationException("Nenhum projeto ativo válido para instalação.");

        var zipPath = Path.Combine(StoreRootDirectory, entry.PackageRelativePath);
        if (!File.Exists(zipPath))
            throw new FileNotFoundException("Pacote central não encontrado.", zipPath);

        var drive = new DriveInfo(Path.GetPathRoot(projectDirectory)!);
        if (drive.AvailableFreeSpace < entry.InstalledSizeBytes + 64L * 1024L * 1024L)
            throw new IOException("Espaço em disco insuficiente para instalar o material.");

        int targetPx = targetResolution.ToUpperInvariant() switch
        {
            "1K" => 1024,
            "2K" => 2048,
            _ => 4096
        };
        bool isDerived = targetPx < entry.WidthPx;

        var materialCategory = PbrMaterialClassifier.Classify(entry.Name, entry.Description, entry.CategoryKey);
        var materialProfile = PbrMaterialClassifier.GetProfile(materialCategory);
        var materialCategoryDirectory = materialProfile.AssetFolder;
        bool fullSampling = entry.DefaultPhysicalValues.GetValueOrDefault("Sampling") == "FullStochastic";
        var materialRoot = Path.Combine(projectDirectory, "Assets", "Materials", materialCategoryDirectory);
        var destDir = Path.Combine(materialRoot, entry.Name);
        var tempDir = Path.Combine(materialRoot, $".tmp_{entry.Name}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(materialRoot);
        var texturesDir = Path.Combine(tempDir, "Textures");
        Directory.CreateDirectory(texturesDir);

        void Report(string stage, float p01) => onProgress(new AssetInstallProgress
        {
            AssetId = assetId,
            Stage = stage,
            Progress01 = p01
        });

        try
        {
            Report("Preparando", 0.08f);
            await Task.Delay(60, cancellationToken);

            Report("Extraindo arquivos", 0.25f);
            var extractedMaps = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                long runningTotal = 0;
                foreach (var zEntry in zip.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (string.IsNullOrEmpty(zEntry.Name)) continue;

                    // Zip Slip & size protection
                    var safeName = Path.GetFileName(zEntry.FullName);
                    if (string.IsNullOrEmpty(safeName) || zEntry.FullName.Contains(".."))
                        throw new InvalidDataException($"Caminho inválido no pacote: {zEntry.FullName}");
                    if (zEntry.Length > MaxExtractEntryBytes || (runningTotal += zEntry.Length) > MaxTotalExtractBytes)
                        throw new InvalidDataException("Pacote excede o limite de segurança de extração.");

                    var mapType = DetectMapType(safeName);
                    if (mapType is null) continue;

                    using var ms = new MemoryStream();
                    using (var es = zEntry.Open()) es.CopyTo(ms);
                    extractedMaps[mapType] = ms.ToArray();
                }
            }

            Report("Processando texturas", 0.55f);
            var installedTextures = new Dictionary<string, string>();
            string[] orderedKeys =
            {
                "BaseColor", "NormalDX", "Roughness", "Metallic", "AmbientOcclusion", "Height",
                "Emissive", "Opacity", "ClearCoat", "ClearCoatRoughness", "Anisotropy",
                "Transmission", "Thickness", "Glossiness", "Specular"
            };
            int doneCount = 0;

            foreach (var key in orderedKeys)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!extractedMaps.TryGetValue(key, out var rawBytes))
                {
                    if (key == "NormalDX" && extractedMaps.TryGetValue("NormalGL", out rawBytes))
                    {
                        // Convert NormalGL -> NormalDX by flipping green channel
                        rawBytes = ConvertNormalGlToDx(rawBytes, targetPx);
                    }
                    else
                    {
                        continue;
                    }
                }
                else
                {
                    rawBytes = ResizeTextureIfNeeded(rawBytes, targetPx);
                }

                string outName = key switch
                {
                    "BaseColor" => "BaseColor.png",
                    "NormalDX" => "Normal.png",
                    "Roughness" => "Roughness.png",
                    "Metallic" => "Metallic.png",
                    "AmbientOcclusion" => "AmbientOcclusion.png",
                    "Height" => "Height.png",
                    "Emissive" => "Emissive.png",
                    "Opacity" => "Opacity.png",
                    "ClearCoat" => "ClearCoat.png",
                    "ClearCoatRoughness" => "ClearCoatRoughness.png",
                    "Anisotropy" => "Anisotropy.png",
                    "Transmission" => "Transmission.png",
                    "Thickness" => "Thickness.png",
                    "Glossiness" => "Glossiness.png",
                    "Specular" => "Specular.png",
                    _ => $"{key}.png"
                };

                var outFull = Path.Combine(texturesDir, outName);
                await File.WriteAllBytesAsync(outFull, rawBytes, cancellationToken);
                installedTextures[key] = $"Textures/{outName}";
                doneCount++;
                Report("Processando texturas", 0.55f + (doneCount / (float)orderedKeys.Length) * 0.20f);
            }

            Report("Gerando mipmaps", 0.80f);
            await Task.Delay(50, cancellationToken);

            // Derive measured material statistics and low-amplitude helper maps from
            // the imported source maps. The originals stay untouched in Textures/.
            var installedTexturePaths = installedTextures.ToDictionary(
                pair => pair.Key,
                pair => Path.Combine(tempDir, pair.Value.Replace('/', Path.DirectorySeparatorChar)),
                StringComparer.OrdinalIgnoreCase);
            var materialStats = PbrMaterialAnalyzer.Analyze(installedTexturePaths, "DirectX");
            string processingKey = BuildPbrProcessingCacheKey(materialStats, materialCategory.ToString());
            string processingCache = Path.Combine(CacheDirectory, "PbrMaterialProcessing", processingKey);
            string derivedDirectory = Path.Combine(texturesDir, "Derived");
            string[] derivedFileNames = ["MesoModulation.png", "RegionalModulation.png", "MacroModulation.png", "MesoNormal.png", "MaterialStatistics.json"];
            PbrMaterialDerivedMetadata derivedMetadata;
            if (derivedFileNames.All(name => File.Exists(Path.Combine(processingCache, name))))
            {
                Directory.CreateDirectory(derivedDirectory);
                foreach (string name in derivedFileNames)
                    File.Copy(Path.Combine(processingCache, name), Path.Combine(derivedDirectory, name), overwrite: true);
                var cachedStats = JsonSerializer.Deserialize<PbrMaterialStatistics>(
                    await File.ReadAllTextAsync(Path.Combine(derivedDirectory, "MaterialStatistics.json"), cancellationToken), JsonOpts);
                if (cachedStats is not null)
                {
                    cachedStats.SourceHashes = materialStats.SourceHashes;
                    materialStats = cachedStats;
                }
                derivedMetadata = BuildDerivedMetadata(derivedDirectory, materialCategory.ToString(), materialProfile,
                    "DirectX", physicalScaleMeters: 0f, physicalScaleKnown: false);
            }
            else
            {
                derivedMetadata = PbrMaterialSynthesis.Generate(
                    derivedDirectory,
                    installedTexturePaths.GetValueOrDefault("BaseColor"),
                    installedTexturePaths.GetValueOrDefault("Height"),
                    materialStats,
                    materialCategory.ToString(),
                    "DirectX",
                    materialProfile.Tileable,
                    materialProfile.PreserveUvOrientation,
                    physicalScaleMeters: 0f,
                    physicalScaleKnown: false,
                    cancellationToken);
                Directory.CreateDirectory(processingCache);
                foreach (string name in derivedFileNames)
                    File.Copy(Path.Combine(derivedDirectory, name), Path.Combine(processingCache, name), overwrite: true);
            }

            Report("Criando material", 0.88f);
            var matDoc = new PbrMaterialAssetDocument
            {
                SchemaVersion = PbrMaterialDocumentMigration.CurrentSchemaVersion,
                Id = entry.Id,
                Name = entry.Name,
                Version = entry.Version,
                Resolution = targetResolution.ToUpperInvariant(),
                IsDerivedResolution = isDerived,
                MaterialCategory = materialCategory.ToString(),
                PbrWorkflow = installedTextures.ContainsKey("Glossiness") ? "SpecularGlossiness" : "MetallicRoughness",
                IsTileable = materialProfile.Tileable,
                PreserveUvOrientation = materialProfile.PreserveUvOrientation,
                NormalConvention = "DirectX",
                Textures = installedTextures,
                Statistics = materialStats,
                Derived = derivedMetadata,
                Tuning = new PbrMaterialTuning
                {
                    Roughness = materialProfile.Roughness,
                    Metallic = materialProfile.Metallic,
                    Specular = materialProfile.Specular,
                    NormalStrength = materialProfile.NormalStrength,
                    HeightStrength = materialProfile.HeightStrength,
                    PhysicalSizeMeters = entry.DefaultPhysicalValues.TryGetValue("PhysicalSizeMeters", out var sizeText)
                        && float.TryParse(sizeText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var meters)
                        && meters > 0 && float.IsFinite(meters) ? meters : materialProfile.PhysicalScaleMeters,
                    MediumScaleMeters = materialProfile.MesoScaleMeters,
                    MacroScaleMeters = materialProfile.MacroScaleMeters,
                    MappingMode = materialProfile.MappingMode,
                    TriplanarEnabled = materialProfile.Triplanar,
                    AntiTilingEnabled = materialProfile.AntiTilingEnabled,
                    AntiTilingPreset = materialProfile.AntiTilingEnabled ? "Equilibrado" : "Desligado",
                    AntiTilingQuality = materialProfile.AntiTilingQuality,
                    AntiTilingIntensity = materialProfile.AntiTilingEnabled ? 0.85f : 0f,
                    StochasticBlend = fullSampling ? 1f : materialProfile.StochasticBlend,
                    RandomRotation = !materialProfile.PreserveUvOrientation,
                    RandomOffset = materialProfile.Tileable && !materialProfile.PreserveUvOrientation,
                    MacroVariationEnabled = materialProfile.MacroVariationStrength > 0f,
                    MacroVariationStrength = materialProfile.MacroVariationStrength,
                    MacroMaterialStrength = materialProfile.MacroVariationStrength,
                    MicroVariationEnabled = materialProfile.MicroVariationStrength > 0f,
                    MicroVariationStrength = materialProfile.MicroVariationStrength,
                    MediumDetailStrength = materialProfile.MicroVariationStrength,
                    MultiLayerStrength = fullSampling ? 0f : materialProfile.MultiLayerDefaultStrength,
                    HeightBlendStrength = materialProfile.HeightBlendDefaultStrength,
                    SlopeDistributionStrength = materialProfile.IsGeological ? 0.52f : 0f,
                    AltitudeDistributionStrength = materialProfile.IsGeological ? 0.38f : 0f,
                    ContrastPreservation = materialProfile.Tileable ? 0.78f : 1.0f,
                    DomainWarpStrength = materialProfile.Tileable ? 0.35f : 0f,
                    SlopeVariationStrength = materialProfile.Triplanar ? 0.25f : 0f
                }
            };
            await File.WriteAllTextAsync(Path.Combine(tempDir, $"{entry.Name}.material.json"), JsonSerializer.Serialize(matDoc, JsonOpts), cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(tempDir, "AssetManifest.json"), JsonSerializer.Serialize(entry, JsonOpts), cancellationToken);

            var thumbSrc = Path.Combine(StoreRootDirectory, entry.ThumbnailRelativePath);
            if (File.Exists(thumbSrc))
            {
                File.Copy(thumbSrc, Path.Combine(tempDir, "Thumbnail.png"), overwrite: true);
            }

            Report("Registrando recurso", 0.95f);
            if (Directory.Exists(destDir))
            {
                Directory.Delete(destDir, recursive: true);
            }
            Directory.Move(tempDir, destDir);

            entry.IsInstalledInActiveProject = true;
            entry.InstalledProjectPath = Path.Combine("Assets", "Materials", materialCategoryDirectory, entry.Name).Replace('\\', '/');

            var done = new AssetInstallProgress
            {
                AssetId = assetId,
                Stage = "Instalação concluída",
                Progress01 = 1f,
                Completed = true,
                InstalledDirectory = destDir
            };
            onProgress(done);
            return done;
        }
        catch (OperationCanceledException)
        {
            TryDeleteDir(tempDir);
            var cancelled = new AssetInstallProgress { AssetId = assetId, Stage = "Cancelado", Progress01 = 0f, Cancelled = true };
            onProgress(cancelled);
            return cancelled;
        }
        catch (Exception ex)
        {
            TryDeleteDir(tempDir);
            var err = new AssetInstallProgress { AssetId = assetId, Stage = "Erro na instalação", Progress01 = 0f, Error = ex.Message };
            onProgress(err);
            throw;
        }
    }

    private static string BuildPbrProcessingCacheKey(PbrMaterialStatistics statistics, string category)
    {
        string input = $"v{PbrMaterialSynthesis.ProcessingVersion}|cat:{category}|" +
            string.Join('|', statistics.SourceHashes.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => $"{pair.Key}:{pair.Value}"));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(input)));
    }

    private static PbrMaterialDerivedMetadata BuildDerivedMetadata(
        string derivedDirectory,
        string category,
        PbrMaterialProfile profile,
        string normalConvention,
        float physicalScaleMeters,
        bool physicalScaleKnown)
    {
        var metadata = new PbrMaterialDerivedMetadata
        {
            ProcessingVersion = PbrMaterialSynthesis.ProcessingVersion,
            Category = category,
            Tileable = profile.Tileable,
            PreserveUvOrientation = profile.PreserveUvOrientation,
            NormalConvention = normalConvention,
            Workflow = "MetallicRoughness",
            PhysicalScaleMeters = physicalScaleKnown ? physicalScaleMeters : 0f,
            PhysicalScaleKnown = physicalScaleKnown
        };
        foreach (string name in new[] { "MesoModulation", "RegionalModulation", "MacroModulation", "MesoNormal" })
        {
            string file = Path.Combine(derivedDirectory, name + ".png");
            if (!File.Exists(file)) continue;
            metadata.Maps[name] = Path.Combine("Textures", "Derived", name + ".png").Replace('\\', '/');
            using var stream = File.OpenRead(file);
            metadata.Sha256[name] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        }
        return metadata;
    }

    private static byte[] ResizeTextureIfNeeded(byte[] srcBytes, int targetPx)
    {
        using var ms = new MemoryStream(srcBytes);
        using var src = new Bitmap(ms);
        if (src.Width == targetPx && src.Height == targetPx)
        {
            using var outMs = new MemoryStream();
            src.Save(outMs, ImageFormat.Png);
            return outMs.ToArray();
        }
        using var dst = new Bitmap(targetPx, targetPx, PixelFormat.Format32bppArgb);
        using var g = System.Drawing.Graphics.FromImage(dst);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(src, 0, 0, targetPx, targetPx);
        using var resMs = new MemoryStream();
        dst.Save(resMs, ImageFormat.Png);
        return resMs.ToArray();
    }

    private static unsafe byte[] ConvertNormalGlToDx(byte[] srcBytes, int targetPx)
    {
        using var ms = new MemoryStream(srcBytes);
        using var src = new Bitmap(ms);
        using var dst = new Bitmap(targetPx, targetPx, PixelFormat.Format32bppArgb);
        using (var g = System.Drawing.Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, 0, 0, targetPx, targetPx);
        }
        var data = dst.LockBits(new Rectangle(0, 0, targetPx, targetPx), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            byte* p = (byte*)data.Scan0;
            int total = targetPx * targetPx;
            for (int i = 0; i < total; i++)
            {
                p[i * 4 + 1] = (byte)(255 - p[i * 4 + 1]);
            }
        }
        finally
        {
            dst.UnlockBits(data);
        }
        using var outMs = new MemoryStream();
        dst.Save(outMs, ImageFormat.Png);
        return outMs.ToArray();
    }

    public bool UninstallFromProject(string assetId, string projectDirectory)
    {
        var entry = _catalog.Assets.FirstOrDefault(a => a.Id == assetId);
        if (entry is null || string.IsNullOrWhiteSpace(projectDirectory)) return false;

        var destDir = Path.Combine(projectDirectory, "Assets", "Materials", "Ground", entry.Name);
        TryDeleteDir(destDir);
        entry.IsInstalledInActiveProject = false;
        entry.InstalledProjectPath = null;
        return true;
    }

    private static string ToDataUrl(string path, string mime)
    {
        var bytes = File.ReadAllBytes(path);
        return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
    }

    private static void TryDeleteDir(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }
}
