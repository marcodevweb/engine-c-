using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Engine.Assets;

public sealed class TerrainLibraryEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Landscape";
    public int Resolution { get; set; }
    public string[] Formats { get; set; } = [];
    public string SourceUrl { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public string ThumbnailUrl { get; set; } = "";
    public long? DownloadBytes { get; set; }
    public string License { get; set; } = "CC0 1.0 Universal (as stated by source)";
    public string Author { get; set; } = "Chris J Mitchell / Motion Forge Pictures";
    public string[] ComplementaryMaps { get; set; } = [];
    public string[] RecommendedPresets { get; set; } = [];
    public bool IsInstalled { get; set; }
    public string? InstalledPath { get; set; }
}

public sealed class TerrainLibraryService
{
    private static readonly object CatalogLock = new();
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = true })
    {
        Timeout = TimeSpan.FromMinutes(20)
    };
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    public string RootDirectory { get; }
    public string CatalogPath => Path.Combine(RootDirectory, "catalog.json");

    public TerrainLibraryService(string rootDirectory)
    {
        RootDirectory = rootDirectory;
        Directory.CreateDirectory(RootDirectory);
        lock (CatalogLock)
        {
            if (!File.Exists(CatalogPath))
            {
                var temp = CatalogPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, JsonSerializer.Serialize(new { schemaVersion = 1, source = "https://www.motionforgepictures.com/height-maps/", entries = CreateOfficialCatalog(), preconfiguredPackages = CreateOfficialPackages() }, JsonOptions));
                    if (!File.Exists(CatalogPath)) File.Move(temp, CatalogPath);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
    }

    public IReadOnlyList<TerrainLibraryEntry> List()
    {
        using var stream = File.OpenRead(CatalogPath);
        using var doc = JsonDocument.Parse(stream);
        var entries = JsonSerializer.Deserialize<List<TerrainLibraryEntry>>(doc.RootElement.GetProperty("entries").GetRawText(), JsonOptions) ?? [];
        foreach (var entry in entries)
        {
            var dir = Path.Combine(RootDirectory, "Installed", entry.Id);
            var manifest = Path.Combine(dir, "terrain.json");
            entry.IsInstalled = File.Exists(manifest);
            if (entry.IsInstalled)
            {
                try
                {
                    using var metadata = JsonDocument.Parse(File.ReadAllText(manifest));
                    var relative = metadata.RootElement.GetProperty("heightmap").GetString();
                    entry.InstalledPath = relative is null ? null : Path.Combine(dir, relative);
                    entry.IsInstalled = entry.InstalledPath is not null && File.Exists(entry.InstalledPath);
                }
                catch { entry.IsInstalled = false; entry.InstalledPath = null; }
            }
        }
        return entries;
    }

    public async Task<TerrainDownloadResult> DownloadAsync(string id, IProgress<TerrainDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        var entry = List().FirstOrDefault(x => x.Id == id) ?? throw new KeyNotFoundException("Terreno não encontrado no catálogo.");
        if (!Uri.TryCreate(entry.DownloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "www.motionforgepictures.com")
            throw new InvalidDataException("URL de download não é um link HTTPS oficial validado.");
        var cache = Path.Combine(RootDirectory, "Cache"); Directory.CreateDirectory(cache);
        var temp = Path.Combine(cache, id + "." + Guid.NewGuid().ToString("N") + ".download");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("EngineTerrainLibrary/1.0");
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "";
            if (contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A fonte retornou uma página HTML/redirect de confirmação, não um arquivo de terreno.");
            long? total = response.Content.Headers.ContentLength;
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 128, useAsync: true))
            {
                var buffer = new byte[1024 * 128]; long received = 0; int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    received += read;
                    if (received > 8L * 1024 * 1024 * 1024) throw new InvalidDataException("Download excedeu o limite de 8 GiB.");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    progress?.Report(new TerrainDownloadProgress(id, received, total, "Baixando"));
                }
            }
            var signature = new byte[4]; await using (var check = File.OpenRead(temp)) _ = await check.ReadAsync(signature, cancellationToken).ConfigureAwait(false);
            bool zip = signature[0] == 'P' && signature[1] == 'K';
            var install = Path.Combine(RootDirectory, "Installed", id); var staging = install + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(staging);
            try
            {
                if (zip) ExtractSafe(temp, staging);
                else
                {
                    var ext = Path.GetExtension(response.RequestMessage?.RequestUri?.AbsolutePath ?? "");
                    if (string.IsNullOrWhiteSpace(ext)) ext = ".bin";
                    File.Copy(temp, Path.Combine(staging, id + ext), overwrite: false);
                }
                var height = FindHeightmap(staging, entry.Formats);
                if (height is null) throw new InvalidDataException("Download recebido, mas nenhum heightmap compatível foi encontrado.");
                File.WriteAllText(Path.Combine(staging, "terrain.json"), JsonSerializer.Serialize(new { id = entry.Id, source = entry.SourceUrl, downloadedUtc = DateTime.UtcNow, heightmap = Path.GetRelativePath(staging, height) }, JsonOptions));
                Directory.CreateDirectory(Path.GetDirectoryName(install)!);
                string? previousInstall = null;
                if (Directory.Exists(install))
                {
                    previousInstall = install + "." + Guid.NewGuid().ToString("N") + ".old";
                    Directory.Move(install, previousInstall);
                }
                try
                {
                    Directory.Move(staging, install);
                    if (previousInstall is not null) Directory.Delete(previousInstall, true);
                }
                catch
                {
                    if (!Directory.Exists(install) && previousInstall is not null && Directory.Exists(previousInstall))
                        Directory.Move(previousInstall, install);
                    throw;
                }
                return new TerrainDownloadResult(id, true, Path.Combine(install, Path.GetRelativePath(staging, height)), null);
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
        }
        catch (OperationCanceledException) { throw; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static string? FindHeightmap(string dir, string[] formats)
    {
        var allowed = formats.Select(f => "." + f.TrimStart('.').ToLowerInvariant()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => allowed.Contains(Path.GetExtension(f)))
            .OrderByDescending(f => new FileInfo(f).Length)
            .FirstOrDefault(f => !Path.GetFileName(f).Contains("diffuse", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f).Contains("normal", StringComparison.OrdinalIgnoreCase));
    }

    private static void ExtractSafe(string zipPath, string destination)
    {
        long total = 0;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var item in archive.Entries)
        {
            if (item.Length > 2L * 1024 * 1024 * 1024 || (total += item.Length) > 8L * 1024 * 1024 * 1024) throw new InvalidDataException("Arquivo compactado excede limites seguros.");
            var relative = item.FullName.Replace('\\', '/');
            if (Path.IsPathRooted(relative) || relative.Split('/').Any(s => s == "..")) throw new InvalidDataException("ZIP contém caminho de extração inseguro.");
            var target = Path.GetFullPath(Path.Combine(destination, relative));
            if (!target.StartsWith(Path.GetFullPath(destination) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("ZIP tenta sair do diretório de instalação.");
            if (string.IsNullOrEmpty(item.Name)) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            item.ExtractToFile(target, overwrite: false);
        }
    }

    private static List<TerrainLibraryEntry> CreateOfficialCatalog()
    {
        const string page = "https://www.motionforgepictures.com/height-maps/";
        return new()
        {
            E("landscape-16k","Landscape Height Map",16384,["exr"],8499,"16k-heightmap-Featured-Image-1.jpg",["Diffuse 16K"],"16K"),
            E("mountain-range-8k","Mountain Range Height Map",8192,["exr","png"],5872,"8k-Mountain-Height-Map-Preview.png",["Diffuse 8K EXR linear"],"8K"),
            E("rocky-peaks-4k","Rugged Terrain with Rocky Peaks Height Map",4096,["exr","png"],7030,"Rugged-Terrain-with-Rocky-Peaks.jpg",["Diffuse 4K EXR linear","Bump from height"],"4K"),
            E("rugged-rivers-4k","Rugged Terrain with Rivers Height Map",4096,["exr","png"],7027,"Rugged-Terrain_compressed.jpg",["Diffuse 4K EXR linear","Bump from height"],"4K"),
            E("grand-mountain-4k","Grand Mountain Height Map",4096,["png","tif","exr"],4953,"Featured-Mountain-Height-Map-Preview-V2.png",["Diffuse 4K EXR/PNG","Bump 4K PNG/TIF"],"4K"),
            E("canyon-river-4k","Canyon and River Height Map",4096,["png","exr"],10152,"Canyon-with-River-Featured-Image.jpg",["Diffuse 4K","Normal 4K","River masks 4K"],"4K"),
            E("rocky-land-rivers-2k","Rocky Land and Rivers Height Map",2048,["exr","png"],4957,"Rocky-Landscape-and-Rivers.png",["Diffuse 2K","Bump 2K"],"2K"),
            E("dark-alien-2k","Dark Alien Landscape Height Map",2048,["png","exr"],4955,"Dark-Alien-Landscape.png",["Diffuse 2K","Bump 2K"],"2K"),
            E("great-lakes-2k","Great Lakes Height Map",2048,["exr"],4959,"Great-Lakes-Preview.png",["Diffuse 2K EXR"],"2K"),
            E("ridge-1025","Ridge Through Terrain",1025,["png"],4883,"Small-Ridge-Featured-Image.jpg",[],"2K"),
            E("rolling-hills-1025","Rolling Hills Height Map",1025,["png"],4960,"Rolling-Hills-Height-Map-Featured-Image.png",[],"2K")
        };
        TerrainLibraryEntry E(string id,string name,int res,string[] formats,int downloadId,string thumb,string[] maps,string preset) => new()
        {
            Id=id, Name=name, Description=$"Heightmap oficial {res}×{res}. Metadados copiados da página Motion Forge Pictures.",
            Resolution=res, Formats=formats, SourceUrl=page, DownloadUrl=$"https://www.motionforgepictures.com/?download_id={downloadId}&sdm_process_download=1",
            ThumbnailUrl="https://www.motionforgepictures.com/wp-content/uploads/"+ThumbPath(thumb),
            ComplementaryMaps=maps, RecommendedPresets=[preset], DownloadBytes=null
        };
    }

    private static object[] CreateOfficialPackages() =>
    [
        new { id = "grand-mountain-blender", name = "Grand Mountain Height Map – Blender File", resolution = 4096, formats = new[] { "blend", "png" }, downloadUrl = "https://www.motionforgepictures.com/?download_id=5829&sdm_process_download=1", sourceUrl = "https://www.motionforgepictures.com/height-maps/", note = "Blender 4.0.1 project plus PNGs; Blender project is not executed by the engine." },
        new { id = "canyon-river-blender", name = "Canyon with River Height Map – Blender File", resolution = 4096, formats = new[] { "blend", "png" }, downloadUrl = "https://www.motionforgepictures.com/?download_id=10138&sdm_process_download=1", sourceUrl = "https://www.motionforgepictures.com/height-maps/", note = "Blender 4.0.1 project plus PNGs; Blender project is not executed by the engine." }
    ];
    private static string ThumbPath(string name) => name switch
    {
        "16k-heightmap-Featured-Image-1.jpg" => "2023/09/16k-heightmap-Featured-Image-1.jpg",
        "8k-Mountain-Height-Map-Preview.png" => "2022/07/8k-Mountain-Height-Map-Preview.png",
        "Rugged-Terrain-with-Rocky-Peaks.jpg" => "2023/01/Rugged-Terrain-with-Rocky-Peaks.jpg",
        "Rugged-Terrain_compressed.jpg" => "2023/01/Rugged-Terrain_compressed.jpg",
        "Featured-Mountain-Height-Map-Preview-V2.png" => "2022/07/Featured-Mountain-Height-Map-Preview-V2.png",
        "Canyon-with-River-Featured-Image.jpg" => "2024/07/Canyon-with-River-Featured-Image.jpg",
        "Rocky-Landscape-and-Rivers.png" => "2022/07/Rocky-Landscape-and-Rivers.png",
        "Dark-Alien-Landscape.png" => "2022/07/Dark-Alien-Landscape.png",
        "Great-Lakes-Preview.png" => "2022/07/Great-Lakes-Preview.png",
        "Small-Ridge-Featured-Image.jpg" => "2021/04/Small-Ridge-Featured-Image.jpg",
        _ => "2021/04/Rolling-Hills-Height-Map-Featured-Image.png"
    };
}

public sealed record TerrainDownloadProgress(string AssetId, long BytesReceived, long? TotalBytes, string Stage);
public sealed record TerrainDownloadResult(string AssetId, bool Installed, string? HeightmapPath, string? Error);
